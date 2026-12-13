// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

internal static class GamePaths
{
    internal const string ChooseGameExe = "In Settings, select the game's .exe file inside the Game Folder.";

    internal static bool GameExeExists(string? exe) =>
        !string.IsNullOrWhiteSpace(exe) && Path.IsPathFullyQualified(exe)
        && Path.GetExtension(exe).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe);

    // Compare complete path segments. A sibling such as "Game backup" is not inside "Game".
    internal static bool InsideGameFolder(string folder, string exe)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder)) return false;
        var relative = Path.GetRelativePath(folder, exe);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    internal static string? Problem(string folder, string exe)
    {
        if (string.IsNullOrWhiteSpace(folder) && string.IsNullOrWhiteSpace(exe))
            return "Game Folder and Game Exe are not selected. Please select them in Settings.";
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            return "In Settings, select the folder containing your game files.";
        return GameExeExists(exe) && InsideGameFolder(folder, exe) ? null : ChooseGameExe;
    }
}
