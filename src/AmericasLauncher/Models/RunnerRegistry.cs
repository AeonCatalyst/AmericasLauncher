// SPDX-License-Identifier: GPL-2.0-only
using static AmericasLauncher.Models.InstallationKind;
using static AmericasLauncher.Models.RunnerCapability;

namespace AmericasLauncher.Models;

/// <summary>
/// Definitions are shared. Each window indexes its own mutable profiles so edits to a custom
/// name or URL are visible everywhere without copying them into the registry.
/// </summary>
internal sealed class RunnerRegistry
{
    private const RunnerCapability VodkaFamilyCapabilities = DirectRuntime | ConsolePicker | ConsoleArgument | VodkaSettings
        | RequiresD3D12 | VodkaBuildTools | NvidiaProfile;

    // A CNF version always opens the same panel, even when its row is on Other Runners.
    // Saved settings and logs use the panel ID (cnf:amd). Shortcuts and Other Runners
    // use the hyphenated ID (cnf-amd). Neither spelling depends on the enum member name.
    private sealed record CnfVariant(CnfRunner Runner, string Key, string Name, string Description, string? LinkNotes = null)
    {
        public RunnerDefinition Panel { get; } = new(new("cnf:" + Key), RunnerPage.LaunchGame, [CnfPackage], cnf: Runner);
        public string ShortcutId { get; } = "cnf-" + Key;
    }

    private static readonly Dictionary<CnfRunner, CnfVariant> CnfVariants = new CnfVariant[]
    {
        new(CnfRunner.Original, "original", "Original CNF", "The original Larp CNF build.",
            "The original Larp CNF build. Install, Launch Game and Game Settings are on the Larp Based page, which opens from this card."),
        new(CnfRunner.Community, "community", "Larpcity (Community)", "Community CNF-Larp"),
        new(CnfRunner.Amd, "amd", "Larp-AMD", "Community Larp for AMD Gpu"),
        new(CnfRunner.Gimzzy, "gimzzy", "Gimzzy", "Gimzzy - Based from Larp",
            "Gimzzy - Based Larp-CNF runner. Install, Launch Game and Game Settings are on the Larp Based page, which opens from this card.")
    }.ToDictionary(variant => variant.Runner);

    private static RunnerDefinition CnfEntry(CnfRunner runner, RunnerPage page)
    {
        var variant = GetCnfVariant(runner);
        return page == RunnerPage.LaunchGame ? variant.Panel
            : new RunnerDefinition(new(variant.ShortcutId), page, [CnfPackage], cnf: runner);
    }

    // Default order before favourites. Moving a CNF entry between lists changes
    // which page checks it for updates. Both lists open the same Launch Game panel.
    private static readonly RunnerDefinition[] ListedDefinitions =
    [
        new(RunnerId.Vodka, RunnerPage.LaunchGame, [GitHubRelease],
            VodkaFamilyCapabilities | ProPreset | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp),
        new(RunnerId.VodkaRdna, RunnerPage.LaunchGame, [ChannelSource],
            VodkaFamilyCapabilities | ShaderReplacement | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp),
        CnfEntry(CnfRunner.Community, RunnerPage.LaunchGame),
        CnfEntry(CnfRunner.Amd, RunnerPage.LaunchGame),
        new(RunnerId.Bogdy, RunnerPage.LaunchGame, [BogdyPackage], DirectRuntime | ConsolePicker | SharedQuickSetup),
        new(RunnerId.Lmb, RunnerPage.LaunchGame, [LmbPackage]),

        new(new("sandbar"), RunnerPage.OtherRunners, [GitSource], SharedQuickSetup),
        new(RunnerId.Darner, RunnerPage.OtherRunners, [DedicatedRelease]),
        new(RunnerId.FoxHound, RunnerPage.OtherRunners, [DedicatedRelease], ExternalConsole),
        new(RunnerId.ReVictory, RunnerPage.OtherRunners, [DedicatedRelease]),
        new(RunnerId.MiniXs, RunnerPage.OtherRunners, [DedicatedRelease]),

        CnfEntry(CnfRunner.Original, RunnerPage.OtherRunners),
        CnfEntry(CnfRunner.Gimzzy, RunnerPage.OtherRunners)
    ];

