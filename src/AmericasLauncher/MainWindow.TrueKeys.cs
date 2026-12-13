// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// The truekeys card on the Mods page, for Vodka. The release's own installer does the work: the launcher downloads and
/// checks the zip, extracts it, and runs "--install" or "--uninstall" on Vodka's game folder.
/// </summary>
public partial class MainWindow
{
    private bool _trueKeysBusy;

    /// <summary>
    /// The game's folder, the one with the supported game.exe (the launcher's game setting). truekeys' installer looks
    /// for that exe by its SHA-256 there; vodka.exe is the host and is not the game, so it is not used. Null when the game is not set.
    /// </summary>
    private string? TrueKeysGameFolder() =>
        GamePathProblem() == null && Directory.Exists(_config.GameFolder) ? _config.GameFolder : null;

    private static bool TrueKeysInstalledIn(string dir) =>
        File.Exists(Path.Combine(dir, "truekeys.ini")) && File.Exists(Path.Combine(dir, "input_icons_truekeys.gfx"));

    private void RefreshTrueKeysPanel()
    {
        if (TrueKeysStatusText == null) return;
        var dir = TrueKeysGameFolder();
        bool installed = dir != null && TrueKeysInstalledIn(dir);
        TrueKeysStatusText.Text = dir == null ? "Set the game first: its folder and game.exe."
            : installed ? "Installed in the game folder."
            : "Not installed.";
        TrueKeysInstallButton.IsEnabled = !_trueKeysBusy;
        TrueKeysDeleteButton.IsEnabled = !_trueKeysBusy && installed;
        TrueKeysSettingsButton.IsEnabled = installed;
    }

    /// <summary>Opens truekeys.ini (the bindings and settings) in the default editor.</summary>
    private void TrueKeysSettings_Click(object sender, RoutedEventArgs e)
    {
        var dir = TrueKeysGameFolder();
        var file = dir == null ? null : Path.Combine(dir, "truekeys.ini");
        if (file == null || !File.Exists(file))
        {
            System.Windows.MessageBox.Show("truekeys is not installed in the game folder yet.", "truekeys",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not open truekeys.ini: " + ex.Message, "truekeys",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void TrueKeysInstall_Click(object sender, RoutedEventArgs e) => await TrueKeysRunAsync(install: true);

    private async void TrueKeysDelete_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(
                "Remove truekeys from the game folder? Its truekeys.ini (your key bindings) is deleted too. Copy that file first if you want to keep it.",
                "truekeys", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await TrueKeysRunAsync(install: false);
    }

    private async Task TrueKeysRunAsync(bool install)
    {
        if (_trueKeysBusy) return;
        var dir = TrueKeysGameFolder();
        if (dir == null)
        {
            System.Windows.MessageBox.Show("Set the game first (its folder and game.exe). truekeys goes into the game's folder.", "truekeys",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_launchCts != null)
        {
            System.Windows.MessageBox.Show("Close the game first, then install or remove truekeys.", "truekeys",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _trueKeysBusy = true;
        RefreshTrueKeysPanel();
        try
        {
            var installer = install ? await TrueKeysInstallerAsync() : TrueKeysService.FindAnyInstaller() ?? await TrueKeysInstallerAsync();
            // The game runs under Vodka, so VODKA's own keyboard and mouse mode is switched off for truekeys (--vodka).
            var options = install ? new[] { "--vodka" } : Array.Empty<string>();
            var (code, output) = await TrueKeysInstallerRunAsync(installer, install ? "--install" : "--uninstall", dir, options);
            Log($"truekeys {(install ? "install" : "uninstall")} (exit {code}): {output}");
            System.Windows.MessageBox.Show(string.IsNullOrWhiteSpace(output) ? "Done." : output, "truekeys",
                MessageBoxButton.OK, code == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (OperationCanceledException)
        {
            // The user did not accept a release without a hash list.
        }
        catch (Exception ex)
        {
            Log($"truekeys: {ex.Message}");
            System.Windows.MessageBox.Show(ex.Message, "truekeys", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _trueKeysBusy = false;
            RefreshTrueKeysPanel();
        }
    }

    /// <summary>Downloads the newest release and returns its installer. Asks first when the release has no hash list.</summary>
    private async Task<string> TrueKeysInstallerAsync()
    {
        var release = await TrueKeysService.FetchLatestAsync();
        try
        {
            return await TrueKeysService.PrepareAsync(release);
        }
        catch (TrueKeysService.UnverifiedReleaseException)
        {
            if (System.Windows.MessageBox.Show(
                    "This truekeys release has no SHA-256 list, so its download cannot be checked. Install it anyway?",
                    "truekeys", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                throw new OperationCanceledException();
            return await TrueKeysService.PrepareAsync(release, allowUnverified: true);
        }
    }

    private static async Task<(int Code, string Output)> TrueKeysInstallerRunAsync(string installer, string flag, string gameDir, string[] options)
    {
        var psi = new ProcessStartInfo(installer)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(installer) ?? "",
        };
        psi.ArgumentList.Add(flag);
        psi.ArgumentList.Add(gameDir);
        foreach (var option in options) psi.ArgumentList.Add(option);
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("truekeys-installer.exe did not start.");
        var stdout = proc.StandardOutput.ReadToEndAsync();
        var stderr = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();
        var text = (await stdout) + (await stderr);
        return (proc.ExitCode, text.Trim());
    }
}
