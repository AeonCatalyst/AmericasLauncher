// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// Auto Mod Installer (Mods page): GTA6 Custom Radio (kunaiss/GTA-6-Custom-Radio-Station). This is a test install into
/// each runner's mods folder: the release zip's plugins\gta6-custom-radio.asi goes to mods\gta6-custom-radio.asi, and its
/// plugins\gta6-custom-radio folder (music, settings, fonts, index files) to mods\gta6-custom-radio\. The author's own
/// installer puts them in plugins\ instead, next to VISE, so this may not load: check the radio.log after a start.
/// </summary>
public partial class MainWindow
{
    private const string RadioApi = "https://api.github.com/repos/kunaiss/GTA-6-Custom-Radio-Station/releases/latest";
    private const string RadioReleasesApi = "https://api.github.com/repos/kunaiss/GTA-6-Custom-Radio-Station/releases?per_page=30";
    private const string RadioPage = "https://github.com/kunaiss/GTA-6-Custom-Radio-Station";
    private const string RadioZip = "GTA6-Custom-Radio.zip";
    private const string RadioAsi = "gta6-custom-radio.asi";
    private const string RadioDataName = "gta6-custom-radio";

    private string? _radioLatestTag;   // null until "Check for updates" (or Install) has read the release
    private string? _radioLatestUrl;
    private bool _radioBusy;

    private static string RadioRunnerName(string key) => AchievementsRunnerName(key);
    private static string RadioModsFolder(string key) => AchievementsModsFolder(key);

    private List<string> RadioInstalledRunners() =>
        new[] { AchKeyVodka, AchKeyCommunity, AchKeyAmd, AchKeyMiniXs }
            .Where(k => _config.RadioInstalled.ContainsKey(k)).ToList();

    private void RefreshRadioPanel()
    {
        if (RadioInstallButton == null) return;
        var installed = RadioInstalledRunners();
        var hasUpdate = _radioLatestTag != null && installed.Any(k =>
            !string.Equals(_config.RadioInstalled[k], _radioLatestTag, StringComparison.OrdinalIgnoreCase));

        RadioInstallButton.IsEnabled = !_radioBusy;
        RadioCheckButton.IsEnabled = !_radioBusy;
        RadioMusicButton.IsEnabled = !_radioBusy && installed.Count > 0;
        RadioDeleteButton.IsEnabled = !_radioBusy && installed.Count > 0;

        RadioRunnersText.Text = installed.Count == 0
            ? "Not installed for any runner."
            : "Installed for: " + string.Join(", ", installed.Select(k => $"{RadioRunnerName(k)} ({_config.RadioInstalled[k]})"));

        RadioStatusText.Text = _radioBusy ? "Working..."
            : _radioLatestTag == null ? ""
            : hasUpdate ? $"Update available: {_radioLatestTag}"
            : installed.Count == 0 ? $"Latest version: {_radioLatestTag}"
            : $"Up to date ({_radioLatestTag}).";
    }

