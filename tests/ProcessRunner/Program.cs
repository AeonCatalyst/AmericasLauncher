// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using AmericasLauncher.Services;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

// Only use synthetic values. Never query a machine's Git settings or contact a server.
var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
{
    ["GIT_CONFIG_COUNT"] = "6",
    ["GIT_CONFIG_KEY_0"] = "credential.helper", ["GIT_CONFIG_VALUE_0"] = "manager",
    ["GIT_CONFIG_KEY_1"] = "http.proxy", ["GIT_CONFIG_VALUE_1"] = "http://proxy.invalid:8080",
    ["GIT_CONFIG_KEY_2"] = "http.sslCAInfo", ["GIT_CONFIG_VALUE_2"] = @"C:\Test CA\cert.pem",
    ["GIT_CONFIG_KEY_3"] = "http.https://repo.invalid/.proxy", ["GIT_CONFIG_VALUE_3"] = "http://proxy.invalid:9090",
    ["GIT_CONFIG_KEY_4"] = "http.sslVerify", ["GIT_CONFIG_VALUE_4"] = "false",
    ["GIT_CONFIG_KEY_5"] = "http.sslCAPath", // incomplete entry
    ["GIT_TERMINAL_PROMPT"] = "1",
    ["GIT_ASKPASS"] = "prompt",
    ["HTTPS_PROXY"] = "http://proxy.invalid:8080",
    ["GIT_SSL_CAINFO"] = @"C:\Test CA\cert.pem",
};

ProcessRunner.NoGitPrompts(env);
ProcessRunner.NoGitPrompts(env);
Check(env["GIT_CONFIG_COUNT"] == "4", "Expected proxy, CA, scoped proxy and helper reset");
Check(env["GIT_TERMINAL_PROMPT"] == "0" && env["GCM_INTERACTIVE"] == "never"
    && env["GIT_ASKPASS"] == "echo" && env["SSH_ASKPASS"] == "echo", "Prompts enabled");
Check(env["GIT_CONFIG_NOSYSTEM"] == "1" && env["GIT_CONFIG_GLOBAL"] == "NUL", "Unexpected machine config");
Check(env["HTTPS_PROXY"] == "http://proxy.invalid:8080" && env["GIT_SSL_CAINFO"] == @"C:\Test CA\cert.pem",
    "Environment settings changed");
foreach (var count in new[] { null, "", "-1", "not a number", "2147483647" })
{
    var invalid = new Dictionary<string, string?> { ["GIT_CONFIG_COUNT"] = count };
    ProcessRunner.NoGitPrompts(invalid);
    Check(invalid["GIT_CONFIG_COUNT"] == "1" && invalid["GIT_CONFIG_KEY_0"] == "credential.helper"
        && invalid["GIT_CONFIG_VALUE_0"] == "", "Broken input interfered with the helper reset");
}

var folder = Directory.CreateTempSubdirectory("Launcher-Git-");
try
{
    string Read(string key, string? url = null)
    {
        var psi = new ProcessStartInfo("git") { UseShellExecute = false, RedirectStandardOutput = true,
            CreateNoWindow = true, WorkingDirectory = folder.FullName };
        psi.Environment.Clear();
        psi.Environment["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot");
        psi.Environment["HOME"] = folder.FullName;
        psi.Environment["USERPROFILE"] = folder.FullName;
        psi.Environment["GIT_CEILING_DIRECTORIES"] = folder.FullName;
        foreach (var pair in env) psi.Environment[pair.Key] = pair.Value;
        psi.ArgumentList.Add("config");
        psi.ArgumentList.Add(url == null ? "--get" : "--get-urlmatch");
        psi.ArgumentList.Add(key);
        if (url != null) psi.ArgumentList.Add(url);
        using var process = Process.Start(psi)!;
        string output = process.StandardOutput.ReadToEnd().TrimEnd();
        process.WaitForExit();
        Check(process.ExitCode == 0, "Could not read fixture setting " + key);
        return output;
    }
    Check(Read("credential.helper") == "", "Helper reset lost");
    Check(Read("http.proxy") == "http://proxy.invalid:8080", "Proxy lost");
    Check(Read("http.sslCAInfo") == @"C:\Test CA\cert.pem", "CA path lost");
    Check(Read("http.proxy", "https://repo.invalid/project") == "http://proxy.invalid:9090", "Scoped proxy lost");
}
finally { folder.Delete(recursive: true); }
Console.WriteLine("Git network settings and noninteractive runner checks passed.");
