// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// CNF page: Larp More Better (LMB). Its card shows the LMB panel in the detail area (like Vodka and Larpcity):
/// Series S/X slider, Runtime, Game settings (not yet), Launch Game, Install (last or a chosen version), Check for updates.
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

    private Button LmbButton(string text, bool enabled = true) => new()
    {
        Content = text, Style = (Style)FindResource("SecondaryButton"), IsEnabled = enabled,
        Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 8)
    };

    private UIElement BuildLmbPanel()
    {
        var title = Txt("Larp More Better", 20, "Text.Heading");
        var versionText = Txt("", 13, "Text.Heading");
        var status = Txt("", 12, "Text.Secondary");
        void ShowVersion() => versionText.Text = "Installed: " + (LmbService.InstalledVersion() is { } v ? "v" + v : "no");
        ShowVersion();

        // Series S (left) / Series X (right); the slider decides which launch script Launch Game starts.
        var series = new Slider { Minimum = 0, Maximum = 1, TickFrequency = 1, IsSnapToTickEnabled = true,
            Value = LmbSeriesX() ? 1 : 0, Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 2) };
        var labels = new Grid { Width = 240, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 14) };
        labels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        labels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var sLabel = Txt("Series S", 12, "Text.Secondary");
        var xLabel = Txt("Series X", 12, "Text.Secondary");
        sLabel.Margin = new Thickness(0); xLabel.Margin = new Thickness(0);
        xLabel.HorizontalAlignment = HorizontalAlignment.Right; xLabel.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(xLabel, 1);
        labels.Children.Add(sLabel);
        labels.Children.Add(xLabel);
        series.ValueChanged += (_, _) => LmbSaveSeries(series.Value >= 0.5);

        var launch = LmbButton("Launch Game");
        var runtime = LmbButton("Runtime");
        var settings = LmbButton("Game settings", enabled: false);
        settings.ToolTip = "Not available yet";
        var install = LmbButton("Install ▾");
        var check = LmbButton("Check for updates");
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
                LocBox.Show(ex.Message, "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Error);
                status.Text = "Failed.";
            }
            finally
            {
                SetBusy(false);
                ShowVersion();
                RefreshLmbCard();
            }
        }

        void Log(string line) => Dispatcher.BeginInvoke(new Action(() => status.Text = line));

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
            status.Text = $"Installing v{release.Version}...";
            await LmbService.InstallAsync(ApiHttp, release, Log);
            status.Text = $"Installed v{release.Version}. Configure opens now.";
            if (!GameFolderReady()) return;
            Process.Start(new ProcessStartInfo(LmbService.ConfigureScript, $"-GameDir \"{_config.GameFolder}\"")
            {
                WorkingDirectory = LmbService.Root, UseShellExecute = true
            });
        }

        launch.Click += (_, _) => _ = Run(async () =>
        {
            var script = series.Value >= 0.5 ? LmbService.SeriesXScript : LmbService.SeriesSScript;
            if (!File.Exists(script))
            {
                LocBox.Show("Install Larp More Better first.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Process.Start(new ProcessStartInfo(script) { WorkingDirectory = LmbService.Root, UseShellExecute = true });
            status.Text = "Launched.";
            await Task.CompletedTask;
        });

        runtime.Click += (_, _) => _ = Run(async () =>
        {
            var script = Path.Combine(AppContext.BaseDirectory, "assets", "lmb", "get-runtimes.ps1");
            if (!File.Exists(script)) throw new FileNotFoundException("get-runtimes.ps1 is missing from the launcher folder.", script);
            if (!Directory.Exists(LmbService.BinDir)) throw new InvalidOperationException("Install Larp More Better first.");
            status.Text = "Downloading runtime files...";
            var code = await ProcessRunner.RunAsync("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Destination \"{LmbService.BinDir}\"",
                LmbService.Root, Log);
            status.Text = code == 0 ? "Runtime files are ready." : $"Runtime download failed (exit code {code}).";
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
                status.Text = $"Up to date (v{installed}).";
                return;
            }
            var question = installed == null
                ? $"Larp More Better is not installed. Install v{latest.Version} now?"
                : $"A newer version is available: v{latest.Version} (installed: v{installed}). Install it now?";
            if (LocBox.Show(question, "Larp More Better", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                await InstallReleaseAsync(latest);
            else status.Text = $"Latest is v{latest.Version}.";
        });

        var stack = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        stack.Children.Add(title);
        stack.Children.Add(Txt("Launch with Series S or Series X, get the runtime files, install or update.", 13, "Text.BodyMuted"));
        stack.Children.Add(versionText);
        stack.Children.Add(Txt("Console", 12, "Text.Secondary"));
        stack.Children.Add(series);
        stack.Children.Add(labels);
        stack.Children.Add(new WrapPanel { Children = { launch, runtime, settings, install, check } });
        stack.Children.Add(status);
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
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
