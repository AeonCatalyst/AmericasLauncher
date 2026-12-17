// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>The Larp Based panel for Larp More Better (LMB): its actions, the Series switch and the log.</summary>
public partial class LmbPanel : UserControl
{
    private readonly Func<string> _gameFolder;
    private readonly HttpClient _http;
    private readonly Func<List<LmbService.Release>, LmbService.Release?> _pickVersion;
    private readonly ContextMenu _installMenu = new();
    private readonly MenuItem _menuLast = new() { Header = "Install Last" };
    private readonly MenuItem _menuPick = new() { Header = "Select version" };
    private bool _busy;
    private bool _xSeries;

    /// <summary>Raised when the installed state or version changes, so the card can update.</summary>
    public event Action? StateChanged;

    public bool IsBusy => _busy;

    public LmbPanel(ImageSource? cover, Func<string> gameFolder, HttpClient http,
        Func<List<LmbService.Release>, LmbService.Release?> pickVersion)
    {
        InitializeComponent();
        _gameFolder = gameFolder;
        _http = http;
        _pickVersion = pickVersion;

        if (cover != null) MainWindow.AddKeyArt(Banner, BannerText, cover);

        _xSeries = LmbSeriesX();
        ThumbOffset.X = _xSeries ? 100 : 0;

        _installMenu.Items.Add(_menuLast);
        _installMenu.Items.Add(_menuPick);
        _menuLast.Click += (_, _) => _ = Run(async () =>
        {
            var releases = await LmbService.ListAsync(_http);
            if (releases.Count == 0) throw new InvalidOperationException("No release was found.");
            await Install(releases[0]);
        });
        _menuPick.Click += (_, _) => _ = Run(async () =>
        {
            var releases = await LmbService.ListAsync(_http);
            if (releases.Count == 0) throw new InvalidOperationException("No release was found.");
            var picked = _pickVersion(releases);
            if (picked != null) await Install(picked);
        });

        ShowState();
        Say(LmbService.IsInstalled
            ? "Ready. Launch Game starts the selected console."
            : "Not installed yet. Press Install to download Larp More Better.");
    }

    private static string SeriesFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher", "lmb-series.txt");

    private static bool LmbSeriesX()
    {
        try { return File.Exists(SeriesFile) && File.ReadAllText(SeriesFile).Trim() == "X"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void LmbSaveSeries(bool x)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SeriesFile)!);
            File.WriteAllText(SeriesFile, x ? "X" : "S");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private void Say(string line) => Dispatcher.BeginInvoke(new Action(() => LogBox.AppendLines(new[] { line })));

    private void ShowState()
    {
        var v = LmbService.InstalledVersion();
        StatusText.Text = v == null ? "Not installed" : $"Installed: v{v}";
        VersionText.Text = v == null ? "Version: -" : $"Version: v{v}";
        PathText.Text = LmbService.Root;
        PathText.ToolTip = LmbService.Root;
        StateChanged?.Invoke();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        LaunchButton.IsEnabled = RuntimeButton.IsEnabled = CheckButton.IsEnabled = InstallButton.IsEnabled = !busy;
        _menuLast.IsEnabled = _menuPick.IsEnabled = !busy;
    }

    private async Task Run(Func<Task> work)
    {
        if (_busy) return;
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

    /// <summary>Installs one release, then opens the LMB configure script with the Game Folder.</summary>
    private async Task Install(LmbService.Release release)
    {
        Say($"Installing v{release.Version}...");
        await LmbService.InstallAsync(_http, release, Say);
        Say($"Installed v{release.Version}. Configure opens now.");
        var game = _gameFolder();
        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            LocBox.Show("Set your Game Folder in the launcher settings first.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Process.Start(new ProcessStartInfo(LmbService.ConfigureScript, $"-GameDir \"{game}\"")
        {
            WorkingDirectory = LmbService.Root, UseShellExecute = true
        });
    }

    private void SeriesS_Click(object sender, RoutedEventArgs e) => SetSeries(false);

    private void SeriesX_Click(object sender, RoutedEventArgs e) => SetSeries(true);

    private void SetSeries(bool x)
    {
        _xSeries = x;
        ThumbOffset.X = x ? 100 : 0;
        LmbSaveSeries(x);
    }

    private void Launch_Click(object sender, RoutedEventArgs e) => _ = Run(() =>
    {
        var script = _xSeries ? LmbService.SeriesXScript : LmbService.SeriesSScript;
        if (!File.Exists(script))
        {
            LocBox.Show("Install Larp More Better first.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Information);
            return Task.CompletedTask;
        }
        Say("Launching " + (_xSeries ? "Series X" : "Series S") + "...");
        Process.Start(new ProcessStartInfo(script) { WorkingDirectory = LmbService.Root, UseShellExecute = true });
        return Task.CompletedTask;
    });

    private void Runtime_Click(object sender, RoutedEventArgs e) => _ = Run(async () =>
    {
        var script = Path.Combine(AppContext.BaseDirectory, "assets", "lmb", "get-runtimes.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("get-runtimes.ps1 is missing from the launcher folder.", script);
        if (!Directory.Exists(LmbService.BinDir)) throw new InvalidOperationException("Install Larp More Better first.");
        Say("Downloading runtime files...");
        var code = await ProcessRunner.RunAsync("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Destination \"{LmbService.BinDir}\"",
            LmbService.Root, Say);
        Say(code == 0 ? "Runtime files are ready." : $"Runtime download failed (exit code {code}).");
    });

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        _installMenu.PlacementTarget = InstallButton;
        _installMenu.IsOpen = true;
    }

    private void Check_Click(object sender, RoutedEventArgs e) => _ = Run(async () =>
    {
        var releases = await LmbService.ListAsync(_http);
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
            await Install(latest);
        else Say($"Latest is v{latest.Version}.");
    });

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(LmbService.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LmbService.Root}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            Say("Could not open the folder: " + ex.Message);
        }
    }

    private void Github_Click(object sender, RoutedEventArgs e) => ExternalLink.Open(LmbService.PageUrl);
}
