// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Services;

var root = Directory.CreateTempSubdirectory("AmericasLauncher-runner-list-");
try
{
    var path = Path.Combine(root.FullName, "runners.json");
    var darner = ConfigService.ParseRunners("""[{"id":"nvidia","name":"My Darner"}]""")?.Single();
    if (darner is not { Id: "darner", Name: "My Darner", IsPageRunner: true })
        throw new Exception("The old Darner profile lost its identity or edits.");
    var optionsPath = Path.Combine(root.FullName, "launch-options.json");
    File.WriteAllText(optionsPath, """{"runners":{"nvidia":{"extraArgs":"--test"}}}""");
    if (LaunchOptionsStore.Load(optionsPath).Get("darner")?.ExtraArgs != "--test")
        throw new Exception("Legacy Darner launch options were lost.");

    const string bundled = """[{"id":"custom2","exe":"victory.exe"}]""";
    const string edited = """[{"id":"custom2","exe":"larp.exe","launchArgs":"--personal"},{"id":"extra"}]""";
    const string next = """[{"id":"custom2","exe":"next.exe"}]""";
    File.WriteAllText(path + ".bak", "older backup");
    File.WriteAllText(path, edited);
    foreach (var marker in new[] { null, bundled, "broken" })
    {
        if (marker != null) File.WriteAllText(path + ".shipped", marker);
        var list = ConfigService.LoadRunnerList(path, bundled);
        if (list.Count != 2 || list[0].Exe != "larp.exe" || list[0].LaunchArgs != "--personal"
            || list[1].Id != "extra" || File.ReadAllText(path) != edited || File.ReadAllText(path + ".shipped") != bundled)
            throw new Exception("First startup or a damaged marker lost custom runner settings.");
    }

    using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        if (ConfigService.LoadRunnerList(path, bundled).Single().Exe != "victory.exe")
            throw new Exception("Cannot start while the list is locked.");
    if (File.ReadAllText(path) != edited || ConfigService.LoadRunnerList(path, "[]").Count != 2)
        throw new Exception("An unreadable list or bad resource lost custom runner settings.");

    if (ConfigService.LoadRunnerList(path, next).Single().Exe != "next.exe"
        || !Directory.GetFiles(root.FullName, "*.bak").Any(file => File.ReadAllText(file) == edited))
        throw new Exception("An actual list update must keep a copy of the edited list.");
    foreach (var invalid in new[] { "{}", "[]", "[null]", """[{"id":"x"},{"id":"X"}]""" })
    {
        File.WriteAllText(path, invalid);
        if (ConfigService.LoadRunnerList(path, next).Single().Exe != "next.exe"
            || File.ReadAllText(path) != next || File.ReadAllText(path + ".bak") != "older backup")
            throw new Exception("Repair failed or replaced a previous backup.");
    }
    Console.WriteLine("Runner list startup, marker, backup and repair checks passed.");
}
finally { root.Delete(recursive: true); }