    /// <summary>Reads the tag and the zip's download URL of one release. The URL is empty when the release has no zip.</summary>
    private static (string Tag, string Url) RadioReadRelease(System.Text.Json.JsonElement release)
    {
        var tag = JsonText(release, "tag_name");
        if (release.TryGetProperty("assets", out var assets) && assets.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (string.Equals(JsonText(asset, "name"), RadioZip, StringComparison.OrdinalIgnoreCase))
                    return (tag, JsonText(asset, "browser_download_url"));
            }
        }
        return (tag, "");
    }

    /// <summary>Reads the newest release. Returns false (with a message) when it cannot.</summary>
    private async Task<bool> RadioFetchLatestAsync()
    {
        try
        {
            using var resp = await ApiHttp.GetAsync(RadioApi);
            resp.EnsureSuccessStatusCode();
            using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var (tag, url) = RadioReadRelease(doc.RootElement);
            if (tag.Length == 0 || url.Length == 0) throw new InvalidOperationException("the newest release has no " + RadioZip + ".");
            _radioLatestTag = tag;
            _radioLatestUrl = url;
            return true;
        }
        catch (Exception ex)
        {
            _radioLatestTag = null;
            _radioLatestUrl = null;
            LocBox.Show("Could not read the GTA6 Custom Radio release page: " + ex.Message, "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    /// <summary>Reads up to 30 releases that have the zip, newest first.</summary>
    private static async Task<List<(string Tag, string Url)>> RadioFetchReleasesAsync()
    {
        var list = new List<(string Tag, string Url)>();
        using var resp = await ApiHttp.GetAsync(RadioReleasesApi);
        resp.EnsureSuccessStatusCode();
        using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return list;
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            var (tag, url) = RadioReadRelease(release);
            if (tag.Length > 0 && url.Length > 0) list.Add((tag, url));
        }
        return list;
    }

    private async void RadioCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_radioBusy) return;
        _radioBusy = true;
        RefreshRadioPanel();
        try { await RadioFetchLatestAsync(); }
        finally { _radioBusy = false; }
        RefreshRadioPanel();
    }

    private void RadioGitHub_Click(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(RadioPage) { UseShellExecute = true });

    /// <summary>Opens the music folder of the runners it is installed for (the first one, when there are several).</summary>
    private void RadioMusic_Click(object sender, RoutedEventArgs e)
    {
        var installed = RadioInstalledRunners();
        if (installed.Count == 0) return;
        var music = Path.Combine(RadioModsFolder(installed[0]), RadioDataName, "music");
        try
        {
            Directory.CreateDirectory(music);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{music}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not open the music folder: " + ex.Message, "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Deletes only gta6-custom-radio.asi from the runners it is installed for. Music and settings are kept.</summary>
    private void RadioDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_radioBusy) return;
        var installed = RadioInstalledRunners();
        if (installed.Count == 0) return;
        if (LocBox.Show("Delete gta6-custom-radio.asi from: " + string.Join(", ", installed.Select(RadioRunnerName)) +
                "? Other mods are not touched. The gta6-custom-radio folder (music, settings) is kept.",
                "GTA6 Custom Radio", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var errors = new List<string>();
        foreach (var key in installed)
        {
            try
            {
                ModPackage.Delete(RadioModsFolder(key), RadioAsi);
                _config.RadioInstalled.Remove(key);
            }
            catch (Exception ex) { errors.Add(RadioRunnerName(key) + ": " + ex.Message); }
        }
        _configService.Save(_config);
        RefreshRadioPanel();
        RefreshModsPage();
        if (errors.Count > 0)
            LocBox.Show("Could not delete everything: " + string.Join("; ", errors), "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Asks which runner(s) to install into. Installed runners start checked. Null when cancelled.</summary>
    private List<string>? RadioAskRunners(List<string> preselected)
    {
        CheckBox RunnerBox(string label, string key) => new()
        {
            Content = label,
            IsChecked = preselected.Contains(key),
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 13,
            Foreground = ThemeBrushes.Get("Text.Primary")
        };
        var vodkaBox = RunnerBox("Vodka", AchKeyVodka);
        var communityBox = RunnerBox("Larpcity (Community)", AchKeyCommunity);
        var amdBox = RunnerBox("Larp-AMD", AchKeyAmd);
        var miniXsBox = RunnerBox("MiniXS", AchKeyMiniXs);
        var ok = new Button { Content = "Install", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(18, 8, 18, 8), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        var win = NewDialog("GTA6 Custom Radio", 460, 330);
        var picked = false;
        ok.Click += (_, _) =>
        {
            if (vodkaBox.IsChecked != true && communityBox.IsChecked != true && amdBox.IsChecked != true && miniXsBox.IsChecked != true)
            {
                LocBox.Show(win, "Choose at least one runner.", "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            picked = true;
            win.Close();
        };
        win.Content = DialogLayout(new UIElement[]
        {
            Txt("Install into the mods folder of:", 14, "Text.Heading"),
            vodkaBox,
            communityBox,
            amdBox,
            miniXsBox
        }, ok, cancel);
        win.ShowDialog();
        if (!picked) return null;

        var chosen = new List<string>();
        if (vodkaBox.IsChecked == true) chosen.Add(AchKeyVodka);
        if (communityBox.IsChecked == true) chosen.Add(AchKeyCommunity);
        if (amdBox.IsChecked == true) chosen.Add(AchKeyAmd);
        if (miniXsBox.IsChecked == true) chosen.Add(AchKeyMiniXs);
        return chosen;
    }

    private void RadioInstallMenu_Click(object sender, RoutedEventArgs e)
    {
        if (_radioBusy) return;
        RadioInstallMenu.IsOpen = true;
    }

    /// <summary>Install: downloads the newest zip.</summary>
    private async void RadioInstallLatest_Click(object sender, RoutedEventArgs e)
    {
        RadioInstallMenu.IsOpen = false;
        if (_radioBusy) return;
        if (_radioLatestTag == null || _radioLatestUrl == null)
        {
            _radioBusy = true;
            RefreshRadioPanel();
            try { await RadioFetchLatestAsync(); }
            finally { _radioBusy = false; }
            RefreshRadioPanel();
            if (_radioLatestTag == null || _radioLatestUrl == null) return;
        }
        await RadioInstallAsync(_radioLatestTag!, _radioLatestUrl!);
    }

    /// <summary>Install old: the user picks an earlier release, then the runners, then that release is installed.</summary>
    private async void RadioInstallOld_Click(object sender, RoutedEventArgs e)
    {
        RadioInstallMenu.IsOpen = false;
        if (_radioBusy) return;

        _radioBusy = true;
        RefreshRadioPanel();
        List<(string Tag, string Url)> releases;
        try { releases = await RadioFetchReleasesAsync(); }
        catch (Exception ex)
        {
            LocBox.Show("Could not read the GTA6 Custom Radio releases: " + ex.Message, "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        finally
        {
            _radioBusy = false;
            RefreshRadioPanel();
        }
        if (releases.Count == 0)
        {
            LocBox.Show("No GTA6 Custom Radio release with " + RadioZip + " was found.", "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var (tag, url) = RadioPickRelease(releases);
        if (tag == null || url == null) return;
        await RadioInstallAsync(tag, url);
    }

    /// <summary>Lists the releases, one button each. Returns the picked release, or nulls when closed.</summary>
    private (string? Tag, string? Url) RadioPickRelease(List<(string Tag, string Url)> releases)
    {
        var win = NewDialog("Install an older GTA6 Custom Radio", 520, 560);
        string? pickedTag = null, pickedUrl = null;
        var stack = new StackPanel();
        foreach (var (tag, url) in releases)
        {
            var label = tag + (string.Equals(tag, _radioLatestTag, StringComparison.OrdinalIgnoreCase) ? "  (newest)" : "");
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            button.Click += (_, _) =>
            {
                pickedTag = tag;
                pickedUrl = url;
                win.Close();
            };
            stack.Children.Add(button);
        }
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[]
        {
            Txt("Choose a GTA6 Custom Radio version to download:", 14, "Text.Heading"),
            new ScrollViewer { Content = stack, Height = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        }, close);
        win.ShowDialog();
        return (pickedTag, pickedUrl);
    }

    /// <summary>
    /// Downloads one release's zip, unpacks it, and copies the mod into each chosen runner's mods folder: the .asi
    /// through ModPackage, the data folder file by file. Settings, music and the fonts are updated the way the author
    /// does: index files and fonts/theme are replaced, anything else already there is kept.
    /// </summary>
    private async Task RadioInstallAsync(string tag, string url)
    {
        var chosen = RadioAskRunners(RadioInstalledRunners());
        if (chosen == null || chosen.Count == 0) return;

        _radioBusy = true;
        RefreshRadioPanel();
        var errors = new List<string>();
        try
        {
            var asi = await RadioDownloadAndUnpackAsync(tag, url);
            var dataDir = Path.Combine(Path.GetDirectoryName(asi)!, RadioDataName);
            foreach (var key in chosen)
            {
                var mods = RadioModsFolder(key);
                try
                {
                    using (var stream = File.OpenRead(asi))
                        ModPackage.Install(stream, mods, RadioAsi, mods);
                    RadioCopyData(dataDir, Path.Combine(mods, RadioDataName));
                    _config.RadioInstalled[key] = tag;
                }
                catch (Exception ex) { errors.Add(RadioRunnerName(key) + ": " + ex.Message); }
            }
            _configService.Save(_config);
        }
        catch (Exception ex)
        {
            errors.Add(ex.Message);
        }
        finally { _radioBusy = false; }
        RefreshRadioPanel();
        RefreshModsPage();
        if (errors.Count > 0)
            LocBox.Show("Could not install GTA6 Custom Radio: " + string.Join("; ", errors), "GTA6 Custom Radio", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Downloads the zip into the launcher's own folder, unpacks it there, and returns the unpacked .asi.</summary>
    private async Task<string> RadioDownloadAndUnpackAsync(string tag, string url)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher", "radio",
            System.Text.RegularExpressions.Regex.Replace(tag, @"[^\w.\-]", "_"));
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        var zip = Path.Combine(root, RadioZip);
        using (var resp = await NvidiaHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(zip);
            await resp.Content.CopyToAsync(fs);
        }
        var pkg = Path.Combine(root, "package");
        ZipFile.ExtractToDirectory(zip, pkg);
        File.Delete(zip);

        var asi = Directory.EnumerateFiles(pkg, RadioAsi, SearchOption.AllDirectories)
            .FirstOrDefault(f => string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "plugins", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The zip has no plugins\\" + RadioAsi + ".");
        return asi;
    }

    /// <summary>
    /// Copies the data folder. Index files (*.lsix), fonts and the menu theme are replaced; everything else (music,
    /// radio.ini, youtube.txt, logo, state) is only copied when it is not there yet, so your own files are kept.
    /// </summary>
    private static void RadioCopyData(string source, string destination)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("The zip has no " + RadioDataName + " folder.");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, rel);
            var replace = Path.GetExtension(file).Equals(".lsix", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("fonts" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("radio-menu-theme" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (!replace && File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
