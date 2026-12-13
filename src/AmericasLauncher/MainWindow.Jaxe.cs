// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// Jaxe (git.gtahub.st/MrEikka/jaxe, mirrored on GitHub as JaxeMaster/Jaxe): a standalone program for AMD Radeon
// cards with its own launcher window ("jaxe Launcher.cmd"), which picks the card's profile, compiles the shaders and
// starts the game. The launcher only downloads, unpacks and starts it.
// Unlike FoxHound, Jaxe keeps the player's files inside its own folder (jaxe.ini, data = saves, cache, logs,
// ultrawide), so an install or update never deletes the folder: the release is unpacked over it and those are kept,
// the same way Jaxe's own updater does it.
public partial class MainWindow
{
    private const string JaxeRepo = "MrEikka/jaxe";
    private const string JaxeMirrorRepo = "JaxeMaster/Jaxe";
    private const string JaxePage = "https://git.gtahub.st/" + JaxeRepo + "/releases";
    private const string JaxeLauncherName = "jaxe Launcher.cmd";

    /// <summary>What the player made: kept when a release is unpacked over the folder (as in Jaxe's own updater).</summary>
    private static readonly string[] JaxeKeep = { "jaxe.ini", "data", "cache", "logs", "ultrawide" };

    private bool _jaxeBusy;
    private string? _jaxeNote;   // the last result or problem, shown instead of the default status line

    /// <summary>The folder the user picked for Jaxe (Folders page). Empty means the default folder.</summary>
    internal static string JaxeFolderOverride = "";

    // Not %LOCALAPPDATA%\jaxe: Jaxe keeps its shared shader cache there and treats an install inside it differently.
    private static string JaxeRoot => string.IsNullOrWhiteSpace(JaxeFolderOverride) ? Path.Combine(Paths.Root, "jaxe") : JaxeFolderOverride;
    private static string JaxeLauncher => Path.Combine(JaxeRoot, JaxeLauncherName);
    private static string JaxeScript => Path.Combine(JaxeRoot, "jaxe.ps1");
    private static string JaxeExe => Path.Combine(JaxeRoot, "bin", "jaxe.exe");
    private static bool JaxeInstalled => File.Exists(JaxeExe) && File.Exists(JaxeScript);

    /// <summary>
    /// The installed version, from the version.txt Jaxe writes (also when it updates itself from its own window), so
    /// an update made there is not offered again here. Empty when it is not known.
    /// </summary>
    private static string JaxeVersion
    {
        get
        {
            try
            {
                var file = Path.Combine(JaxeRoot, "version.txt");
                return File.Exists(file) ? File.ReadAllText(file).Trim().TrimStart('v', 'V') : "";
            }
            catch { return ""; }
        }
    }

    /// <summary>The line under its name on Launch: what it is doing, else the last result, else where it is installed.</summary>
    private string JaxeStatus =>
        _jaxeBusy ? _jaxeProgress
        : _jaxeNote ?? (JaxeInstalled
            ? $"Installed in {JaxeRoot}" + (JaxeVersion.Length == 0 ? "" : $" (release v{JaxeVersion})")
            : "Not installed yet. Click Install.");

    private string _jaxeProgress = "";   // what it is doing while busy ("Downloading Jaxe...")

    /// <summary>Shows what a running download or check is doing.</summary>
    private void SetJaxeProgress(string text)
    {
        _jaxeProgress = text;
        UpdateJaxeState();
    }

    /// <summary>Its card and panel on the Launch page follow its state (installed, busy, the status line).</summary>
    private void UpdateJaxeState() => SyncPageRunnerStates();

    private sealed record JaxeRelease(string Tag, string Url, long Size, bool Prerelease);

