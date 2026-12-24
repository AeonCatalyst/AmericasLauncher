using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// Tequila on Launch Game. The card uses the shared Install, Play and Check buttons (see PageRunnerActions).
/// Install offers Install Stable or Select Version. Play writes the Game Folder to runner\game_dir.txt, then starts launch.exe.
/// </summary>
public partial class MainWindow
{
    private const string TequilaReleasesUrl = "https://github.com/neon-agi/tequila/releases";

    private void TequilaLog(string message) => _runnerLogs.Get(RunnerIds.Tequila).Write(message);

    private bool _tqRunning;
    private bool _tqBusy;

    private PageRunnerActions TequilaActions() => new(
        IsInstalled: () => TequilaService.IsInstalled,
        IsBusy: () => _tqBusy || _tqRunning,
        IsRunning: () => _tqRunning,
        GetExecutablePath: () => TequilaService.LauncherExe,
        GetVersionTag: () => TequilaService.LoadState().Tag ?? "",
        CheckInstalledVersionAsync: CheckTequilaChannelAsync,
        ShowStatus: _ => { },
        Install: () => _ = TequilaInstallFromCardAsync(),
        CheckForUpdatesAsync: CheckTequilaAsync,
        Play: TequilaPlay_Click,
        // Play reads the Game Folder from Settings, so Settings opens the same window as the other runners.
        OpenSettings: _ => ShowGameSettings(),
        ReleasesUrl: TequilaReleasesUrl)
    {
        PlayLabel = "▶  Play",
    };

    /// <summary>Compares the installed tag with the newest release in the install's channel.</summary>
    private static async Task<UpdateStatus> CheckTequilaChannelAsync(string installedTag)
    {
        if (!TequilaService.IsInstalled) return UpdateStatus.NotInstalled;
        var channel = TequilaService.LoadState().Channel;
        var releases = await TequilaService.GetReleasesAsync().WaitAsync(TimeSpan.FromSeconds(25));
        if (releases.Count == 0) return UpdateStatus.Unknown;
        if (channel == "stable" && releases.All(r => r.PreRelease)) return UpdateStatus.Unknown;
        return TequilaService.FindUpdate(releases, installedTag, channel) != null
            ? UpdateStatus.UpdateAvailable
            : UpdateStatus.UpToDate;
    }

    private async Task CheckTequilaAsync()
    {
        if (!TequilaService.IsInstalled)
        {
            TequilaLog("Not installed. Click Install.");
            return;
        }
        var state = TequilaService.LoadState();
        _tqBusy = true;
        UpdatePageRunnerUi();
        try
        {
            var status = await CheckTequilaChannelAsync(state.Tag ?? "");
            if (_runnerRegistry.FindProfile(RunnerIds.Tequila) is { } profile)
                SetPageUpdate(profile, status == UpdateStatus.UpdateAvailable);
            TequilaLog(status switch
            {
                UpdateStatus.UpdateAvailable => "A newer Tequila release is available. Use Install to update.",
                UpdateStatus.UpToDate => $"Up to date: {state.Tag}.",
                _ => "Could not check for updates right now."
            });
        }
        catch (Exception ex)
        {
            TequilaLog("Could not check for updates: " + ex.Message);
        }
        finally
        {
            _tqBusy = false;
            UpdatePageRunnerUi();
        }
    }

    /// <summary>Install on the card: choose Install Stable or Select Version.</summary>
    private async Task TequilaInstallFromCardAsync()
    {
        if (_tqBusy || _tqRunning) return;
        var choice = PickTequilaInstallChoice();
        if (choice == null) return;
        if (choice == "stable")
        {
            await TequilaInstallAsync(stable: true, pickedTag: null);
            return;
        }
        List<TequilaService.Release> releases;
        try { releases = await TequilaService.GetReleasesAsync(); }
        catch (Exception ex) { TequilaLog("ERROR: Could not load releases: " + ex.Message); return; }
        var tag = PickTequilaRelease(releases);
        if (tag != null) await TequilaInstallAsync(stable: false, pickedTag: tag);
    }

    private async Task TequilaInstallAsync(bool stable, string? pickedTag)
    {
        _tqBusy = true;
        UpdatePageRunnerUi();
        try
        {
            var releases = await TequilaService.GetReleasesAsync();
            var chosen = stable
                ? TequilaService.LatestStable(releases) ?? throw new InvalidOperationException("No stable release was found.")
                : releases.FirstOrDefault(r => r.Tag == pickedTag) ?? throw new InvalidOperationException("No version was picked.");

            await TequilaService.InstallAsync(chosen, _config?.GameFolder ?? "", msg => Dispatcher.BeginInvoke(() => TequilaLog(msg)));

            var state = TequilaService.LoadState();
            state.Channel = stable ? "stable" : "select";
            TequilaService.SaveState(state);
            TequilaLog($"Installed {chosen.Tag} ({(stable ? "Install Stable" : "Select Version")}).");
            SyncPageRunnerStates();   // the card turns green
        }
        catch (Exception ex)
        {
            TequilaLog("ERROR: Installation failed: " + ex.Message);
        }
        finally
        {
            _tqBusy = false;
            UpdatePageRunnerUi();
        }
    }

