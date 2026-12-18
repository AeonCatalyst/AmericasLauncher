// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// The ViceX mod on the Mods page: Install asks which runner it is for, then copies ViceX's mods folder into that runner.
public partial class MainWindow
{
    private bool _viceXBusy;

    private sealed record ViceXTarget(string Key, string Name, string ModsFolder);

    private static List<ViceXTarget> ViceXTargets() =>
    [
        new("vodka", "Vodka", RunnerService.VodkaModsDirectory),
        new("vodka-rdna", "Vodka-RDNA", Path.Combine(RunnerService.VodkaRdnaRoot, "mods")),
        new("larpcity", "Larpcity", CnfCommunityModsPath),
        new("darner", "Darner", Path.Combine(VictoryHome(), "mods")),
    ];

    /// <summary>Asks which runner ViceX is for. Null when cancelled.</summary>
    private ViceXTarget? AskViceXTarget()
    {
        var targets = ViceXTargets();
        var radios = targets.Select((t, i) => new RadioButton
        {
            Content = $"{t.Name}   ({t.ModsFolder})",
            GroupName = "ViceXRunner",
            IsChecked = i == 0,
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 13,
            Foreground = Themed("Text.Primary")
        }).ToList();
        var stack = new StackPanel();
        stack.Children.Add(Txt("Which runner is ViceX for?", 14, "Text.Heading"));
        foreach (var radio in radios) stack.Children.Add(radio);

        ViceXTarget? chosen = null;
        var ok = new Button { Content = "Install", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(18, 8, 18, 8), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        var win = NewDialog("Install ViceX", 640, 300);
        ok.Click += (_, _) =>
        {
            var index = radios.FindIndex(r => r.IsChecked == true);
            if (index >= 0) chosen = targets[index];
            win.Close();
        };
        win.Content = DialogLayout(stack, ok, cancel);
        win.ShowDialog();
        return chosen;
    }

    private async void ViceXInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_viceXBusy) return;
        var target = AskViceXTarget();
        if (target == null) return;
        var gameFolder = Path.GetDirectoryName(target.ModsFolder);
        if (string.IsNullOrEmpty(gameFolder) || !Directory.Exists(gameFolder))
        {
            LocBox.Show($"{target.Name} is not installed yet. Install it first, then install ViceX.", "Install ViceX",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _viceXBusy = true;
        ViceXStatusText.Text = $"Installing for {target.Name}...";
        try
        {
            var releases = await ViceXService.ListAsync(ApiHttp);
            if (releases.Count == 0) throw new InvalidOperationException("No ViceX release with a vX.Y.Z tag was found.");
            var release = releases[0];
            var mods = await ViceXService.DownloadModsAsync(ApiHttp, release, Log, CancellationToken.None);
            var count = ViceXService.CopyInto(mods, target.ModsFolder, Log);
            ViceXService.SetInstalled(target.Key, release.Tag);
            ViceXStatusText.Text = $"Installed for {target.Name}: {release.Tag} ({count} files).";
            Log($"[ok] ViceX {release.Tag} installed for {target.Name} in {target.ModsFolder}.");
        }
        catch (Exception ex)
        {
            Log("[!!] ViceX: " + ex.Message);
            ViceXStatusText.Text = "Install did not finish. Check the log.";
        }
        finally
        {
            _viceXBusy = false;
            RefreshViceXPanel();
        }
    }

    private void ViceXGitHub_Click(object sender, RoutedEventArgs e) =>
        AmericasLauncher.Services.ExternalLink.Open("https://github.com/" + ViceXService.Repo);

    /// <summary>The card's line and the detail's line: which runners have ViceX, and at which tag.</summary>
    private void RefreshViceXPanel()
    {
        if (ViceXRunnersText == null) return;
        var installed = ViceXService.Installed();
        var names = ViceXTargets().Where(t => installed.ContainsKey(t.Key)).Select(t => $"{t.Name} ({installed[t.Key]})").ToList();
        ViceXRunnersText.Text = names.Count == 0 ? "Not installed for any runner." : "Installed for " + string.Join(", ", names);
    }
}