    private static readonly Dictionary<RunnerId, RunnerDefinition> DefinitionsById = ListedDefinitions.ToDictionary(d => d.Id);

    static RunnerRegistry()
    {
        // A CNF link has a separate ID. Keep the underlying panel addressable by Quick Play.
        foreach (var variant in CnfVariants.Values)
            DefinitionsById.TryAdd(variant.Panel.Id, variant.Panel);

        // Old runners.json files may still contain Project-Kovak. Shortcuts can
        // open its panel, but it no longer has a row in either list.
        DefinitionsById.Add(RunnerId.Kovak, new(RunnerId.Kovak, RunnerPage.LaunchGame, [ChannelSource],
            VodkaFamilyCapabilities | ShaderReplacement, launchOptions: LaunchOptionFormat.Kovak));
    }

    public static RunnerDefinition Lmb => DefinitionsById[RunnerId.Lmb];

    private static CnfVariant GetCnfVariant(CnfRunner runner) =>
        CnfVariants.TryGetValue(runner, out var variant) ? variant : throw new ArgumentOutOfRangeException(nameof(runner));

    public static RunnerDefinition GetCnfDefinition(CnfRunner runner) => GetCnfVariant(runner).Panel;
    public static string CnfShortcutId(CnfRunner runner) => GetCnfVariant(runner).ShortcutId;
    public static string CnfCardDescription(CnfRunner runner) => GetCnfVariant(runner).Description;
    public static string CnfDisplayName(CnfRunner runner) =>
        CnfVariants.TryGetValue(runner, out var variant) ? variant.Name : runner.ToString();

