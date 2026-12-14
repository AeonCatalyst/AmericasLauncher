// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

internal sealed partial class SharedSaves
{
    internal sealed record Relocation(string To, string Hash);
    private const string CustomName = "AmericasLauncher Shared Saves";
    private string Parked => Folder + ".moving";

    internal string Destination(string? parent)
    {
        if (parent == null) return Folder;
        if (!Path.IsPathFullyQualified(parent) || parent.StartsWith(@"\\", StringComparison.Ordinal)
            || !Directory.Exists(parent) || new DriveInfo(parent).DriveType == DriveType.Network)
            throw new IOException("Choose an existing local folder for shared saves.");
        return Path.Combine(Path.GetFullPath(parent), CustomName);
    }

    private void CheckCustom(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal)
            || !PathsEqual.Equals(Path.GetFullPath(path), path) || !PathsEqual.Equals(Path.GetFileName(path), CustomName)
            || Overlap(path, root) || Overlap(path, Path.GetDirectoryName(Backups.Root)!))
            throw new IOException("Choose a separate local folder outside the shared saves record and backups.");
        FolderTransfer.CheckPath(path);
    }

    private void ValidateLocation(State state)
    {
        if (state.Location != null) CheckCustom(state.Location);
        if (state.Moving is { } move)
        {
            if (!PathsEqual.Equals(move.To, Folder)) CheckCustom(move.To);
            return; // The launcher link may not be in place yet.
        }
        if (state.Location == null) FolderTransfer.CheckPath(Folder);
        else if (!SaveJunction.PointsTo(Folder, state.Location))
            throw new IOException("The shared saves link changed. Check " + Folder);
    }

    internal void Move(string expectedFolder, string? parent, List<Runner> available)
    {
        using var gate = Lock();
        if (Read() is not { Switching: false } state)
            throw new IOException("Finish setting up or turning off shared saves before moving them.");
        if (state.Moving != null || state.Restoring != null)
        {
            FinishPendingChange(state);
            return;
        }
        var source = DataFolder(state);
        if (!PathsEqual.Equals(expectedFolder, source))
            throw new IOException("The shared save folder changed. Refresh and try again.");
        var target = Destination(parent);
        if (PathsEqual.Equals(source, target)) return;
        if (parent != null)
        {
            CheckCustom(target);
            if (Overlap(source, target) || Path.Exists(target) || new DirectoryInfo(target).LinkTarget != null)
                throw new IOException("Choose a different folder. The destination is already in use: " + target);
            if (available.Concat(state.Runners).Concat(state.Previous ?? [])
                .Any(r => Overlap(target, r.Folder) || Overlap(target, r.Original)))
                throw new IOException("Choose a location outside the runner's own saves.");
        }
        foreach (var runner in state.Runners)
        {
            CheckOriginal(runner);
            if (!SaveJunction.PointsTo(runner.Folder, Folder))
                throw new IOException("The shared link changed. Check " + runner.Folder);
        }
        if (Path.Exists(Parked) || new DirectoryInfo(Parked).LinkTarget != null)
            throw new IOException("Check the previous shared save move at " + Parked);
        var total = FolderTransfer.Measure(source);
        var hash = SaveScanner.ContentHash(source);
        var pending = state with { Moving = new(target, hash) };
        Write(Index, pending);
        try
        {
            // All runners keep their original junctions. Set aside just our central directory
            // (or its link), then rename locally or copy and verify before removing the source.
            Directory.Move(Folder, Parked);
            FolderTransfer.Move(state.Location ?? Parked, target, new Progress<(long, long)>(), total,
                verifyCopy: copy =>
                {
                    if (SaveScanner.ContentHash(copy) != hash || SaveScanner.ContentHash(state.Location ?? Parked) != hash)
                        throw new IOException("Shared saves changed while copying. No files were moved.");
                });
        }
        catch (FolderTransfer.LeftoverException)
        {
            FinishMove(pending);
            throw;
        }
        catch
        {
            // A new, unrelated folder at the requested destination must not be adopted.
            if (Directory.Exists(Parked) && !Path.Exists(Folder)) Directory.Move(Parked, Folder);
            ValidateLocation(state);
            Write(Index, state);
            throw;
        }
        FinishMove(pending);
    }

    // Called under the game lock, including after a restart. A complete destination wins.
    // Otherwise put back the old directory or link. Never remove a real folder on recovery.
    private State? FinishMove(State? state)
    {
        if (state?.Moving is not { } move) return state;
        if (Directory.Exists(move.To) && new DirectoryInfo(move.To).LinkTarget == null)
        {
            FolderTransfer.Measure(move.To);
            if (SaveScanner.ContentHash(move.To) != move.Hash)
                throw new IOException("Could not verify the moved saves. Check " + move.To);
            var location = PathsEqual.Equals(move.To, Folder) ? null : move.To;
            if (location != null && !SaveJunction.PointsTo(Folder, location))
            {
                var link = Folder + "." + Guid.NewGuid().ToString("N");
                try
                {
                    SaveJunction.Create(link, location);
                    if (!SaveJunction.PointsTo(link, location)) throw new IOException("Could not verify the shared saves link.");
                    Directory.Move(link, Folder);
                }
                finally { if (Directory.Exists(link)) Directory.Delete(link); }
            }
            if (state.Location != null && SaveJunction.PointsTo(Parked, state.Location)) Directory.Delete(Parked);
            state = state with { Location = location };
        }
        else
        {
            // If a drive disconnected after publication, the source may already have
            // been partially retired. Never reconnect a partial tree as the live save.
            var original = state.Location ?? (Directory.Exists(Parked) ? Parked : Folder);
            FolderTransfer.Measure(original);
            if (SaveScanner.ContentHash(original) != move.Hash)
                throw new IOException("Reconnect the drive containing " + move.To + " and retry the move.");
            if (Directory.Exists(Parked) && (state.Location == null || SaveJunction.PointsTo(Parked, state.Location)))
                Directory.Move(Parked, Folder);
        }
        state = state with { Moving = null };
        ValidateLocation(state);
        Write(Index, state);
        return state;
    }
}
