using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// "Steam ▾" menus: Add to Steam writes a non-Steam shortcut that starts this launcher with "--play <runner> --exit-on-close",
// so Steam Input applies to the launcher and to the game it starts. Launch page (Vodka, ReVIctory, MiniXS) and the
// Larp Based page (Larpcity, Larp-AMD, Gimzzy) each have a menu.
public partial class MainWindow
{
    private const string SteamLaunchSuffix = " --exit-on-close";

    /// <summary>The Launch page runner's id for --play, or null when the runner has no Steam shortcut.</summary>
    private static string? SteamRunnerKey(RunnerProfile? p)
    {
        if (p == null) return null;
        var id = (p.Id ?? "").ToLowerInvariant().Replace(':', '-');
        return id is "vodka" or "minixs" or "revictory" ? id : null;
    }

    /// <summary>The Larp Based page's runner id for --play (Original CNF has no Steam shortcut).</summary>
    private static string? SteamCnfKey(CnfRunner r) => r switch
    {
        CnfRunner.Community => "cnf-community",
        CnfRunner.Amd => "cnf-amd",
        CnfRunner.Gimzzy => "cnf-gimzzy",
        _ => null
    };

    /// <summary>The shortcut name: the game name and/or the runner name, as the two Settings switches say.</summary>
    private string SteamShortcutName(string runnerName)
    {
        var game = (_config.SteamGameName ?? "").Trim();
        if (!_config.SteamShowGameName || game.Length == 0) return runnerName;
        return _config.SteamShowRunnerName ? $"{game} | {runnerName}" : game;
    }

    private static string SteamQuotedExe() => "\"" + Environment.ProcessPath + "\"";

    private void ApplySteamButtons(RunnerProfile? p)
    {
        if (SteamMenuButton == null || MiniXsSteamButton == null) return;
        var key = SteamRunnerKey(p);
        // The dock button sits last in the Launch action row; MiniXS has its own row, so it gets its own button.
        SteamMenuButton.Visibility = key != null && !IsMiniXs(p) ? Visibility.Visible : Visibility.Collapsed;
        MiniXsSteamButton.Visibility = key != null && IsMiniXs(p) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Called from the Larp Based page's refresh: the menu shows for the selected CNF runner (not Original CNF).</summary>
    private void ApplyCnfSteamButton()
    {
        if (CnfSteamButton == null) return;
        CnfSteamButton.Visibility = SteamCnfKey(CnfActive) != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CloseSteamMenus()
    {
        SteamMenu.IsOpen = false;
        MiniXsSteamMenu.IsOpen = false;
        CnfSteamMenu.IsOpen = false;
    }

    private void SteamMenu_Click(object sender, RoutedEventArgs e)
    {
        if (SteamRunnerKey(Selected) == null) return;
        var popup = ReferenceEquals(sender, MiniXsSteamButton) ? MiniXsSteamMenu : SteamMenu;
        var open = !popup.IsOpen;
        CloseSteamMenus();
        popup.IsOpen = open;
    }

    private void CnfSteamMenu_Click(object sender, RoutedEventArgs e)
    {
        if (SteamCnfKey(CnfActive) == null) return;
        var open = !CnfSteamMenu.IsOpen;
        CloseSteamMenus();
        CnfSteamMenu.IsOpen = open;
    }

    private void SteamAdd_Click(object sender, RoutedEventArgs e)
    {
        CloseSteamMenus();
        var p = Selected;
        if (p == null || SteamRunnerKey(p) is not { } key) return;
        SteamAddTo(key, p.Name);
    }

    private void SteamInput_Click(object sender, RoutedEventArgs e)
    {
        CloseSteamMenus();
        var p = Selected;
        if (p == null || SteamRunnerKey(p) is not { } key) return;
        SteamInputFor(key, p.Name);
    }

    private void CnfSteamAdd_Click(object sender, RoutedEventArgs e)
    {
        CloseSteamMenus();
        if (SteamCnfKey(CnfActive) is not { } key) return;
        SteamAddTo(key, CnfDisplayName(CnfActive));
    }

    private void CnfSteamInput_Click(object sender, RoutedEventArgs e)
    {
        CloseSteamMenus();
        if (SteamCnfKey(CnfActive) is not { } key) return;
        SteamInputFor(key, CnfDisplayName(CnfActive));
    }

    private void SteamAddTo(string key, string runnerName)
    {
        var steam = SteamShortcuts.SteamDir();
        if (steam == null)
        {
            System.Windows.MessageBox.Show("Steam was not found on this computer (no SteamPath in the registry).",
                "Add to Steam", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (SteamShortcuts.IsRunning())
        {
            System.Windows.MessageBox.Show("Close Steam first, then try again. Steam rewrites its shortcut file while it runs, so the change would be lost.",
                "Add to Steam", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var exe = Environment.ProcessPath ?? "";
        var dir = Path.GetDirectoryName(exe) ?? "";
        var name = SteamShortcutName(runnerName);
        var result = SteamShortcuts.AddShortcut(steam, SteamQuotedExe(), "\"" + dir + "\"", name,
            $"--play {key}{SteamLaunchSuffix}");

        var lines = new List<string>();
        if (result.Added > 0) lines.Add($"Added \"{name}\" to {result.Added} Steam account(s).");
        if (result.Updated > 0) lines.Add($"Updated \"{name}\" in {result.Updated} Steam account(s).");
        if (result.Added == 0 && result.Updated == 0 && result.Errors.Count == 0) lines.Add("No Steam account folder was found.");
        lines.AddRange(result.Errors);
        lines.Add("Start Steam again to see it in your library.");
        System.Windows.MessageBox.Show(string.Join(Environment.NewLine, lines), "Add to Steam",
            MessageBoxButton.OK, result.Errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void SteamInputFor(string key, string runnerName)
    {
        var id = SteamShortcuts.AppId(SteamQuotedExe(), SteamShortcutName(runnerName));
        try
        {
            Process.Start(new ProcessStartInfo($"steam://controllerconfig/{id}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not open Steam Input: " + ex.Message, "Steam Input",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>The two Settings switches show ON or OFF in their text (the XAML text is only the start value).</summary>
    private void SteamUpdateLabels()
    {
        if (SteamShowGameNameToggle == null || SteamShowRunnerNameToggle == null) return;
        SteamShowGameNameToggle.Content = SteamShowGameNameToggle.IsChecked == true ? "Show game name in Steam: ON" : "Show game name in Steam: OFF";
        SteamShowRunnerNameToggle.Content = SteamShowRunnerNameToggle.IsChecked == true ? "Show runner name in Steam: ON" : "Show runner name in Steam: OFF";
    }

    private void SteamShowGameName_Changed(object sender, RoutedEventArgs e)
    {
        if (_config is null) return;
        var enabled = SteamShowGameNameToggle.IsChecked == true;
        SteamUpdateLabels();
        if (_config.SteamShowGameName == enabled) return;
        _config.SteamShowGameName = enabled;
        _configService.Save(_config);
    }

    private void SteamShowRunnerName_Changed(object sender, RoutedEventArgs e)
    {
        if (_config is null) return;
        var enabled = SteamShowRunnerNameToggle.IsChecked == true;
        SteamUpdateLabels();
        if (_config.SteamShowRunnerName == enabled) return;
        _config.SteamShowRunnerName = enabled;
        _configService.Save(_config);
    }

    private void SteamGameName_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_config is null || SteamGameNameBox is null) return;
        var text = SteamGameNameBox.Text.Trim();
        if (_config.SteamGameName == text) return;
        _config.SteamGameName = text;
        _configService.Save(_config);
    }
}
