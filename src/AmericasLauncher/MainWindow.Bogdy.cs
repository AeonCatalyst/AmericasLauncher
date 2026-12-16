// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>VIctory - Bogdy as a ready-made package (BogdyPackage): install, check for updates and play with PLAY.cmd.</summary>
public partial class MainWindow
{
    private bool _bogdyBusy;

    /// <summary>Install / Update: downloads the newest v-release and unpacks it into the VIctoryBogdy folder.</summary>
    private async Task BogdyInstallAsync()
    {
        if (_bogdyBusy || _launchCts != null) return;
        if (!RequireGamePaths()) return;
        _bogdyBusy = true;
        SetBusy(true);
        try
        {
            var release = (await BogdyPackage.ListAsync()).FirstOrDefault();
            if (release == null)
            {
                Log("[!!] VIctory - Bogdy: no release with a zip was found on the release page.");
                return;
            }
            Log($"=== VIctory - Bogdy {release.Tag}: installing ===");
            await BogdyPackage.InstallAsync(release, _config.GameFolder, Log);
            Log($"[ok] VIctory - Bogdy {release.Tag} is installed in {BogdyPackage.Root}.");
        }
        catch (Exception ex)
        {
            Log("[!!] VIctory - Bogdy install failed: " + ex.Message);
        }
        finally
        {
            _bogdyBusy = false;
            SetBusy(false);
            UpdateRunnerLegendAndButtons(Selected);
        }
    }

    /// <summary>Check for updates: compares the newest v-release with the installed tag. Nothing is downloaded.</summary>
    private async Task BogdyCheckAsync()
    {
        if (_bogdyBusy) return;
        _bogdyBusy = true;
        try
        {
            var latest = (await BogdyPackage.ListAsync()).FirstOrDefault();
            var installed = BogdyPackage.InstalledTag;
            if (latest == null) Log("VIctory - Bogdy: no release with a zip was found.");
            else if (installed == null) Log($"VIctory - Bogdy: latest release {latest.Tag}. Click Install to download it.");
            else if (installed == latest.Tag) Log($"VIctory - Bogdy: up to date ({installed}).");
            else Log($"VIctory - Bogdy: a new release is available ({installed} -> {latest.Tag}). Click Install / Update.");
        }
        catch (Exception ex)
        {
            Log("VIctory - Bogdy: could not check for updates: " + ex.Message);
        }
        finally
        {
            _bogdyBusy = false;
        }
    }

    /// <summary>The Install, Check for updates and console buttons of VIctory - Bogdy. Build, Update Source and Runtime are not used.</summary>
    private void ApplyBogdyButtons(RunnerProfile profile)
    {
        ApplyVodkaConsoleThumb(ConsoleModeFor(profile) != "x");
        RuntimeButton.Visibility = Visibility.Collapsed;
        VodkaNoteBorder.Visibility = Visibility.Collapsed;
        VodkaFirstLaunchCard.Visibility = Visibility.Collapsed;
        UpdateSourceButton.Visibility = Visibility.Collapsed;
        VodkaBuildDot.Visibility = Visibility.Collapsed;
        VodkaCheckButton.Visibility = Visibility.Visible;
        VodkaCheckButton.ToolTip = "Checks the newest VIctory - Bogdy release against the installed one. Nothing is downloaded.";
        var installed = BogdyPackage.InstalledTag != null && File.Exists(BogdyPackage.ExePath);
        InstallButton.Content = installed ? "↻  Update" : "⬇  Install";
        InstallButton.ToolTip = "Downloads the newest VIctory - Bogdy release and unpacks it into " + BogdyPackage.Root +
            ". Your saves, settings, data and mods are kept.";
        InstallButton.ClearValue(OpacityProperty);
        InstallButton.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
        InstallButton.ClearValue(System.Windows.Controls.Control.ForegroundProperty);
    }

    /// <summary>Starts the game with the package's own PLAY.cmd, under the console the launcher shows.</summary>
    private async Task BogdyLaunchAsync(RunnerProfile profile)
    {
        var play = Path.Combine(BogdyPackage.Root, BogdyPackage.Play);
        if (!File.Exists(play))
        {
            Log($"[!!] {BogdyPackage.Play} is not in {BogdyPackage.Root}. Click Install / Update again.");
            return;
        }
        var mode = BogdyPackage.PictureMode(ConsoleModeFor(profile) != "x");
        BogdyPackage.SaveConsole(mode);
        Log($"=== Running {BogdyPackage.Play} ({mode}) ===");
        // A .cmd file runs through cmd.exe; the game's own console window opens, as with a double-click.
        var start = new ProcessStartInfo("cmd.exe", $"/d /c \"\"{play}\"\"")
        {
            WorkingDirectory = BogdyPackage.Root,
            UseShellExecute = false,
        };
        start.Environment["VICTORY_PICTURE_MODE"] = mode;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("cmd.exe did not start.");
        await process.WaitForExitAsync();
        Log($"{BogdyPackage.Play} exited with code {process.ExitCode}.");
    }
}
