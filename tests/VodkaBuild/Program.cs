// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}

using var reader = new StreamReader(typeof(ConfigService).Assembly.GetManifestResourceStream("Data/runners.json")!);
var vodka = ConfigService.ParseRunners(reader.ReadToEnd())!.Single(p => p.Id == "vodka");
var steps = VodkaBuild.Steps(vodka).ToArray();
Check(steps.Select(s => s.Command).SequenceEqual(vodka.BuildCommands.Skip(1)), "Wrong commands after folding the target");
Check(steps[0].UseV3 && steps.Skip(1).All(s => !s.UseV3), "Only the Cargo step should request v3");

foreach (var other in new[]
{
    new RunnerProfile { Id = "custom", BuildCommands = vodka.BuildCommands },
    new RunnerProfile { Id = "vodka", BuildCommands = ["set RUSTFLAGS=-C opt-level=2", vodka.BuildCommands[1]] },
    new RunnerProfile { Id = "vodka", BuildCommands = [vodka.BuildCommands[0], "cargo build --release"] }
})
{
    var original = VodkaBuild.Steps(other).ToArray();
    Check(original.All(s => !s.UseV3) && original.Select(s => s.Command).SequenceEqual(other.BuildCommands),
        "Changed another runner or a hand-edited command");
}

const string key = "CARGO_ENCODED_RUSTFLAGS";
const string link = "-Clink-arg=C:\\Build Tools\\exports.obj\u001f-Clink-arg=/EXPORT:D3D12SDKVersion,DATA";
var agility = new Dictionary<string, string?> { [key] = link };
Check(VodkaBuild.CommandEnvironment(false, agility) == agility, "Changed a non-Cargo step");
Check(VodkaBuild.CargoEnvironment(null, false, null, null) == null, "Enabled v3 on an unsupported CPU");
Check(VodkaBuild.CargoEnvironment(agility, false, null, null)?[key] == link, "Lost Agility on an older CPU");
Check(VodkaBuild.CargoEnvironment(null, true, "custom", null) == null, "Replaced inherited RUSTFLAGS");
Check(VodkaBuild.CargoEnvironment(null, true, null, "custom") == null, "Replaced inherited encoded flags");
Check(VodkaBuild.CargoEnvironment(agility, true, "-C opt-level=2", null)?[key] == "-C\u001fopt-level=2\u001f" + link,
    "Failed to combine plain flags with Agility");
Check(VodkaBuild.CargoEnvironment(agility, true, "ignored", "custom")?[key] == "custom\u001f" + link,
    "Encoded flags should take precedence");

// Run the bundled command in a fresh shell with a stub Cargo. Never build or download a runner.
var root = Directory.CreateTempSubdirectory("Vodka build ");
try
{
    File.WriteAllText(Path.Combine(root.FullName, "cargo.cmd"), "@echo [%RUSTFLAGS%][%CARGO_ENCODED_RUSTFLAGS%]\r\n");
    string RunCargo(IReadOnlyDictionary<string, string?>? environment)
    {
        var start = new ProcessStartInfo("cmd.exe", "/d /c " + steps[0].Command)
        {
            WorkingDirectory = root.FullName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        start.Environment["PATH"] = root.FullName;
        start.Environment.Remove("RUSTFLAGS");
        start.Environment.Remove(key);
        if (environment != null) LaunchOptionsService.Apply(start.Environment, environment);
        using var cargo = Process.Start(start)!;
        var flags = cargo.StandardOutput.ReadToEnd().Trim();
        cargo.WaitForExit();
        Check(cargo.ExitCode == 0, "Stub Cargo failed");
        return flags;
    }

    Check(RunCargo(VodkaBuild.CargoEnvironment(agility, true, null, null)) == "[][-C\u001ftarget-cpu=x86-64-v3\u001f" + link + "]",
        "Lost the target or the Agility arguments");
    Check(agility[key] == link, "Modified the original Agility arguments");
    Check(RunCargo(VodkaBuild.CargoEnvironment(null, true, null, null)) == "[-C target-cpu=x86-64-v3][]",
        "Retry without Agility lost the CPU target");
    Console.WriteLine("Vodka build checks passed.");
}
finally
{
    root.Delete(recursive: true);
}
