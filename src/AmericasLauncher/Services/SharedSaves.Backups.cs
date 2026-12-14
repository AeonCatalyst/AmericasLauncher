// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using Backup = AmericasLauncher.Services.SaveBackupStore.Entry;

namespace AmericasLauncher.Services;

internal sealed partial class SharedSaves
{
    // Keep this rotation beside the ordinary backups, even when the player moves the live folder.
    internal SaveBackupStore Backups { get; } = new(Path.Combine(Path.GetDirectoryName(root)!, "save-backups", "shared"));

    internal SaveBackupStore.Result BackUp(string snapshot, string source, SaveScanner.SaveSummary summary,
        string hash, bool manual, string note)
    {
        if (Read() is not { Enabled: true, Busy: false } state || !PathsEqual.Equals(source, DataFolder(state)))
            throw new IOException("The shared saves changed. Refresh and try again.");
        return StoreBackup(state, snapshot, summary, hash, manual, note);
    }

    private SaveBackupStore.Result StoreBackup(State state, string snapshot, SaveScanner.SaveSummary summary,
        string hash, bool manual, string note)
    {
        if (!summary.HasSaves) throw new IOException("No readable shared saves were found.");
        FolderTransfer.CheckPath(Backups.Root);
        var slots = AttributeSlots(state, summary.Slots);
        var label = "Shared saves · " + (slots.MaxBy(s => s.Save.SavedAtUtc)!.WrittenBy?.Name ?? "Unknown runner");
        return Backups.Create(snapshot, label, hash, summary, manual, note, DataFolder(state), slots, state.Title);
    }

    // The game lock is held. Always check the bytes, regardless of the automatic backup
    // setting or the last periodic fingerprint. Create verifies both new and reused zips.
    private void EnsureBackup(State state, string note)
    {
        var folder = DataFolder(state);
        FolderTransfer.Measure(folder);
        var hash = SaveScanner.ContentHash(folder);
        var summary = SaveScanner.Scan(folder, identifySlots: true);
        var result = StoreBackup(state, folder, summary, hash, manual: false, note);
        if (result.Entry == null)
            throw new IOException("All shared backup slots are locked. Unlock or delete a shared backup and try again.");
        if (hash != SaveScanner.ContentHash(folder))
            throw new IOException("Shared saves changed during the backup. Close the game and try again.");
    }

    internal static bool CanRestore(State state, Backup entry) =>
        !state.Busy && PathsEqual.Equals(entry.SharedTitle, state.Title) && entry.SharedSlots is { Count: > 0 };

    // Only a confirmed, indexed backup of this title may bypass the normal shared-folder guard.
    // Restore the central directory once. Runner links and private originals never move.
    internal void RestoreBackup(Backup selected, string expectedFolder)
    {
        using var gate = Lock();
        if (Read() is not { Busy: false } state || !PathsEqual.Equals(expectedFolder, DataFolder(state)))
            throw new IOException("The shared save folder changed. Refresh and try again.");
        var folder = DataFolder(state);
        foreach (var runner in state.Runners)
        {
            CheckOriginal(runner);
            if (!SaveJunction.PointsTo(runner.Folder, Folder))
                throw new IOException("The shared link changed. Check " + runner.Folder);
        }
        FolderTransfer.CheckPath(Backups.Root);
        var entry = Backups.List().SingleOrDefault(e => e.File == selected.File
            && e.Hash == selected.Hash && e.CreatedUtc == selected.CreatedUtc);
        if (entry == null || !CanRestore(state, entry))
            throw new IOException("Choose a shared backup for this game from the current history.");
        var archive = Backups.PathOf(entry);
        FolderTransfer.CheckPath(archive);
        // Extract first. The recovery backup may rotate this very archive out of history.
        VerifiedZip.WithSaves(archive, folder, ready =>
        {
            var slots = SaveScanner.ReadSlots(ready);
            if (SaveScanner.ContentHash(ready) != entry.Hash ||
                !slots.Select(s => s.Identity).Order().SequenceEqual(entry.SharedSlots!.Select(s => s.Save.Identity).Order()))
                throw new InvalidDataException("The shared backup does not match its record.");
            var origins = entry.SharedSlots!.Where(s => s.WrittenBy != null)
                .ToDictionary(s => s.Save.Identity, s => s.WrittenBy!);
            EnsureBackup(state, "Before restoring shared saves");
            var suffix = ".previous-" + Guid.NewGuid().ToString("N");
            FolderSwap.Replace(ready, folder, suffix, keepAside: true);
            try { Write(Index, state with { Origins = origins }); }
            catch
            {
                Directory.Move(folder, ready);
                Directory.Move(folder + suffix, folder);
                throw;
            }
            try { RunnerService.DeleteDirectorySafe(folder + suffix); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* The old copy stays. */ }
        });
    }
}
