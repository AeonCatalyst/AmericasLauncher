// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// CNF page: Larp More Better (LMB). Its card opens a panel in the detail area built like Vodka's: key art banner,
/// status pill, Series S/X switch, Launch Game, Runtime, Game settings (not yet), Install and Check for updates,
/// the install folder, and a log at the bottom.
/// </summary>
public partial class MainWindow
{
    private bool _lmbBusy;
    private bool _lmbShown;

    private static string LmbSeriesFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher", "lmb-series.txt");

    private static bool LmbSeriesX()
    {
        try { return File.Exists(LmbSeriesFile) && File.ReadAllText(LmbSeriesFile).Trim() == "X"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void LmbSaveSeries(bool x)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LmbSeriesFile)!);
            File.WriteAllText(LmbSeriesFile, x ? "X" : "S");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void CnfCardLmb_Click(object sender, RoutedEventArgs e)
    {
        if (_lmbBusy) { LmbBusyNotice(); return; }
        if (_cnfChecking || CnfHoldsPage)
        {
            LocBox.Show("Wait until CNF has finished.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_vodkaOnCnf) SetVodkaOnCnf(false);
        ShowLmbPanel();
    }

    private void RefreshLmbCard()
    {
        if (CnfCardLmbTint != null) DimPortrait(CnfCardLmbTint, LmbService.IsInstalled);
        if (CnfCardLmb != null) CnfCardLmb.Tag = _lmbShown ? "Selected" : null;
    }

    private static void LmbBusyNotice() =>
        LocBox.Show("Wait until LMB has finished.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>Called when another CNF card is opened: gives the detail area back to the normal CNF panel.</summary>
    private bool HideLmbPanel()
    {
        if (!_lmbShown) return true;
        if (_lmbBusy) { LmbBusyNotice(); return false; }
        _lmbShown = false;
        if (CnfLmbHost != null) { CnfLmbHost.Content = null; CnfLmbHost.Visibility = Visibility.Collapsed; }
        if (CnfDetailScroll != null) CnfDetailScroll.Visibility = Visibility.Visible;
        RefreshLmbCard();
        return true;
    }

    private void ShowLmbPanel()
    {
        if (CnfLmbHost == null || CnfDetailScroll == null) return;
        CnfDetailScroll.Visibility = Visibility.Collapsed;
        CnfLmbHost.Content = BuildLmbPanel();
        CnfLmbHost.Visibility = Visibility.Visible;
        _lmbShown = true;
        RefreshLmbCard();
    }

    /// <summary>A dock button like Vodka's: the icon goes in Tag, the same style as the other panels.</summary>
    private Button LmbDockButton(string icon, string text, string? tooltip = null, bool enabled = true) => new()
    {
        Style = (Style)FindResource("DockButton"), Tag = icon, Content = text, IsEnabled = enabled,
        Margin = new Thickness(0, 0, 10, 8), ToolTip = tooltip
    };

    private UIElement BuildLmbPanel()
    {
        // ---- state -------------------------------------------------------------------------------------------
        var seriesX = LmbSeriesX();
        var pill = Txt("", 12, "Text.Heading");
        pill.Margin = new Thickness(0);
        var versionLine = Txt("", 12, "Text.BodyMuted");
        versionLine.Margin = new Thickness(0, 0, 18, 0);
        void ShowState()
        {
            var v = LmbService.InstalledVersion();
            pill.Text = v == null ? "Not installed" : $"Installed: v{v}";
            versionLine.Text = v == null ? "Version: -" : $"Version: v{v}";
            RefreshLmbCard();
        }
        ShowState();

        var log = new AnsiLogBox
        {
            FlowDirection = FlowDirection.LeftToRight, Background = Brushes.Transparent,
            Foreground = Themed("Text.BodyMuted"), BorderThickness = new Thickness(0), IsReadOnly = true,
            MinHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        void Say(string line) => Dispatcher.BeginInvoke(new Action(() => log.AppendLines(new[] { line })));

        // ---- actions -----------------------------------------------------------------------------------------
        var launch = new Button
        {
            Style = (Style)FindResource("PatriotBlueButton"), Content = "▶  Launch Game", Padding = new Thickness(20, 10, 20, 10),
            MinWidth = 150, Margin = new Thickness(0, 0, 10, 8)
        };
        var runtime = LmbDockButton("\uE70F", "Runtime");
        var settings = LmbDockButton("\uE713", "Game Settings", "Not available yet", enabled: false);
        var install = LmbDockButton("\uE896", "Install ▾");
        var check = LmbDockButton("\uE895", "Check for updates");
        var busyButtons = new[] { launch, runtime, install, check };

        var installMenu = new ContextMenu();
        var installLast = new MenuItem { Header = "Install Last" };
        var selectVersion = new MenuItem { Header = "Select version" };
        installMenu.Items.Add(installLast);
        installMenu.Items.Add(selectVersion);
        install.ContextMenu = installMenu;
        install.Click += (_, _) => { installMenu.PlacementTarget = install; installMenu.IsOpen = true; };

        void SetBusy(bool busy)
        {
            _lmbBusy = busy;
            foreach (var b in busyButtons) b.IsEnabled = !busy;
            installLast.IsEnabled = !busy;
            selectVersion.IsEnabled = !busy;
        }

        async Task Run(Func<Task> work)
        {
            if (_lmbBusy) return;
            SetBusy(true);
            try { await work(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Say("Failed: " + ex.Message);
                LocBox.Show(ex.Message, "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
                ShowState();
            }
        }

        void Log(string line) => Say(line);

        bool GameFolderReady()
        {
            var game = _config.GameFolder;
            if (!string.IsNullOrWhiteSpace(game) && Directory.Exists(game)) return true;
            LocBox.Show("Set your Game Folder in the launcher settings first.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        // Installs one release, then opens the LMB configure script with the Game Folder.
        async Task InstallReleaseAsync(LmbService.Release release)
        {
            Say($"Installing v{release.Version}...");
            await LmbService.InstallAsync(ApiHttp, release, Log);
            Say($"Installed v{release.Version}. Configure opens now.");
            if (!GameFolderReady()) return;
            Process.Start(new ProcessStartInfo(LmbService.ConfigureScript, $"-GameDir \"{_config.GameFolder}\"")
            {
                WorkingDirectory = LmbService.Root, UseShellExecute = true
            });
        }

        // ---- Series S / Series X switch (the same look as Vodka's) ---------------------------------------------
        var thumb = new Border
        {
            CornerRadius = new CornerRadius(18), Width = 96, Height = 36, Margin = new Thickness(3, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Themed("Accent.Red"), IsHitTestVisible = false,
            RenderTransform = new TranslateTransform(seriesX ? 100 : 0, 0)
        };
        var seriesS = new Button { Content = "Series S", FontWeight = FontWeights.SemiBold, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Foreground = Themed("Text.OnAccent"), Cursor = System.Windows.Input.Cursors.Hand };
        var seriesXBtn = new Button { Content = "Series X", FontWeight = FontWeights.SemiBold, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Foreground = Themed("Text.OnAccent"), Cursor = System.Windows.Input.Cursors.Hand };
        void SetSeries(bool x)
        {
            seriesX = x;
            ((TranslateTransform)thumb.RenderTransform).X = x ? 100 : 0;
            LmbSaveSeries(x);
        }
        seriesS.Click += (_, _) => SetSeries(false);
        seriesXBtn.Click += (_, _) => SetSeries(true);
        var switchGrid = new Grid { Width = 200, Height = 44, HorizontalAlignment = HorizontalAlignment.Left };
        switchGrid.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(22), Background = Themed("Surface.Input"),
            BorderBrush = Themed("Border.Input"), BorderThickness = new Thickness(1)
        });
        switchGrid.Children.Add(thumb);
        var labels = new Grid();
        labels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        labels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(seriesXBtn, 1);
        labels.Children.Add(seriesS);
        labels.Children.Add(seriesXBtn);
        switchGrid.Children.Add(labels);

        var consoleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var consoleBox = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        consoleBox.Children.Add(Txt("Console", 12, "Text.BodyMuted"));
        consoleBox.Children.Add(switchGrid);
        consoleRow.Children.Add(consoleBox);
        consoleRow.Children.Add(settings);

        // ---- click handlers ----------------------------------------------------------------------------------
        launch.Click += (_, _) => _ = Run(async () =>
        {
            var script = seriesX ? LmbService.SeriesXScript : LmbService.SeriesSScript;
            if (!File.Exists(script))
            {
                LocBox.Show("Install Larp More Better first.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Say("Launching " + (seriesX ? "Series X" : "Series S") + "...");
            Process.Start(new ProcessStartInfo(script) { WorkingDirectory = LmbService.Root, UseShellExecute = true });
            await Task.CompletedTask;
        });

        runtime.Click += (_, _) => _ = Run(async () =>
        {
            var script = Path.Combine(AppContext.BaseDirectory, "assets", "lmb", "get-runtimes.ps1");
            if (!File.Exists(script)) throw new FileNotFoundException("get-runtimes.ps1 is missing from the launcher folder.", script);
            if (!Directory.Exists(LmbService.BinDir)) throw new InvalidOperationException("Install Larp More Better first.");
            Say("Downloading runtime files...");
            var code = await ProcessRunner.RunAsync("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Destination \"{LmbService.BinDir}\"",
                LmbService.Root, Log);
            Say(code == 0 ? "Runtime files are ready." : $"Runtime download failed (exit code {code}).");
        });

        installLast.Click += (_, _) => _ = Run(async () =>
        {
            var releases = await LmbService.ListAsync(ApiHttp);
            if (releases.Count == 0) throw new InvalidOperationException("No release was found.");
            await InstallReleaseAsync(releases[0]);
        });

        selectVersion.Click += (_, _) => _ = Run(async () =>
        {
            var releases = await LmbService.ListAsync(ApiHttp);
            var picked = LmbPickVersion(releases);
            if (picked != null) await InstallReleaseAsync(picked);
        });

        check.Click += (_, _) => _ = Run(async () =>
        {
            var releases = await LmbService.ListAsync(ApiHttp);
            if (releases.Count == 0) throw new InvalidOperationException("No release was found.");
            var latest = releases[0];
            var installed = LmbService.InstalledVersion();
            if (installed == latest.Version)
            {
                Say($"Up to date (v{installed}).");
                return;
            }
            var question = installed == null
                ? $"Larp More Better is not installed. Install v{latest.Version} now?"
                : $"A newer version is available: v{latest.Version} (installed: v{installed}). Install it now?";
            if (LocBox.Show(question, "Larp More Better", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                await InstallReleaseAsync(latest);
            else Say($"Latest is v{latest.Version}.");
        });

        // ---- banner: key art, state, name, console and actions -----------------------------------------------
        var actions = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        actions.Children.Add(consoleRow);
        actions.Children.Add(new WrapPanel { Margin = new Thickness(0, 12, 0, 0), Children = { launch, runtime } });
        actions.Children.Add(new Border
        {
            Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(6, 6, 6, 0), Background = Themed("Surface.Glass"),
            Child = new WrapPanel { Children = { check, install } }
        });
        var github = new Button
        {
            Style = (Style)FindResource("LinkAction"), Content = "GitHub", Height = 28, Padding = new Thickness(8, 0, 8, 0),
            FontSize = 12, ToolTip = "Open the Larp More Better GitHub page in your browser."
        };
        github.Click += (_, _) => ExternalLink.Open(LmbService.PageUrl);
        actions.Children.Add(new WrapPanel { Margin = new Thickness(0, 8, 0, 0), Children = { versionLine, github } });

        var nameBlock = new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 14), VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 680
        };
        nameBlock.Children.Add(new TextBlock
        {
            Text = "Larp More Better", FontFamily = (FontFamily)FindResource("Font.Display"), FontSize = 30,
            FontWeight = FontWeights.Bold, Foreground = Themed("Text.Heading"), TextWrapping = TextWrapping.Wrap
        });
        nameBlock.Children.Add(Txt("Launch with Series S or Series X, get the runtime files, install or update.", 13, "Text.BodyMuted"));

        var bannerContent = new Grid { Margin = new Thickness(20, 12, 16, 12) };
        bannerContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bannerContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        bannerContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bannerContent.Children.Add(new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 44, 0), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6, 12, 6),
            Background = Themed("Surface.Glass"), Child = pill
        });
        Grid.SetRow(nameBlock, 1);
        bannerContent.Children.Add(nameBlock);
        Grid.SetRow(actions, 2);
        bannerContent.Children.Add(actions);

        var banner = new Border
        {
            CornerRadius = new CornerRadius(16), MinHeight = (double)FindResource("Banner.Height"),
            Background = Themed("Surface.Card"), Child = bannerContent
        };
        if (_keyArtCover != null) AddKeyArt(banner, nameBlock, _keyArtCover);

        // ---- install folder (the same bar as Vodka's: icon, "Installed in", the path, Open) ------------------
        var openFolder = LmbDockButton("\uE8B7", "Open");
        openFolder.Margin = new Thickness(0);
        openFolder.VerticalAlignment = VerticalAlignment.Center;
        openFolder.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(LmbService.Root);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LmbService.Root}\"") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception) { Say("Could not open the folder: " + ex.Message); }
        };
        var iconBox = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(10), Background = Themed("Surface.Input"),
            Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = "\uE8B7", FontFamily = (FontFamily)FindResource("Font.Icon"), FontSize = 16,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Themed("Text.Muted")
            }
        };
        var pathChip = new Border
        {
            Background = Themed("Surface.Input"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 4, 8, 4),
            HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 640, Margin = new Thickness(0, 4, 0, 0),
            Child = new TextBlock
            {
                Text = LmbService.Root, FontSize = 12, Foreground = Themed("Text.BodyMuted"), TextTrimming = TextTrimming.CharacterEllipsis,
                FlowDirection = FlowDirection.LeftToRight, ToolTip = LmbService.Root
            }
        };
        var folderInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        folderInfo.Children.Add(Txt("Installed in", 12, "Text.BodyMuted"));
        folderInfo.Children.Add(pathChip);
        var folderGrid = new Grid();
        folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(folderInfo, 1);
        Grid.SetColumn(openFolder, 2);
        folderGrid.Children.Add(iconBox);
        folderGrid.Children.Add(folderInfo);
        folderGrid.Children.Add(openFolder);
        var folderBar = new Border
        {
            Style = (Style)FindResource("SubPageCard"), Padding = new Thickness(14, 10, 8, 10),
            Margin = new Thickness(0, 12, 0, 0), Child = folderGrid
        };

        // ---- log (the same card as Vodka's log) -------------------------------------------------------------
        var logCard = new Border
        {
            Style = (Style)FindResource("SubPageCard"), Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 12, 0, 0), Child = log
        };
        Grid.SetRow(logCard, 2);
        if (LmbService.IsInstalled) Say("Ready. Launch Game starts the selected console.");
        else Say("Not installed yet. Press Install to download Larp More Better.");

        var panel = new Grid { Margin = new Thickness(20, 16, 20, 16) };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(banner, 0);
        Grid.SetRow(folderBar, 1);
        panel.Children.Add(banner);
        panel.Children.Add(folderBar);
        panel.Children.Add(logCard);
        return panel;
    }

    /// <summary>The version list: only vX.X.X is shown for each release.</summary>
    private LmbService.Release? LmbPickVersion(List<LmbService.Release> releases)
    {
        if (releases.Count == 0) throw new InvalidOperationException("No release was found.");
        var win = NewDialog("Select version", 300, 380);
        win.SizeToContent = SizeToContent.Height;
        win.ResizeMode = ResizeMode.NoResize;
        var list = new ListBox { Height = 220, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var r in releases) list.Items.Add("v" + r.Version);
        list.SelectedIndex = 0;
        var ok = new Button { Content = "Install", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        ok.Click += (_, _) => win.DialogResult = true;
        list.MouseDoubleClick += (_, _) => win.DialogResult = true;
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a release to install.", 13, "Text.BodyMuted"), list }, ok, cancel);
        return win.ShowDialog() == true && list.SelectedIndex >= 0 ? releases[list.SelectedIndex] : null;
    }
}
