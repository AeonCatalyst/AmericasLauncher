using System;
using System.IO;

namespace AmericasLauncher.Services;

/// <summary>Moves the contents of the old Vodka folder (%LOCALAPPDATA%\larp) into the new one (%LOCALAPPDATA%\vodka).</summary>
public static class VodkaFolderMigration
{
    /// <summary>
    /// Moves every entry of <paramref name="from"/> into <paramref name="to"/>. An entry that already exists in the target
    /// is left where it is. The old folder is removed when it ends up empty. Returns how many entries were moved.
    /// </summary>
    public static int MoveAll(string from, string to, Action<string> log, IReadOnlyCollection<string>? onlyNames = null)
    {
        if (!Directory.Exists(from)) return 0;
        Directory.CreateDirectory(to);
        var moved = 0;
        foreach (var entry in Directory.GetFileSystemEntries(from))
        {
            var name = Path.GetFileName(entry);
            if (onlyNames != null && !onlyNames.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(to, name);
            if (File.Exists(target) || Directory.Exists(target))
            {
                log($"Left {entry} in place: {target} already exists.");
                continue;
            }
            try
            {
                if (Directory.Exists(entry)) Directory.Move(entry, target);
                else File.Move(entry, target);
                moved++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log($"Could not move {entry}: {ex.Message}");
            }
        }
        try
        {
            if (Directory.GetFileSystemEntries(from).Length == 0) Directory.Delete(from);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log($"Could not remove the empty folder {from}: {ex.Message}");
        }
        return moved;
    }
}
