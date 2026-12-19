// SPDX-License-Identifier: GPL-2.0-only
using System.Text.RegularExpressions;

namespace AmericasLauncher.Services;

/// <summary>
/// Reads which components a runner's scripts/get-runtimes.ps1 can download. The script refuses the whole request when
/// one name is unknown to it, so the names are checked before it is run.
/// </summary>
public static class RuntimeScript
{
    /// <summary>The components that <paramref name="script"/> (its text) does not define, in the order asked for.</summary>
    public static string[] Unknown(string script, IEnumerable<string> components) => components.Where(c => !Regex.IsMatch(
        script, @"(?m)^\s*" + Regex.Escape(c) + @"\s*=\s*@\{")).ToArray();
}
