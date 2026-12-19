// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Services;

var root = Path.Combine(Path.GetTempPath(), "AmericasLauncher-ConfigSave-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

try
{
    var configPath = Path.Combine(root, "config.json");
    var backupPath = configPath + ".bak";

    // 1. Fresh write creates config.json without a backup, and a second write populates config.json.bak.
    ConfigService.WriteAtomically(configPath, backupPath, """{"v":1}""");
    Assert(File.ReadAllText(configPath) == """{"v":1}""", "first write");
    Assert(!File.Exists(backupPath), "no backup on first write");

    ConfigService.WriteAtomically(configPath, backupPath, """{"v":2}""");
    Assert(File.ReadAllText(configPath) == """{"v":2}""", "second write");
    Assert(File.ReadAllText(backupPath) == """{"v":1}""", "backup holds previous version");

    // 2. A brief transient read lock on config.json (blocking ReplaceFileW) recovers within the retry window.
    var release = new ManualResetEventSlim(false);
    var locked = new ManualResetEventSlim(false);
    var holder = Task.Run(() =>
    {
        using var fs = new FileStream(configPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        locked.Set();
        release.Wait();
    });
    locked.Wait();
    var releaseLater = Task.Run(async () =>
    {
        await Task.Delay(60);
        release.Set();
    });
    ConfigService.WriteAtomically(configPath, backupPath, """{"v":3}""");
    Task.WaitAll(holder, releaseLater);
    Assert(File.ReadAllText(configPath) == """{"v":3}""", "recovered after transient lock");
    Assert(File.ReadAllText(backupPath) == """{"v":2}""", "backup preserved after retry");

    // 3. A persistent lock on config.json.bak forces File.Replace to fail, but the Move fallback still commits config.json.
    using (var bakLock = new FileStream(backupPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        ConfigService.WriteAtomically(configPath, backupPath, """{"v":4}""");
    }
    Assert(File.ReadAllText(configPath) == """{"v":4}""", "committed via fallback when backup is locked");

    // 4. Temp files are always cleaned up.
    var temps = Directory.GetFiles(root, "*.tmp");
    Assert(temps.Length == 0, $"leftover temp files: {temps.Length}");

    Console.WriteLine("Config save atomic replace, retry, and fallback checks passed.");
}
finally
{
    try { Directory.Delete(root, recursive: true); } catch { }
}

static void Assert(bool ok, string message)
{
    if (!ok) throw new Exception("Check failed: " + message);
}
