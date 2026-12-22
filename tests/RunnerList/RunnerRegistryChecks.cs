// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher;
using AmericasLauncher.Models;

internal static class RunnerRegistryChecks
{
    public static void Run(IEnumerable<RunnerProfile> shipped)
    {
        // Discover new constants even if the author forgot both the title and the definition.
        var ids = typeof(RunnerIds).GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToArray();
        var catalog = typeof(BuiltInRunners).GetFields()
            .Where(field => field.FieldType == typeof(BuiltInRunner))
            .Select(field => (BuiltInRunner)field.GetValue(null)!);
        CheckIds("built-in catalog", ids, catalog.Select(runner => runner.Id));

        var registry = new RunnerRegistry(shipped);
        foreach (var id in ids)
        {
            if (id != id.ToLowerInvariant() || string.IsNullOrWhiteSpace(BuiltInRunners.Find(id)?.Title))
                throw new Exception($"Missing title or noncanonical runner ID '{id}'.");

            // Custom slots receive their installation methods from GetProfileDefinition.
            // Every other built-in must have its own entry, even if it uses ordinary Git.
            if (!RunnerIds.IsCustomSlot(id) && RunnerRegistry.FindBuiltInDefinition(id)?.Id != id)
                throw new Exception($"Missing built-in definition for '{id}'.");
        }

        // Include all optional custom slots. Project-Kovak is still recognized in
        // old configurations but deliberately has no entry on either page.
        var listed = registry.LaunchGameCards.Select(card => card.RunnerId)
            .Concat(registry.OtherRunnerProfiles(RunnerIds.CustomSlots).Select(profile => profile.Id));
        CheckIds("runner pages", ids.Where(id => id != RunnerIds.Kovak), listed);

        foreach (var runner in Enum.GetValues<CnfRunner>())
        {
            var id = RunnerRegistry.CnfId(runner);
            if (registry.FindCard(id)?.Cnf != runner)
                throw new Exception($"CNF shortcut '{id}' does not open {runner}.");
        }

        // The CNF rows share one handler. Each dedicated release needs its own
        // install, play and update actions bound by MainWindow.
        var releases = ids.Where(id => RunnerRegistry.FindBuiltInDefinition(id)?.Offers(InstallationKind.DedicatedRelease) == true);
        var releaseRows = registry.DedicatedProfiles.Where(profile => profile.Definition.Cnf == null);
        CheckIds("dedicated release rows", releases, releaseRows.Select(profile => profile.Id));
        CheckIds("dedicated release handlers", releases, MainWindow.DedicatedReleaseIds);
        Console.WriteLine("Runner catalog, page and dedicated action checks passed.");
    }

    private static void CheckIds(string source, IEnumerable<string> expected, IEnumerable<string> actual)
    {
        var required = expected.Order(StringComparer.Ordinal).ToArray();
        var found = actual.Order(StringComparer.Ordinal).ToArray();
        if (!required.SequenceEqual(found) || found.Distinct().Count() != found.Length)
            throw new Exception($"Invalid {source}. Expected [{string.Join(", ", required)}], got [{string.Join(", ", found)}].");
    }
}
