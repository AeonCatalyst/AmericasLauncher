// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Models;
using AmericasLauncher.Services;
using System.Collections.Concurrent;
using System.Diagnostics;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

var root = Directory.CreateTempSubdirectory("Launcher checkout-");
try
{
    // Only local, disposable Git repositories. No downloads, third-party scripts or build commands.
    Environment.SetEnvironmentVariable("GIT_ALLOW_PROTOCOL", "file");
    Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", "NUL");
    Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
    Environment.SetEnvironmentVariable("HOME", root.FullName);
    var origin = root.CreateSubdirectory("source").FullName;
    void Git(params string[] words)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = origin, UseShellExecute = false, CreateNoWindow = true };
        foreach (var word in words) psi.ArgumentList.Add(word);
        using var process = Process.Start(psi)!;
        process.WaitForExit();
        Check(process.ExitCode == 0, "Fixture preparation failed");
    }
    void Commit(string value)
    {
        File.WriteAllText(Path.Combine(origin, "example.txt"), value);
        Git("add", "example.txt");
        Git("-c", "user.name=Fixture", "-c", "user.email=fixture@example.invalid", "commit", "-qm", value);
    }
    Git("init", "-q", "-b", "main");
    Commit("first");

    var service = new RunnerService();
    RunnerService.CustomRunnersRoot = root.CreateSubdirectory("runner folders").FullName;
    var runner = new RunnerProfile { Id = "fixture", Name = "Fixture", Branch = "main", GitUrl = new Uri(origin).AbsoluteUri };
    var folder = RunnerService.SourceDir(runner);
    var log = new ConcurrentQueue<string>();
    Task<bool> Update() => service.UpdateSourceAsync(runner, log.Enqueue);
    var occupied = Directory.CreateDirectory(folder);
    var keep = Path.Combine(folder, "personal.txt");
    File.WriteAllText(keep, "keep");
    Check(!await Update() && File.ReadAllText(keep) == "keep" && !RunnerService.HasSource(runner),
        "An occupied non-Git folder was replaced");
    Check(!await service.UpdateVodkaSourceAsync(runner, VodkaSource.Stable, log.Enqueue)
        && File.ReadAllText(keep) == "keep", "Channel update did not stop at the occupied folder");
    File.Delete(keep);
    runner.Branch = "missing-branch";
    Check(!await Update() && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any(),
        "Failed download changed an empty destination");
    Check(!Directory.EnumerateDirectories(occupied.Parent!.FullName, "*.partial").Any(), "Partial clone was left behind");
    runner.Branch = "main";
    Check(await Update() && RunnerService.HasSource(runner), "Could not retry into an empty directory");
    var file = Path.Combine(folder, "example.txt");
    Check(File.ReadAllText(file) == "first", "Wrong first revision");
    File.WriteAllText(file, "user edit");
    Commit("second");
    Check(!await Update() && File.ReadAllText(file) == "user edit", "Conflicting change overwrote local edits");
    File.WriteAllText(file, "first");
    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-1));
    Check(await Update() && File.ReadAllText(file) == "second", "Clean checkout did not update: " + string.Join("\n", log));
    File.WriteAllText(file, "staged change");
    Git("-C", folder, "add", "example.txt");
    Check(!await Update() && File.ReadAllText(file) == "staged change", "Staged change was lost");
    Git("-C", folder, "diff", "--quiet", "--", "example.txt");

    // A manually selected destination can be a link even when the folder itself looks empty.
    runner.Id = "linked";
    var other = root.CreateSubdirectory("other");
    DirectoryInfo? link = null;
    try { link = (DirectoryInfo)Directory.CreateSymbolicLink(RunnerService.SourceDir(runner), other.FullName); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    { Console.WriteLine("Directory links unavailable on this machine."); }
    if (link != null)
    {
        Check(!await Update() && link.LinkTarget != null && !other.EnumerateFileSystemInfos().Any(), "Followed a linked target");
        link.Delete();
        Console.WriteLine("Linked checkout check passed.");
    }
    runner.Id = "retry";
    Check(await Update() && File.ReadAllText(Path.Combine(RunnerService.SourceDir(runner), "example.txt")) == "second",
        "A new checkout did not complete");
    // Old releases need a local matrix -> mtx edit. The newer release changes the same lines.
    const string shader = "shaders/replace/example.compute.hlsl";
    const string oldText = "ByteAddressBuffer matrix = buffer;\nuint n = matrix.Load(0);\n";
    const string newText = "ByteAddressBuffer matrix_buf = buffer;\nuint n = matrix_buf.Load(0);\n";
    Directory.CreateDirectory(Path.Combine(origin, "shaders", "replace"));
    File.WriteAllText(Path.Combine(origin, shader), oldText);
    Git("add", shader);
    Commit("old shader");
    Git("tag", "v1");
    runner.Id = "vodka";
    Task<bool> Version(string tag) => service.UpdateVodkaSourceAsync(runner, VodkaSource.Version, log.Enqueue, version: tag);
    Check(await Version("v1"), "Could not check out the old release");
    var vodka = RunnerService.SourceDir(runner);
    var local = Path.Combine(vodka, shader);
    Check(VodkaShaderFix.Apply(vodka, log.Enqueue) == 1, "Build did not patch the shader");
    File.WriteAllText(Path.Combine(origin, shader), newText);
    Git("add", shader);
    Commit("new shader");
    Git("tag", "v2");

    var patched = File.ReadAllText(local);
    Check(await Version("v1") && File.ReadAllText(local) == patched, "Same version undid the build fix");
    Git("-C", vodka, "add", shader);
    Check(!await Version("v2") && File.ReadAllText(local) == patched, "Staged shader was lost");
    Git("-C", vodka, "diff", "--quiet", "--", shader);
    Git("-C", vodka, "restore", "--staged", "--", shader);
    File.AppendAllText(local, "// local edit\n");
    Check(!await Version("v2") && File.ReadAllText(local) == patched + "// local edit\n", "Overwrote an edited shader");
    File.WriteAllText(local, patched);
    var unrelated = Path.Combine(vodka, "personal.txt");
    File.WriteAllText(unrelated, "keep");
    Check(await Version("v2") && File.ReadAllText(local) == newText, "Build's rename blocked the update: " + string.Join("\n", log));
    Check(File.ReadAllText(unrelated) == "keep", "Update removed an unrelated file");
    Console.WriteLine("Occupied, failed, retried, edited, updated, new checkout and Vodka shader checks passed.");
}
finally
{
    RunnerService.DeleteDirectorySafe(root.FullName);
}
