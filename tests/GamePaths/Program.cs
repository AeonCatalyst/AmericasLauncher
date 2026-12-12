// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Services;

var root = Directory.CreateTempSubdirectory("launcher-paths-");
try
{
    var folder = root.CreateSubdirectory("João 游戏").FullName;
    var sub = Directory.CreateDirectory(Path.Combine(folder, "Bin")).FullName;
    var other = root.CreateSubdirectory("João 游戏 backup").FullName;
    var exe = Path.Combine(folder, "game.exe");
    var child = Path.Combine(sub, "game.EXE");
    var sibling = Path.Combine(other, "game.exe");
    var wrong = Path.Combine(folder, "game.txt");
    foreach (var file in new[] { exe, child, sibling, wrong }) File.WriteAllText(file, "inert");

    void Check(string dir, string file, bool valid)
    {
        var result = GamePaths.Problem(dir, file);
        if ((result == null) != valid) throw new Exception($"Unexpected result for {dir} and {file}: {result}");
    }

    Check(folder, exe, true);
    Check(folder, child, true);
    Check(folder + Path.DirectorySeparatorChar, child, true);
    Check(folder, Path.Combine(sub, "..", "game.exe"), true);
    Check("", "", false);
    Check(folder, "", false);
    Check("", exe, false);
    Check(folder, wrong, false);
    Check(folder, "game.exe", false);
    Check(folder, "bad\0.exe", false);
    Check(folder, sibling, false);
    Check(folder, Path.Combine(folder, "..", Path.GetFileName(other), "game.exe"), false);
    Check(folder, exe + ".exe", false);
    Check(folder + " missing", exe, false);
    if (OperatingSystem.IsWindows()) Check(folder.ToUpperInvariant() + "/", child, true);
    Console.WriteLine("Game path checks passed.");
}
finally
{
    root.Delete(recursive: true);
}
