// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// Auto Mod Installer (Mods page): Kerosene (ACDevkit/Kerosene). Install asks which runner it is for, downloads the
/// release zip that runner needs (VIctory/darner, or larp), checks it against the release's SHA-256 list, and runs its
/// install.bat for that folder with /y /nopause in a console window. Update runs the release's update.bat, which updates
/// every copy the installer recorded. Kerosene's installer has no uninstall, so there is no Delete here.
/// </summary>
public partial class MainWindow
{
    private bool _keroseneBusy;

    /// <summary>
    /// A runner Kerosene can be installed into. Folder is the folder the installer is given (for larp: the folder that
    /// holds bin, for MiniXS: the mods come from %LOCALAPPDATA%\larp, so the installer is given "minixs").
    /// </summary>
    private sealed record KeroseneTarget(string Name, Func<string?> Folder, string Exe, KeroseneService.Kind Kind, bool ByName);

    private List<KeroseneTarget> KeroseneTargets() =>
    [
        new("Vodka", () => { var p = RuntimeVodkaProfile(); return p == null ? null : VodkaOutputDir(p); }, "vodka.exe", KeroseneService.Kind.Larp, false),
        new("Larpcity (Community)", () => CnfCommunityFolder is { Length: > 0 } f ? f : null, Path.Combine("bin", "larp.exe"), KeroseneService.Kind.Larp, false),
        new("Larp-AMD", () => CnfAmdFolder is { Length: > 0 } f ? f : null, Path.Combine("bin", "larp.exe"), KeroseneService.Kind.Larp, false),
        new("Original CNF", () => CnfOriginalFolder is { Length: > 0 } f ? f : null, Path.Combine("bin", "larp.exe"), KeroseneService.Kind.Larp, false),
        new("Gimzzy", () => CnfGimzzyFolder is { Length: > 0 } f ? f : null, Path.Combine("bin", "larp.exe"), KeroseneService.Kind.Larp, false),
        new("MiniXS", () => MiniXsService.Dir, "MiniXS.exe", KeroseneService.Kind.Larp, true),
        new("Darner", () => _config.NvidiaFolder, "darner.exe", KeroseneService.Kind.Victory, false),
        new("ReVIctory", () => _config.ReVIctoryFolder, "victory.exe", KeroseneService.Kind.Victory, false),
    ];