    /// <summary>
    /// Releases that have a jaxe-v*.zip, newest first. From GitHub first: Jaxe's own updater uses it too, because
    /// downloads from git.gtahub.st stalled just before their end. git.gtahub.st only when GitHub can't be reached.
    /// </summary>
    private static async Task<List<JaxeRelease>> JaxeReleasesAsync(bool latestOnly)
    {
        var urls = latestOnly
            ? new[] { $"https://api.github.com/repos/{JaxeMirrorRepo}/releases/latest", $"https://git.gtahub.st/api/v1/repos/{JaxeRepo}/releases/latest" }
            : new[] { $"https://api.github.com/repos/{JaxeMirrorRepo}/releases?per_page=30", $"https://git.gtahub.st/api/v1/repos/{JaxeRepo}/releases?limit=30" };
        Exception? last = null;
        foreach (var url in urls)
        {
            try
            {
                using var resp = await ApiHttp.GetAsync(url);
                resp.EnsureSuccessStatusCode();
                using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var list = new List<JaxeRelease>();
                var releases = doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array
                    ? doc.RootElement.EnumerateArray().ToList()
                    : new List<System.Text.Json.JsonElement> { doc.RootElement };
                foreach (var rel in releases)
                {
                    if (rel.TryGetProperty("draft", out var draft) && draft.ValueKind == System.Text.Json.JsonValueKind.True) continue;
                    var tag = JsonText(rel, "tag_name");
                    var pre = rel.TryGetProperty("prerelease", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.True;
                    if (!rel.TryGetProperty("assets", out var assets) || assets.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var name = JsonText(asset, "name");
                        if (!name.StartsWith("jaxe-v", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                        var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                        var download = JsonText(asset, "browser_download_url");
                        if (tag.Length > 0 && download.Length > 0) list.Add(new JaxeRelease(tag, download, size, pre));
                        break;
                    }
                }
                return list;
            }
            catch (Exception ex) { last = ex; }
        }
        throw last ?? new InvalidOperationException("no answer");
    }

    /// <summary>Install last: the newest stable release (GitHub's "latest" never returns a prerelease).</summary>
    private async void JaxeInstallLast_Click(object sender, RoutedEventArgs e)
    {
        JaxeInstallMenu.IsOpen = false;
        await JaxeInstallAsync(null);
    }

    /// <summary>Install old: lists every release, experimental ones included, and installs the one picked.</summary>
    private async void JaxeInstallOld_Click(object sender, RoutedEventArgs e)
    {
        JaxeInstallMenu.IsOpen = false;
        if (_jaxeBusy) return;
        _jaxeBusy = true;
        _jaxeNote = null;
        SetJaxeProgress("Loading releases...");
        UpdateJaxeState();
        List<JaxeRelease> releases;
        try { releases = await JaxeReleasesAsync(latestOnly: false); }
        catch (Exception ex)
        {
            _jaxeNote = $"Could not load the releases: {ex.Message}";
            return;
        }
        finally
        {
            _jaxeBusy = false;
            UpdateJaxeState();
        }

        if (releases.Count == 0)
        {
            LocBox.Show("No releases with a jaxe zip were found.", "Install old", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var win = NewDialog("Install an older version", 520, 560);
        var list = new StackPanel();
        var mine = JaxeVersion;
        foreach (var release in releases)
        {
            var installed = mine.Length > 0 && string.Equals(release.Tag.TrimStart('v', 'V'), mine, StringComparison.OrdinalIgnoreCase);
            var label = release.Tag + (release.Prerelease ? "  " + Localizer.T("(experimental)") : "") + (installed ? "  " + Localizer.T("(installed)") : "");
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6),
                ToolTip = release.Tag
            };
            button.Click += async (_, _) =>
            {
                win.Close();
                await JaxeInstallAsync(release);
            };
            list.Children.Add(button);
        }
        var scroll = new ScrollViewer { Content = list, Height = 410, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a Jaxe release to download:", 14, "Text.Heading"), scroll }, close);
        win.ShowDialog();
    }

    /// <summary>
    /// Downloads the zip of the given release (or, without one, the newest stable release) and unpacks it over Jaxe's
    /// folder. jaxe.ini, saves, the shader cache, logs and ultrawide are kept when they are already there.
    /// </summary>
    private async Task JaxeInstallAsync(JaxeRelease? picked)
    {
        if (_jaxeBusy) return;
        _jaxeBusy = true;
        _jaxeNote = null;
        SetJaxeProgress("Downloading Jaxe...");
        UpdateJaxeState();
        var target = JaxeRoot;
        var temp = Path.Combine(Path.GetTempPath(), "AmericasLauncher-jaxe-" + Guid.NewGuid().ToString("N"));
        try
        {
            var release = picked ?? (await JaxeReleasesAsync(latestOnly: true)).FirstOrDefault()
                ?? throw new InvalidOperationException("the latest release has no jaxe zip. Use the Releases page.");
            Directory.CreateDirectory(temp);
            var zip = Path.Combine(temp, "jaxe.zip");
            await ReleaseDownload.DownloadAsync(NvidiaHttp, release.Url, zip);
            // A download that stopped short is not unpacked over the install.
            var got = new FileInfo(zip).Length;
            if (release.Size > 0 && got != release.Size)
                throw new InvalidOperationException($"the download is incomplete ({got} of {release.Size} bytes).");
            // The zip must match the SHA-256 its publisher lists before anything in it is unpacked or run.
            await DownloadCheck.EnsureFileAsync(NvidiaHttp, release.Url, zip);

            SetJaxeProgress("Unpacking...");
            var unpacked = Path.Combine(temp, "x");
            await Task.Run(() => ZipFile.ExtractToDirectory(zip, unpacked));
            // The folder that holds jaxe.ps1 is the release (a zip may wrap everything in one folder).
            var source = Directory.GetFiles(unpacked, "jaxe.ps1", SearchOption.AllDirectories)
                .Select(Path.GetDirectoryName).OrderBy(d => d!.Length).FirstOrDefault()
                ?? throw new InvalidOperationException("the zip has no jaxe launcher.");
            if (!File.Exists(Path.Combine(source, JaxeLauncherName)))
                throw new InvalidOperationException("the zip has no jaxe launcher.");

            if (target != JaxeRoot) throw new IOException("Jaxe's folder changed. Start the install again.");
            Directory.CreateDirectory(target);
            var root = target;
            // The game or Jaxe's own window keeps some of its files open (jaxe.exe, jaxe.ico): found before anything
            // is copied, so an install never stops half-way.
            if (JaxeFilesInUse(source, root))
                throw new InvalidOperationException("Jaxe or its launcher window is still open. Close them, then install again.");
            await Task.Run(() => CopyJaxeRelease(source, root));
            File.WriteAllText(Path.Combine(root, "version.txt"), release.Tag.TrimStart('v', 'V'));
            _jaxeNote = null;
        }
        catch (Exception ex)
        {
            _jaxeNote = $"Install failed: {ex.Message}";
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); } catch { /* temp files */ }
            _jaxeBusy = false;
            UpdateJaxeState();
        }
    }

    /// <summary>True when a file the release would replace is open in another program.</summary>
    private static bool JaxeFilesInUse(string source, string root)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (JaxeKeep.Contains(relative.Split(Path.DirectorySeparatorChar)[0], StringComparer.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(root, relative);
            if (!File.Exists(target)) continue;
            try { using var _ = new FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { /* read-only files are replaced below */ }
        }
        return false;
    }

    /// <summary>Copies the release over Jaxe's folder; what the player made (JaxeKeep) is left as it is when it exists.</summary>
    private static void CopyJaxeRelease(string source, string root)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            var name = Path.GetFileName(entry);
            var target = Path.Combine(root, name);
            if (JaxeKeep.Contains(name, StringComparer.OrdinalIgnoreCase) && (File.Exists(target) || Directory.Exists(target))) continue;
            if (Directory.Exists(entry)) CopyJaxeFolder(entry, target);
            else CopyJaxeFile(entry, target);
        }
    }

    private static void CopyJaxeFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) CopyJaxeFile(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) CopyJaxeFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    private static void CopyJaxeFile(string from, string to)
    {
        if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
        File.Copy(from, to, overwrite: true);
    }