    /// <summary>A small choice window: Install Stable or Select Version. Returns "stable", "select" or null.</summary>
    private string? PickTequilaInstallChoice()
    {
        string? picked = null;
        var stable = new Button { Content = "Install Stable", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 6, 18, 7), Margin = new Thickness(0, 0, 10, 0), IsDefault = true };
        var select = new Button { Content = "Select Version", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 6, 18, 7) };
        var window = new Window
        {
            Title = "Install Tequila",
            Owner = this,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ThemeBrushes.Get("Surface.Card"),
        };
        ThemeService.ApplyWindowTheme(window);
        stable.Click += (_, _) => { picked = "stable"; window.Close(); };
        select.Click += (_, _) => { picked = "select"; window.Close(); };
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new TextBlock { Text = "Install Stable gets the newest stable release. Select Version lists every release, pre-releases included.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { stable, select } },
            }
        };
        window.ShowDialog();
        return picked;
    }

    /// <summary>Select Version: every release, pre-releases included. Returns the tag picked, or null.</summary>
    private string? PickTequilaRelease(List<TequilaService.Release> releases)
    {
        if (releases.Count == 0) return null;
        string? picked = null;
        var list = new ListBox
        {
            Height = 300,
            Margin = new Thickness(0, 0, 0, 12),
            ItemsSource = releases.Select(r => r.Tag + (r.PreRelease ? "   (pre-release)" : "")).ToList(),
            SelectedIndex = 0,
        };
        var install = new Button { Content = "Install", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 6, 18, 7), IsDefault = true, HorizontalAlignment = HorizontalAlignment.Left };
        var window = new Window
        {
            Title = "Select Tequila version",
            Owner = this,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ThemeBrushes.Get("Surface.Card"),
        };
        ThemeService.ApplyWindowTheme(window);
        install.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            picked = releases[list.SelectedIndex].Tag;
            window.Close();
        };
        window.Content = new StackPanel { Margin = new Thickness(20), Children = { list, install } };
        window.ShowDialog();
        return picked;
    }

    /// <summary>
    /// Play: writes the Game Folder to runner\game_dir.txt (so a changed folder is used at each start),
    /// then runs launch.exe with the Series S or Series X flag.
    /// </summary>
    private async void TequilaPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_tqRunning || _tqBusy || !TequilaService.IsInstalled || BlockedByRunningGame()) return;
        var gameFolder = _config?.GameFolder ?? "";
        if (string.IsNullOrWhiteSpace(gameFolder))
        {
            TequilaLog("Set the Game Folder in Settings first.");
            return;
        }
        if (!BeginSharedPlay(BuiltInRunners.Tequila)) return;
        _tqRunning = true;
        try
        {
            TequilaTryWriteGameDir(gameFolder);
            var state = TequilaService.LoadState();
            TequilaLog($"Launching Tequila ({(state.SeriesS ? "Series S" : "Series X")}) for {gameFolder}");
            HideRunProblem();
            var code = await ProcessRunner.RunAsync(TequilaService.LauncherExe, state.SeriesS ? "--series-s" : "--series-x",
                TequilaService.Dir, line => TequilaLog(line), CancellationToken.None);
            TequilaLog($"launch.exe exited with code {code}.");
        }
        catch (Exception ex)
        {
            TequilaLog("ERROR: " + ex.Message);
        }
        finally
        {
            EndSharedPlay(RunnerIds.Tequila);
            _tqRunning = false;
            SaveBackupAfterGame();
            UpdatePageRunnerUi();
        }
    }

    /// <summary>
    /// The LMB-style card: Install and Check for updates are always there, Launch Game stays off until Tequila is installed,
    /// and the version and GitHub link show under them.
    /// </summary>
    private void ApplyTequilaCardLayout(bool installed, bool idle, string versionTag)
    {
        if (_launchCts == null) SetLaunchButtonAction(RunnerPrimaryAction.Play, "▶  Play");
        LaunchButton.Visibility = Visibility.Visible;
        LaunchButton.IsEnabled = installed && idle;

        InstallButton.Visibility = Visibility.Visible;
        InstallButton.Content = "Install ▾";
        InstallButton.ToolTip = "Install Stable gets the newest stable release. Select Version lists every release.";
        InstallButton.IsEnabled = idle;

        RunnerCheckButton.Visibility = Visibility.Visible;
        RunnerGithubButton.Visibility = Visibility.Visible;

        VersionText.Visibility = Visibility.Visible;
        VersionText.Text = "Version: " + (installed && !string.IsNullOrWhiteSpace(versionTag) ? versionTag : "-");

        // Install and Check live in LaunchActionDock, which was sized before these buttons became visible.
        SyncActionDock(LaunchActionDock);
    }

    private void TequilaTryWriteGameDir(string gameFolder)
    {
        try { TequilaService.WriteGameDir(gameFolder); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            TequilaLog("Could not write runner\\game_dir.txt: " + ex.Message);
        }
    }
}
