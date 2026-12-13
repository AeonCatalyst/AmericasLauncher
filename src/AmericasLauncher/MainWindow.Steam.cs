using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// Vodka only: "Add to Steam" writes a non-Steam shortcut that starts this launcher with "--play vodka --exit-on-close",
// so Steam Input applies to the launcher and to the game it starts. "Steam Input" opens Steam's controller settings for it.
public partial class MainWindow
{
    private const string SteamVodkaName = "Vodka";
    private const string SteamVodkaArgs = "--play vodka --exit-on-close";

    private static string SteamQuotedExe() => "\"" + Environment.ProcessPath + "\"";

    private static uint SteamVodkaAppId() =>
        SteamShortcuts.AppId(SteamQuotedExe(), SteamVodkaName);

    private void ApplySteamButtons()
    {
        if (SteamAddButton == null || SteamInputButton == null) return;
        var show = Selected != null && IsVodka(Selected);
        SteamAddButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SteamInputButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SteamAdd_Click(object sender, RoutedEventArgs e)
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
        var result = SteamShortcuts.AddShortcut(steam, SteamQuotedExe(), "\"" + dir + "\"", SteamVodkaName, SteamVodkaArgs);

        var lines = new List<string>();
        if (result.Added > 0) lines.Add($"Added to {result.Added} Steam account(s).");
        if (result.AlreadyThere > 0) lines.Add($"Already there in {result.AlreadyThere} account(s).");
        if (result.Added == 0 && result.AlreadyThere == 0 && result.Errors.Count == 0) lines.Add("No Steam account folder was found.");
        lines.AddRange(result.Errors);
        lines.Add("Start Steam again. The shortcut is named \"Vodka\" in your library.");
        System.Windows.MessageBox.Show(string.Join(Environment.NewLine, lines), "Add to Steam",
            MessageBoxButton.OK, result.Errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void SteamInput_Click(object sender, RoutedEventArgs e)
    {
        var id = SteamVodkaAppId();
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
}