    private async void JaxeCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_jaxeBusy) return;
        _jaxeBusy = true;
        _jaxeNote = null;
        SetJaxeProgress("Checking for updates...");
        UpdateJaxeState();
        try
        {
            var latest = (await JaxeReleasesAsync(latestOnly: true)).FirstOrDefault();
            var mine = JaxeVersion;
            var tag = latest?.Tag ?? "";
            _jaxeNote = tag.Length == 0 ? "Could not read the latest release."
                : mine.Length == 0 ? $"Latest release: {tag}. The installed version is unknown: click Install to update."
                : VersionComparer.Instance.Compare(VersionNumbers(tag), VersionNumbers(mine)) <= 0 ? $"Up to date (release v{mine})."
                : $"A new release is available (v{mine} -> {tag}). Click Install to update.";
        }
        catch
        {
            _jaxeNote = "Could not check for updates (offline?).";
        }
        finally
        {
            _jaxeBusy = false;
            UpdateJaxeState();
        }
    }

    /// <summary>
    /// Play: Jaxe's own script with -NoGui, which starts the game with the settings saved in jaxe.ini (the same thing
    /// Play in Jaxe's window does), so every setting is Jaxe's own. Before the first run there is no jaxe.ini yet (no
    /// game folder, profile or compiled shaders), so Jaxe's window opens instead.
    /// </summary>
    private void JaxePlay_Click(object sender, RoutedEventArgs e)
    {
        if (!JaxeInstalled) return;
        if (!File.Exists(Path.Combine(JaxeRoot, "jaxe.ini")))
        {
            _jaxeNote = "First start: choose your game folder and graphics card profile in Jaxe's window, then press Play there. After that, Play here uses those settings.";
            UpdateJaxeState();
            JaxeOpen_Click(sender, e);
            return;
        }
        if (Process.GetProcessesByName("jaxe").Length > 0)
        {
            _jaxeNote = "Jaxe is already running.";
            UpdateJaxeState();
            return;
        }
        try
        {
            var starter = StartJaxeScript(noGui: true);
            _jaxeNote = "Starting the game with your Jaxe settings. Its log is in the logs folder of Jaxe.";
            WatchJaxeGame(starter);
        }
        catch (Exception ex)
        {
            _jaxeNote = $"Could not start Jaxe: {ex.Message}";
        }
        UpdateJaxeState();
    }

    /// <summary>Jaxe Settings: Jaxe's own window, with every setting, the card's profile, the shader compile and its updates.</summary>
    private void JaxeOpen_Click(object sender, RoutedEventArgs e)
    {
        if (!JaxeInstalled) return;
        // Already open (or still opening): its window comes to the front instead of a second copy starting.
        if (_jaxeWindow is { HasExited: false } open)
        {
            open.Refresh();
            var hwnd = new Windows.Win32.Foundation.HWND(open.MainWindowHandle);
            if (open.MainWindowHandle != IntPtr.Zero)
            {
                if (Windows.Win32.PInvoke.IsIconic(hwnd)) Windows.Win32.PInvoke.ShowWindow(hwnd, Windows.Win32.UI.WindowsAndMessaging.SHOW_WINDOW_CMD.SW_RESTORE);
                Windows.Win32.PInvoke.SetForegroundWindow(hwnd);
            }
            return;
        }
        try
        {
            _jaxeWindow = StartJaxeScript(noGui: false);
            WatchJaxeWindowOpening(_jaxeWindow);
            WatchJaxeGame(_jaxeWindow);   // Play in Jaxe's own window counts too
        }
        catch (Exception ex)
        {
            _jaxeNote = $"Could not start Jaxe: {ex.Message}";
            UpdateJaxeState();
        }
    }

    /// <summary>
    /// Runs jaxe.ps1 the way "jaxe Launcher.cmd" does, but with no console window: the .cmd opens a visible
    /// PowerShell console (kept open with -NoExit so a start-up error stays readable) that the script hides only once
    /// it is running, so a black terminal flashed up. Here nothing shows but Jaxe's own window (or the game); an error
    /// before that is read from the script's output and shown in the status line instead.
    /// </summary>
    private Process StartJaxeScript(bool noGui)
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            WorkingDirectory = JaxeRoot, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", JaxeScript })
            start.ArgumentList.Add(arg);
        if (noGui) start.ArgumentList.Add("-NoGui");
        var process = Process.Start(start) ?? throw new InvalidOperationException("powershell.exe did not start.");
        _ = process.StandardOutput.ReadToEndAsync();   // drained, so a full pipe never blocks the script
        var errors = process.StandardError.ReadToEndAsync();
        _ = Task.Run(async () =>
        {
            await process.WaitForExitAsync();
            var text = (await errors).Trim();
            if (process.ExitCode == 0 || text.Length == 0) return;
            var first = text.Split('\n')[0].Trim();
            await Dispatcher.InvokeAsync(() =>
            {
                _jaxeNote = $"Could not start Jaxe: {first}";
                UpdateJaxeState();
            });
        });
        return process;
    }

    private bool _jaxeGameWatching;

    /// <summary>
    /// Play time for Jaxe. Its script starts bin\jaxe.exe and exits without waiting for it, so the game process itself is
    /// watched: counting starts when the game appears and stops when it exits. The watch lasts while
    /// <paramref name="starter"/> runs (Jaxe's window can start the game several times) and 60 s after it.
    /// </summary>
    private async void WatchJaxeGame(Process starter)
    {
        if (_jaxeGameWatching) return;   // one watch at a time: a second would count the same game twice
        _jaxeGameWatching = true;
        try
        {
            while (true)
            {
                var deadline = DateTime.UtcNow.AddSeconds(60);
                Process? game;
                while ((game = FindJaxeGame()) == null)
                {
                    if (!IsRunning(starter) && DateTime.UtcNow > deadline) return;
                    await Task.Delay(2000);
                }
                PlayTimeStart("jaxe", "Jaxe");
                try { await game.WaitForExitAsync(); }
                catch { /* no access to the process: it is polled below */ }
                while (!game.HasExited) await Task.Delay(2000);
                if (PlayTimeStop("jaxe") is { } played)
                {
                    _jaxeNote = played;
                    UpdateJaxeState();
                }
                if (!IsRunning(starter)) return;
            }
        }
        catch { /* the watch only counts play time; Play itself is not affected */ }
        finally { _jaxeGameWatching = false; }

        static bool IsRunning(Process p)
        {
            try { return !p.HasExited; } catch { return false; }
        }
    }

    /// <summary>The running jaxe.exe of this Jaxe folder (another copy of Jaxe elsewhere is not counted).</summary>
    private Process? FindJaxeGame()
    {
        var exe = Path.GetFullPath(Path.Combine(JaxeRoot, "bin", "jaxe.exe"));
        foreach (var p in Process.GetProcessesByName("jaxe"))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return p;
            }
            catch { /* another user's or an elevated process */ }
            p.Dispose();
        }
        return null;
    }

    /// <summary>Jaxe's own window that Jaxe Settings opened, while it is open.</summary>
    private Process? _jaxeWindow;

    /// <summary>
    /// Jaxe's window takes a few seconds to appear (its script builds its own interface every time it starts, the
    /// same with its own shortcut). Until it shows, the status line says so and Jaxe Settings waits, so a second click
    /// does not start a second copy.
    /// </summary>
    private async void WatchJaxeWindowOpening(Process process)
    {
        _jaxeNote = "Opening Jaxe's window...";
        UpdateJaxeState();
        for (var waited = 0; waited < 60_000 && !process.HasExited; waited += 250)
        {
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero) break;
            await Task.Delay(250);
        }
        if (_jaxeNote == "Opening Jaxe's window...") _jaxeNote = null;
        UpdateJaxeState();
    }

    private void JaxeReleases_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(JaxePage) { UseShellExecute = true }); } catch { }
    }
}
