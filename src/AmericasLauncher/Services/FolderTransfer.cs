// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

/// <summary>Move only into an unused location. Only a private staging folder can be removed recursively.</summary>
internal static class FolderTransfer
{
    internal sealed class LeftoverException(string message) : IOException(message);

    private sealed record Entry(string RelativePath, bool Directory, long Length, DateTime Modified);

    private static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Directory.GetParent(Path.TrimEndingDirectorySeparator(path)) == null)
            throw new IOException("Choose a folder below the drive root.");
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (dir.LinkTarget != null || (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0))
                throw new IOException("Cannot move a linked folder: " + dir.FullName);
    }

    private static IEnumerable<Entry> ReadTree(string source)
    {
        CheckPath(source);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(source));
        while (pending.TryPop(out var dir))
        {
            foreach (var item in dir.EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Cannot move a linked file or folder: " + item.FullName);
                if (item is DirectoryInfo child) pending.Push(child);
                yield return new Entry(Path.GetRelativePath(source, item.FullName), item is DirectoryInfo,
                    item is FileInfo file ? file.Length : 0, item.LastWriteTimeUtc);
            }
        }
    }

    internal static long Measure(string source) => ReadTree(source).Sum(entry => entry.Length);

    private static void CheckTarget(string source, string target, bool allowEmpty)
    {
        CheckPath(source);
        CheckPath(target);
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException("The original folder is missing: " + source);
        var from = Path.GetFullPath(source).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var to = Path.GetFullPath(target).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        if (to.StartsWith(from, StringComparison.OrdinalIgnoreCase) || from.StartsWith(to, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a folder outside the current folder.");
        if (File.Exists(target) || (Directory.Exists(target) && (!allowEmpty || Directory.EnumerateFileSystemEntries(target).Any())))
            throw new IOException("The destination is already in use: " + target);
    }

    internal static void Move(string source, string target, IProgress<(long Done, long Total)> progress, long total,
        bool allowEmpty = false)
    {
        CheckTarget(source, target, allowEmpty);
        if (!string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase))
        {
            CopyThenRemove(source, target, progress, total, allowEmpty);
            return;
        }
        // A same-volume rename that fails (locked file, concurrent writer, etc.) is not a request to merge.
        if (allowEmpty && Directory.Exists(target)) Directory.Delete(target);
        Directory.Move(source, target);
        progress.Report((total, total));
    }

    internal static void CopyThenRemove(string source, string target, IProgress<(long Done, long Total)> progress, long total,
        bool allowEmpty = false)
    {
        CheckTarget(source, target, allowEmpty);
        var snapshot = ReadTree(source).OrderBy(entry => entry.RelativePath, StringComparer.Ordinal).ToArray();
        var staging = Path.TrimEndingDirectorySeparator(target) + "." + Guid.NewGuid().ToString("N") + ".partial";
        Directory.CreateDirectory(staging);
        try
        {
            var buffer = new byte[1024 * 1024];
            long done = 0;
            foreach (var item in snapshot)
            {
                var path = Path.Combine(staging, item.RelativePath);
                if (item.Directory)
                {
                    Directory.CreateDirectory(path);
                    continue;
                }
                using var input = File.OpenRead(Path.Combine(source, item.RelativePath));
                using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        output.Write(buffer, 0, read);
                        done += read;
                        progress.Report((done, total));
                    }
                    if (output.Length != item.Length) throw new IOException("File size changed during the move: " + item.RelativePath);
                }
                File.SetLastWriteTimeUtc(path, item.Modified);
            }

            if (!snapshot.SequenceEqual(ReadTree(source).OrderBy(item => item.RelativePath, StringComparer.Ordinal)))
                throw new IOException("The source folder changed while copying. No files were moved.");
            CheckTarget(source, target, allowEmpty);
            if (allowEmpty && Directory.Exists(target)) Directory.Delete(target);
            Directory.Move(staging, target);
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            throw;
        }

        // Leave any late arrivals alone. After publication, a cleanup failure must keep
        // the complete destination active and tell the player where the old copy remains.
        try
        {
            foreach (var item in snapshot.Reverse())
            {
                var path = Path.Combine(source, item.RelativePath);
                CheckPath(Path.GetDirectoryName(path)!);
                if (item.Directory) Directory.Delete(path);
                else
                {
                    var file = new FileInfo(path);
                    if (file.LinkTarget != null || file.Length != item.Length || file.LastWriteTimeUtc != item.Modified)
                        throw new IOException("File changed: " + path);
                    File.Delete(path);
                }
            }
            Directory.Delete(source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new LeftoverException("The complete copy is at " + target + ". Some original files remain at " + source + ". " + ex.Message);
        }
    }
}