    public static RunnerDefinition? FindBuiltInDefinition(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : DefinitionsById.GetValueOrDefault(new RunnerId(id));

    // Accept older shortcut names without changing saved profile IDs.
    public static CnfRunner? ParseCnfShortcut(string id) => id.ToLowerInvariant() switch
    {
        "original-cnf" => CnfRunner.Original,
        "larpcity" or "community" => CnfRunner.Community,
        "larp-amd" => CnfRunner.Amd,
        "gimzzy" => CnfRunner.Gimzzy,
        _ => FindBuiltInDefinition(id)?.Cnf
            ?? CnfVariants.Values.FirstOrDefault(v => v.ShortcutId.Equals(id, StringComparison.OrdinalIgnoreCase))?.Runner
    };

    // A saved Quick Play choice may refer to a removed profile. Leave it unselected
    // so the player can choose again instead of launching a different runner.
    public RunnerCard? FindCard(string? id)
    {
        var definition = FindBuiltInDefinition(id);
        if (definition == Lmb) return RunnerCard.Lmb;
        if (definition?.Cnf is { } cnf) return RunnerCard.ForCnf(cnf);
        return FindProfile(id) is { } profile ? RunnerCard.ForProfile(profile) : null;
    }

    // Home and the welcome wizard use short tags for CNF. Resolve them here without
    // changing how a profile named "amd" would be looked up by ID in runners.json.
    public RunnerCard? FindCardByHomeTag(string tag) => FindCard("cnf:" + tag) ?? FindCard(tag);

    public static bool IsProfileId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && !id.Equals(RunnerProfile.AddCustomItemId, StringComparison.OrdinalIgnoreCase)
        && !id.StartsWith("cnf:", StringComparison.OrdinalIgnoreCase) && new RunnerId(id) != RunnerId.Lmb;

    public static RunnerDefinition GetProfileDefinition(RunnerProfile profile)
    {
        if (!IsProfileId(profile.Id))
            throw new ArgumentException("Expected a profile with a non-reserved runner ID.", nameof(profile));
        var id = new RunnerId(profile.Id);
        if (DefinitionsById.TryGetValue(id, out var known)) return known;

        // Profiles added by hand keep the original Git workflow. Custom slots also support
        // releases. The card checks the repository for a Windows download before offering one.
        return new RunnerDefinition(id, RunnerPage.OtherRunners, profile.IsCustom ? [GitSource, GitHubRelease] : [GitSource]);
    }

    private readonly Dictionary<RunnerId, RunnerProfile> _profilesById = new();
    public IReadOnlyList<RunnerProfile> ConfiguredProfiles { get; }
    public IReadOnlyList<RunnerProfile> DedicatedProfiles { get; }
    public IReadOnlyList<RunnerCard> LaunchGameCards { get; }

    public RunnerRegistry(IEnumerable<RunnerProfile> profiles)
    {
        // Ignore reserved rows without causing ConfigService to rewrite a hand-edited file.
        ConfiguredProfiles = profiles.Where(p => IsProfileId(p.Id)).ToList().AsReadOnly();
        foreach (var profile in ConfiguredProfiles)
            _profilesById.Add(profile.Definition.Id, profile);

        RegisterDedicatedProfiles();

        // Missing profiles in a hand-edited runners.json have no working card.
        // CNF and LMB are independent of that file.
        LaunchGameCards = ListedDefinitions
            .Where(entry => entry.Page == RunnerPage.LaunchGame)
            .Select(entry => FindCard(entry.Id.Value))
            .OfType<RunnerCard>()
            .ToList().AsReadOnly();

        DedicatedProfiles = ListedDefinitions
            .Where(entry => entry.Page == RunnerPage.OtherRunners)
            .Select(entry => FindProfile(entry.Id))
            .OfType<RunnerProfile>()
            .Where(profile => profile.IsPageRunner)
            .ToList().AsReadOnly();
    }

    private void RegisterDedicatedProfiles()
    {
        // Darner comes from runners.json. FoxHound, ReVIctory and MiniXS normally have
        // no row there. Reuse an existing row if present so the card, Quick Play and
        // shortcuts all see the same name and installation status.
        if (FindProfile(RunnerId.Darner) is { } darner)
            darner.Author = "  by TrustNo1-Coder";

        void AddDefault(RunnerProfile profile) => _profilesById.TryAdd(profile.Definition.Id, profile);

        AddDefault(new RunnerProfile
        {
            Id = RunnerId.FoxHound.Value, Name = "FoxHound", Author = "  by readmet3xt-lab",
            Notes = "Runs standalone. Install downloads the FoxHound zip and unpacks it; Launch Game starts Foxhound.exe, which has its own settings window (press F1 in the game for its settings)."
        });
        AddDefault(new RunnerProfile
        {
            Id = RunnerId.ReVictory.Value, Name = "ReVIctory", Author = "  by ReTerryDavis",
            Notes = "Install downloads victory.exe into your Game Folder (set in Settings). Launch Game starts it; Stop Game ends it."
        });
        AddDefault(new RunnerProfile
        {
            Id = RunnerId.MiniXs.Value, Name = "MiniXS", Author = "  by Androtim", IsNew = true,
            Notes = "Runs MiniXS.exe from %LocalAppData%\\minixs. Install downloads a MiniXS release; Play starts the Game Executable from Settings in Series S or Series X mode. Runtime downloads the files it needs."
        });
        foreach (var entry in ListedDefinitions)
        {
            if (entry.Page != RunnerPage.OtherRunners || entry.Cnf is not { } runner) continue;
            var variant = GetCnfVariant(runner);
            AddDefault(new RunnerProfile
            {
                Id = entry.Id.Value,
                Name = variant.Name,
                Notes = variant.LinkNotes ?? variant.Description
            });
        }
    }

    /// <summary>
    /// List built-in source runners first, then release downloads and finally added custom slots.
    /// Profiles already shown on Launch Game stay out of this list.
    /// </summary>
    public IEnumerable<RunnerProfile> OtherRunnerProfiles(IEnumerable<string> addedCustomIds)
    {
        foreach (var profile in ConfiguredProfiles)
            if (profile.Definition.Page == RunnerPage.OtherRunners && !profile.IsCustom && !profile.IsPageRunner)
                yield return profile;
        foreach (var profile in DedicatedProfiles)
            yield return profile;
        foreach (var id in addedCustomIds.Distinct(StringComparer.OrdinalIgnoreCase))
            if (FindProfile(id) is { IsCustom: true } custom)
                yield return custom;
    }

    public RunnerProfile? FindCnfListRow(CnfRunner runner) =>
        FindProfile(CnfShortcutId(runner)) is { Definition.Cnf: not null } row ? row : null;

    public RunnerProfile? FindProfile(RunnerId id) => _profilesById.GetValueOrDefault(id);
    public RunnerProfile? FindProfile(string? id) => string.IsNullOrWhiteSpace(id) ? null : FindProfile(new RunnerId(id));
}
