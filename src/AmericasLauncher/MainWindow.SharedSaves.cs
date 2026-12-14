// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private static readonly SharedSaves _sharedSaves = new(Path.Combine(Paths.Root, "shared-saves"));
    private readonly Dictionary<string, IDisposable> _sharedGames = new(StringComparer.OrdinalIgnoreCase);
    private bool _switchingSaves;

    // UI entry points. Return the full selection, including the path shown to the player, so a
    // configuration change or another title becoming newer cannot silently redirect the operation.
    private List<SharedSaves.Runner> SaveRunners()
    {
        var runners = RunnerSaveSources().Where(s => s.Saves != null)
            .Select(s => new SharedSaves.Runner(s.RunnerId!, s.Label, s.Saves!)).ToList();
        if (FindSavesFolderIn(Path.Combine(MiniXsService.Dir, "data")) is { } saves)
            runners.Add(new("minixs", "MiniXS", saves));
        return runners.DistinctBy(r => r.Folder, StringComparer.OrdinalIgnoreCase).ToList();
    }

    internal Task<SharedSaves.Status> GetSharedSavesAsync()
    {
        Dispatcher.VerifyAccess();
        var runners = SaveRunners();
        return Task.Run(() => _sharedSaves.Describe(runners));
    }

    internal Task SetSharedSavesEnabledAsync(bool enabled, IEnumerable<SharedSaves.Runner>? runners = null,
        SharedSaves.Runner? startFrom = null)
    {
        Dispatcher.VerifyAccess();
        var selected = runners?.ToList() ?? (enabled ? _sharedSaves.Read()?.Previous : null) ?? [];
        if (enabled && selected.Except(SaveRunners()).Any())
            throw new InvalidOperationException("A runner's saves folder changed. Refresh and choose the runners again.");
        return ChangeSharedSavesAsync(() =>
        {
            if (enabled) _sharedSaves.Enable(selected, startFrom);
            else _sharedSaves.Disable();
        });
    }

    internal async Task<bool> RestoreSharedSavesAsync(SaveBackupStore.Entry backup, string folder)
    {
        Dispatcher.VerifyAccess();
        var message = "Restore the shared backup from " + backup.CreatedUtc.ToLocalTime().ToString("g") + "?\n\n"
            + "This replaces shared progress for every participating runner. The launcher will verify a backup of the current shared saves first. "
            + "Each runner's private saves stay unchanged.\n\n" + folder;
        if (LocBox.Show(message, "Restore", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return false;
        await ChangeSharedSavesAsync(() => _sharedSaves.RestoreBackup(backup, folder));
        return true;
    }

    private async Task ChangeSharedSavesAsync(Action change)
    {
        Dispatcher.VerifyAccess();
        if (SaveRestoreBlockedByGameOrBusy() || !_saveBackupGate.Wait(0))
            throw new InvalidOperationException("Close the game and wait for save or folder operations to finish first.");

        _switchingSaves = _saveBackupBusy = true;
        try
        {
            await Task.Run(change);
        }
        finally
        {
            _saveBackupSeen.Clear();
            _switchingSaves = _saveBackupBusy = false;
            _saveBackupGate.Release();
        }
    }

    // Sandbar and Bogdy use one VIctory data directory, but each play session has its own name.
    private bool BeginSharedPlay(string key, string name)
    {
        try
        {
            if (_switchingSaves) throw new IOException("Wait for the shared saves switch to finish.");
            var id = key is "sandbar" or "victory-bogdy" ? "victory" : key;
            var session = _sharedSaves.BeginPlay(id, name, () => SaveRunners().FirstOrDefault(r => r.Id == id)?.Folder, key);
            if (session != null && !_sharedGames.TryAdd(key, session))
            {
                session.Dispose();
                throw new IOException("A game is already running with this runner.");
            }
            return true;
        }
        catch (Exception ex)
        {
            var message = "Could not start with shared saves. " + ex.Message;
            if (key == "nvidia") NvidiaLog(message);
            else if (key.StartsWith("cnf:", StringComparison.Ordinal)) CnfLog(message);
            else if (key == "revictory")
            {
                _reviNote = message;
                ReVIctoryLog(message);
                UpdateReVIctoryState();
            }
            else Log(message);
            return false;
        }
    }

    private void EndSharedPlay(string key)
    {
        if (!_sharedGames.Remove(key, out var session)) return;
        try { session.Dispose(); }
        catch (Exception ex) { Log("Could not record the shared save's runner. " + ex.Message); }
        // A slot can change without changing the folder's aggregate size or newest timestamp.
        _saveBackupSeen.TryRemove(_sharedSaves.Folder, out _);
    }
}
