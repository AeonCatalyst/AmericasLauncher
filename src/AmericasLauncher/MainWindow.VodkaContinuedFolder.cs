// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>Manage > Move Runner folder for Vodka Continued and Larp More Better: the build, data, cache, mods and runtime files move together.</summary>
public partial class MainWindow
{
    private void MoveVodkaContinuedFolder()
    {
        if (!CanChangeVodkaFolder() || _launchCts != null) return;
        MoveOwnRunnerFolder("Vodka Continued", "vodka-continued", RunnerService.VodkaContinuedRoot, UseVodkaContinuedFolder);
    }

    private void MoveLmbFolder()
    {
        if (!CanChangeVodkaFolder() || _launchCts != null || _lmbPanel?.IsBusy == true) return;
        MoveOwnRunnerFolder(BuiltInRunners.Lmb.Title, "larp-more-better", LmbService.Root, UseLmbFolder);
    }

    /// <summary>Moves a runner's whole folder into a new location, then lets <paramref name="use"/> point the launcher at it.</summary>
    private async void MoveOwnRunnerFolder(string title, string leaf, string source, Action<string, string> use)
    {
        if (!Directory.Exists(source))
        {
            LocBox.Show(title + " is not installed in " + source + ".", title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var picked = PickFolder("Choose the new location for the " + title + " folder", Path.GetDirectoryName(source) ?? source);
        if (picked == null || !CanChangeVodkaFolder()) return;
        picked = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picked));
        // The runner always gets a folder of its own: uninstalling deletes it, so it must not hold other files.
        var target = Path.GetFileName(picked).Equals(leaf, StringComparison.OrdinalIgnoreCase)
            ? picked : Path.Combine(picked, leaf);
        if (target.Equals(source, StringComparison.OrdinalIgnoreCase)) return;

        var (win, progress) = CreateMoveProgressDialog("Move " + title + " folder", "Moving " + title + ": {0}% ({1} of {2})");
        _vodkaMoving = true;
        var finished = false;
        win.Closing += (_, e) => { if (!finished) e.Cancel = true; };
        string? leftover = null;
        async Task MoveAsync()
        {
            await Task.Yield();
            try
            {
                await Task.Run(() => FolderTransfer.Move(source, target, progress, FolderTransfer.Measure(source), allowEmpty: true));
            }
            catch (FolderTransfer.LeftoverException ex) { leftover = ex.Message; }   // the new folder is complete
            finally
            {
                finished = true;
                win.Close();
            }
        }

        try
        {
            using var lease = _sharedSaves.BeginPrivateMutation();
            var work = MoveAsync();
            win.ShowDialog();
            await work;
            use(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or AggregateException)
        {
            LocBox.Show("Could not move the " + title + " folder: " + ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        finally
        {
            _vodkaMoving = false;
            RefreshVodkaFolders();
        }

        LocBox.Show("The " + title + " folder was moved to: " + target + (leftover == null ? "" : "\n\n" + leftover),
            title, MessageBoxButton.OK, leftover == null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    // The data, cache and mods variables follow the folder by themselves. Paths the player typed are rewritten.
    private void UseVodkaContinuedFolder(string source, string target)
    {
        var standard = target.Equals(RunnerService.DefaultVodkaContinuedRoot, StringComparison.OrdinalIgnoreCase);
        _config.VodkaContinuedDir = RunnerService.VodkaContinuedDir = standard ? "" : target;
        RelocateLaunchOptions(RunnerIds.VodkaContinued, source, target, @"%LOCALAPPDATA%\vodka-continued");
        _configService.SaveOrThrow(_config);
    }

    private void UseLmbFolder(string source, string target)
    {
        var standard = target.Equals(LmbService.DefaultRoot, StringComparison.OrdinalIgnoreCase);
        _config.LmbDir = LmbService.MovedDir = standard ? "" : target;
        RelocateLaunchOptions(RunnerIds.Lmb, source, target, @"%LOCALAPPDATA%\larp-more-better");
        // LMB's own settings file can name folders too, with either slash or a doubled backslash.
        var toml = Path.Combine(target, "lmb.toml");
        if (File.Exists(toml))
        {
            var text = File.ReadAllText(toml);
            var moved = FolderRelocation.RewriteAll(text, source, target);
            if (moved != text) File.WriteAllText(toml, moved);
        }
        _configService.SaveOrThrow(_config);
        _lmbPanel?.Refresh();
    }

    private void RelocateLaunchOptions(string runnerId, string source, string target, string? variableForm)
    {
        if (_launchStore.Get(runnerId) is not { } options) return;
        string Moved(string value)
        {
            value = FolderRelocation.RewriteAll(value, source, target);
            return variableForm == null ? value : FolderRelocation.Rewrite(value, variableForm, target);
        }
        _launchStore.Set(runnerId, new RunnerLaunchOptions
        {
            Env = options.Env.ToDictionary(pair => pair.Key, pair => Moved(pair.Value), StringComparer.OrdinalIgnoreCase),
            ExtraArgs = Moved(options.ExtraArgs)
        });
        if (_launchStore.Save() is { } problem) _runnerLogs.Get(runnerId).Write("[!!] " + problem);
        LoadLaunchOptionsEditor();
    }
}