    /// <summary>Asks which runner to install Kerosene for. Null when cancelled or when no runner has its game exe.</summary>
    private (KeroseneTarget Target, string Folder)? KeroseneAskTarget()
    {
        var rows = new List<(KeroseneTarget T, string F)>();
        foreach (var t in KeroseneTargets())
        {
            var f = t.Folder();
            if (string.IsNullOrWhiteSpace(f) || !File.Exists(Path.Combine(f, t.Exe))) continue;
            rows.Add((t, f));
        }
        if (rows.Count == 0)
        {
            LocBox.Show("No runner with its game exe was found. Set the runner's folder first (Folders page).",
                "Install Kerosene", MessageBoxButton.OK, MessageBoxImage.Information);
            return null;
        }

        var radios = rows.Select((row, i) => new RadioButton
        {
            Content = $"{row.T.Name}   ({row.F})",
            GroupName = "KeroseneRunner",
            IsChecked = i == 0,
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 13,
            Foreground = ThemeBrushes.Get("Text.Primary")
        }).ToList();
        var ok = new Button { Content = "Install", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(18, 8, 18, 8), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        var win = NewDialog("Install Kerosene", 640, 180 + rows.Count * 40);
        (KeroseneTarget, string)? chosen = null;
        ok.Click += (_, _) =>
        {
            var idx = radios.FindIndex(r => r.IsChecked == true);
            if (idx >= 0) chosen = rows[idx];
            win.Close();
        };
        var body = new List<UIElement> { Txt("Which runner is Kerosene for?", 14, "Text.Heading") };
        body.AddRange(radios);
        win.Content = DialogLayout(body, ok, cancel);
        win.ShowDialog();
        return chosen;
    }

    /// <summary>
    /// Runs a cmd file of the release in its own console window (visible, so its prompts can be answered). The
    /// console's output goes to a transcript, which the log window follows and closes when the console closes.
    /// </summary>
    private void KeroseneRun(string folder, string script, string[] scriptArgs, string title, string status)
    {
        Directory.CreateDirectory(MenyooService.LogDir);
        var log = Path.Combine(MenyooService.LogDir, $"kerosene-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        var argText = string.Join(" ", scriptArgs.Select(MenyooQuote));
        var command = $"Start-Transcript -Path {MenyooQuote(log)} -Force | Out-Null; " +
                      $"& {MenyooQuote(Path.Combine(folder, script))} {argText}; Stop-Transcript | Out-Null";
        var psi = new ProcessStartInfo("powershell.exe") { UseShellExecute = true, WorkingDirectory = folder };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(command);

        _keroseneBusy = true;
        KeroseneStatusText.Text = status;
        RefreshKerosenePanel();
        Log($"[Kerosene] {title} (log: {log})");
        Process proc;
        try { proc = Process.Start(psi)!; }
        catch (Exception ex)
        {
            KeroseneFinished(null);
            LocBox.Show("Could not start the Kerosene script: " + ex.Message, "Kerosene", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        ShowKeroseneLog(proc, log, title);
    }

    private void ShowKeroseneLog(Process proc, string logPath, string title)
    {
        var box = new TextBox
        {
            IsReadOnly = true,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Foreground = ThemeBrushes.Get("Text.Body")
        };
        var win = NewDialog("Kerosene log", 840, 480);
        win.Content = new Border { Padding = new Thickness(16), Child = box };

        string header = $"Americas Launcher: {title}\r\n\r\n";
        void Refresh()
        {
            try
            {
                using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                var text = header + sr.ReadToEnd();
                if (box.Text != text) { box.Text = text; box.ScrollToEnd(); }
            }
            catch (IOException) { box.Text = header; }   // the transcript is created a moment after the console starts
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            Refresh();
            if (!proc.HasExited) return;
            timer.Stop();
            Refresh();
            box.AppendText($"\r\n[Launcher] The Kerosene window was closed (exit code {SafeKeroseneExitCode(proc)}).\r\n");
            box.ScrollToEnd();
            KeroseneFinished(proc);
            win.Close();
        };
        win.Closed += (_, _) => timer.Stop();
        Refresh();
        timer.Start();
        win.Show();
    }

    private static string SafeKeroseneExitCode(Process p)
    {
        try { return p.ExitCode.ToString(); } catch (InvalidOperationException) { return "unknown"; }
    }

    private void KeroseneFinished(Process? proc)
    {
        _keroseneBusy = false;
        KeroseneStatusText.Text = proc == null ? "Could not start the Kerosene script." : "Finished.";
        RefreshKerosenePanel();
    }

    private void RefreshKerosenePanel()
    {
        if (KeroseneInstallButton == null) return;
        var entries = KeroseneService.InstalledEntries();
        KeroseneInstallButton.IsEnabled = !_keroseneBusy;
        KeroseneUpdateButton.IsEnabled = !_keroseneBusy && entries.Count > 0;
        KeroseneRunnersText.Text = entries.Count == 0
            ? "Not installed for any runner."
            : $"Installed in {entries.Count} place(s) (listed in %LOCALAPPDATA%\\Kerosene\\installs.txt).";
        if (_keroseneBusy) KeroseneStatusText.Text = "Working...";
    }

    private async void KeroseneInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_keroseneBusy) return;
        var pick = KeroseneAskTarget();
        if (pick == null) return;
        var (target, folder) = pick.Value;

        _keroseneBusy = true;
        KeroseneStatusText.Text = "Downloading the newest Kerosene...";
        RefreshKerosenePanel();
        string dir;
        KeroseneService.Release release;
        try
        {
            release = await KeroseneService.FetchLatestAsync();
            dir = await KeroseneService.PrepareAsync(release, target.Kind);
        }
        catch (Exception ex)
        {
            KeroseneFinished(null);
            LocBox.Show("Could not download Kerosene: " + ex.Message, "Kerosene", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        _keroseneBusy = false;   // KeroseneRun sets it again while the console runs
        var arg = target.ByName ? "minixs" : folder;
        KeroseneRun(dir, "install.bat", new[] { arg, "/y", "/nopause" },
            $"Install Kerosene {release.Tag} for {target.Name} ({folder})", "Running the Kerosene installer...");
    }

    private async void KeroseneUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_keroseneBusy) return;
        _keroseneBusy = true;
        KeroseneStatusText.Text = "Downloading the newest Kerosene...";
        RefreshKerosenePanel();
        string dir;
        KeroseneService.Release release;
        try
        {
            release = await KeroseneService.FetchLatestAsync();
            dir = await KeroseneService.PrepareAsync(release, KeroseneService.Kind.Larp);
        }
        catch (Exception ex)
        {
            KeroseneFinished(null);
            LocBox.Show("Could not download Kerosene: " + ex.Message, "Kerosene", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        _keroseneBusy = false;
        KeroseneRun(dir, "update.bat", new[] { "/y", "/nopause" },
            $"Update Kerosene to {release.Tag}", "Running the Kerosene updater...");
    }

    private void KeroseneLink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
        e.Handled = true;
    }
}
