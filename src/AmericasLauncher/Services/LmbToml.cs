// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text.RegularExpressions;

namespace AmericasLauncher.Services;

/// <summary>
/// The DLC switches of Larp More Better, kept in [addons] of lmb.toml: the same keys the launcher's Home page writes.
/// The game reads them when it starts, so a change takes effect on the next start.
/// </summary>
public static class LmbToml
{
    public const string UltimateEdition = "ultimate_edition";
    public const string ViceCityPack = "vice_city_pack";

    private static string FilePath => Path.Combine(LmbService.Root, "lmb.toml");

    public static bool Read(string key)
    {
        if (!File.Exists(FilePath)) return false;
        var rx = new Regex(@"^\s*" + key + @"\s*=\s*(true|false)\b");
        foreach (var line in File.ReadAllLines(FilePath))
        {
            var m = rx.Match(line);
            if (m.Success) return m.Groups[1].Value == "true";
        }
        return false;
    }

    /// <summary>Changes one key in [addons]: replaces its line, or adds it under [addons] (creating the section if needed).</summary>
    public static void Write(string key, bool value)
    {
        var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).ToList() : new List<string>();
        var rx = new Regex(@"^\s*" + key + @"\s*=");
        var text = $"{key} = {(value ? "true" : "false")}";
        var at = lines.FindIndex(l => rx.IsMatch(l));
        if (at >= 0)
        {
            lines[at] = text;
        }
        else
        {
            var section = lines.FindIndex(l => l.Trim() == "[addons]");
            if (section >= 0)
            {
                lines.Insert(section + 1, text);
            }
            else
            {
                if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
                lines.Add("[addons]");
                lines.Add(text);
            }
        }
        File.WriteAllLines(FilePath, lines);
    }
}
