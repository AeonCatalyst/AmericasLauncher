// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace AmericasLauncher.Services;

/// <summary>
/// Installs VODKA's shader-replace pack from the build (target\shader-replace) beside vodka.exe.
/// The game only reads replacements, never caches them, so a new pack does not invalidate the translation
/// cache (the cache lives outside the build folder and is keyed by the translator).
/// Rules, following VODKA's own updater:
///  - allowlist: only <16 hex>.<compute|pixel|vertex|mesh>.<dxil|views|interface|cbvs|srvs|tsrvs|tuavs> is copied
///    (the promoted sidecars cbvs/srvs/tsrvs/tuavs are part of it, so they are restored on every install);
///  - every copy is checked against the SHA-256 of its source before the pack is switched;
///  - files of the previous pack that the new one does not have are moved to a quarantine folder, not deleted;
///  - the previous pack is kept until the new one is in place, and comes back if the switch fails.
/// </summary>
internal static class VodkaShaderPack
{
    private static readonly Regex Allowed = new(
        @"^[0-9a-f]{16}\.(compute|pixel|vertex|mesh)\.(dxil|views|interface|cbvs|srvs|tsrvs|tuavs)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string PackName = "shader-replace";
    private const string ManifestName = "shader-replace.sha256";

    /// <summary>
    /// Copies <paramref name="sourceDir"/> into <paramref name="outputDir"/>\shader-replace. Returns false (and keeps
    /// the previous pack in place) when anything fails.
    /// </summary>
    internal static bool Install(string sourceDir, string outputDir, Action<string> log)
    {
        if (!Directory.Exists(sourceDir))
        {
            log(@"[!!] The build did not produce target\shader-replace. The previous shader pack stays in place.");
            return false;
        }
        var files = Directory.EnumerateFiles(sourceDir).Where(f => Allowed.IsMatch(Path.GetFileName(f)))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
        var ignored = Directory.EnumerateFiles(sourceDir).Count() - files.Count;
        if (files.Count == 0)
        {
            log(@"[!!] target\shader-replace has no shader files. The previous shader pack stays in place.");
            return false;
        }

        var names = files.Select(f => Path.GetFileName(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staging = Path.Combine(outputDir, PackName + ".new");
        var current = Path.Combine(outputDir, PackName);
        var previous = Path.Combine(outputDir, PackName + ".old");
        try
        {
            Directory.CreateDirectory(outputDir);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            // 1. Copy every allowed file and check it against its source.
            var lines = new List<string>();
            foreach (var file in files)
            {
                var name = Path.GetFileName(file)!;
                var target = Path.Combine(staging, name);
                File.Copy(file, target, overwrite: true);
                var hash = Sha256(target);
                if (hash != Sha256(file)) throw new IOException($"{name} does not match its source after the copy.");
                lines.Add($"{hash}  {name}");
            }

            // 2. Switch the packs. The previous one is kept until the new one is in place.
            if (Directory.Exists(previous)) Directory.Delete(previous, true);
            if (Directory.Exists(current)) Directory.Move(current, previous);
            try
            {
                Directory.Move(staging, current);
            }
            catch
            {
                if (!Directory.Exists(current) && Directory.Exists(previous)) Directory.Move(previous, current);
                throw;
            }

            // 3. Quarantine what the new pack no longer has, then drop the previous pack.
            var quarantined = 0;
            var quarantine = Path.Combine(outputDir, PackName + "-quarantine", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (Directory.Exists(previous))
            {
                foreach (var old in Directory.EnumerateFiles(previous))
                {
                    if (names.Contains(Path.GetFileName(old))) continue;
                    Directory.CreateDirectory(quarantine);
                    File.Move(old, Path.Combine(quarantine, Path.GetFileName(old)), overwrite: true);
                    quarantined++;
                }
                Directory.Delete(previous, true);
            }

            // 4. Record the fingerprint next to the pack and check the installed files against it.
            File.WriteAllLines(Path.Combine(outputDir, ManifestName), lines);
            if (Verify(outputDir) is { } problem)
            {
                log("[!!] " + problem);
                return false;
            }

            var sidecars = files.Count(f => Regex.IsMatch(Path.GetFileName(f), @"\.(cbvs|srvs|tsrvs|tuavs)$", RegexOptions.IgnoreCase));
            log($"[ok] Shader pack installed: {files.Count} files ({sidecars} promoted sidecars)." +
                (ignored > 0 ? $" {ignored} other file(s) in target\\shader-replace were not copied." : "") +
                (quarantined > 0 ? $" {quarantined} file(s) of the previous pack moved to {quarantine}." : ""));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log("[!!] Shader pack not installed: " + ex.Message + " The previous pack stays in place.");
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { /* best effort */ }
            return false;
        }
    }

    /// <summary>Checks the installed pack against the fingerprint written by <see cref="Install"/>. Null when it matches.</summary>
    internal static string? Verify(string outputDir)
    {
        var manifest = Path.Combine(outputDir, ManifestName);
        var pack = Path.Combine(outputDir, PackName);
        if (!File.Exists(manifest)) return "No shader pack fingerprint next to vodka.exe.";
        foreach (var line in File.ReadAllLines(manifest))
        {
            var parts = line.Split("  ", 2);
            if (parts.Length != 2) return "Malformed shader pack fingerprint.";
            var path = Path.Combine(pack, parts[1]);
            if (!File.Exists(path)) return $"Shader file missing: {parts[1]}.";
            if (Sha256(path) != parts[0]) return $"Shader file does not match its fingerprint: {parts[1]}.";
        }
        return null;
    }

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
