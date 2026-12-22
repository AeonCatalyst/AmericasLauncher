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

    private static readonly RunnerDefinition[] BuiltInDefinitions =
    [
        new(RunnerId.Vodka, RunnerPage.LaunchGame, [GitHubRelease],
            VodkaFamilyCapabilities | ProPreset | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp),
        new(RunnerId.VodkaRdna, RunnerPage.LaunchGame, [ChannelSource],
            VodkaFamilyCapabilities | ShaderReplacement | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp),
        new(RunnerId.Kovak, RunnerPage.LaunchGame, [ChannelSource],
            VodkaFamilyCapabilities | ShaderReplacement, launchOptions: LaunchOptionFormat.Kovak),
        new(RunnerId.Bogdy, RunnerPage.LaunchGame, [BogdyPackage], DirectRuntime | ConsolePicker | SharedQuickSetup),

        // LMB and CNF have their own panels and no runners.json profile. Quick Play,
        // play history and logs store these literal IDs, even if a C# enum member is renamed.
        new(RunnerId.Lmb, RunnerPage.LaunchGame, [LmbPackage]),
        new(new("cnf:original"), RunnerPage.LaunchGame, [CnfPackage], cnf: CnfRunner.Original),
        new(new("cnf:community"), RunnerPage.LaunchGame, [CnfPackage], cnf: CnfRunner.Community),
        new(new("cnf:amd"), RunnerPage.LaunchGame, [CnfPackage], cnf: CnfRunner.Amd),
        new(new("cnf:gimzzy"), RunnerPage.LaunchGame, [CnfPackage], cnf: CnfRunner.Gimzzy),

        new(new("sandbar"), RunnerPage.OtherRunners, [GitSource], SharedQuickSetup),
        new(RunnerId.Darner, RunnerPage.OtherRunners, [DedicatedRelease]),
        new(RunnerId.FoxHound, RunnerPage.OtherRunners, [DedicatedRelease], ExternalConsole),
        new(RunnerId.ReVictory, RunnerPage.OtherRunners, [DedicatedRelease]),
        new(RunnerId.MiniXs, RunnerPage.OtherRunners, [DedicatedRelease]),

        // Other Runners stores the shortcut ID for its row and favourites.
        // The CNF panel, Quick Play and logs keep the original colon-separated ID.
        new(new("cnf-original"), RunnerPage.OtherRunners, [CnfPackage], cnf: CnfRunner.Original),
        new(new("cnf-gimzzy"), RunnerPage.OtherRunners, [CnfPackage], cnf: CnfRunner.Gimzzy)
    ];

    private static readonly Dictionary<RunnerId, RunnerDefinition> DefinitionsById = BuiltInDefinitions.ToDictionary(d => d.Id);
    private static readonly Dictionary<CnfRunner, RunnerDefinition> DefinitionsByCnfRunner =
        BuiltInDefinitions.Where(d => d.Page == RunnerPage.LaunchGame && d.Cnf.HasValue).ToDictionary(d => d.Cnf!.Value);

    public static RunnerDefinition Lmb => DefinitionsById[RunnerId.Lmb];
    public static RunnerDefinition GetCnfDefinition(CnfRunner runner) =>
        DefinitionsByCnfRunner.TryGetValue(runner, out var definition)
            ? definition : throw new ArgumentOutOfRangeException(nameof(runner));

    public static RunnerDefinition? FindBuiltInDefinition(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : DefinitionsById.GetValueOrDefault(new RunnerId(id));

    // A shortcut uses "cnf-amd". Quick Play and play history store "cnf:amd".
    // Accept older shortcut names here without changing saved profile IDs.
    public static string CnfShortcutId(CnfRunner runner) => GetCnfDefinition(runner).Id.Value.Replace(':', '-');

    public static CnfRunner? ParseCnfShortcut(string id) => id.ToLowerInvariant() switch
    {
        "original-cnf" => CnfRunner.Original,
        "larpcity" or "community" => CnfRunner.Community,
        "larp-amd" => CnfRunner.Amd,
        "gimzzy" => CnfRunner.Gimzzy,
        _ => FindBuiltInDefinition(id.Replace('-', ':'))?.Cnf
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

    public RunnerRegistry(IEnumerable<RunnerProfile> profiles)
    {
        // Ignore reserved rows without causing ConfigService to rewrite a hand-edited file.
        ConfiguredProfiles = profiles.Where(p => IsProfileId(p.Id)).ToList().AsReadOnly();
        foreach (var profile in ConfiguredProfiles)
            _profilesById.Add(profile.Definition.Id, profile);

        // Darner comes from runners.json. FoxHound, ReVIctory and MiniXS normally have
        // no row there. Reuse an existing row if present so the card, Quick Play and
        // shortcuts all see the same name and installation status.
        var dedicatedProfiles = new List<RunnerProfile>();
        if (FindProfile(RunnerId.Darner) is { } darner)
        {
            darner.Author = "  by TrustNo1-Coder";
            dedicatedProfiles.Add(darner);
        }
        AddDedicatedProfile(new RunnerProfile
        {
            Id = RunnerId.FoxHound.Value, Name = "FoxHound", Author = "  by readmet3xt-lab",
            Notes = "Runs standalone. Install downloads the FoxHound zip and unpacks it; Launch Game starts Foxhound.exe, which has its own settings window (press F1 in the game for its settings)."
        });
        AddDedicatedProfile(new RunnerProfile
        {
            Id = RunnerId.ReVictory.Value, Name = "ReVIctory", Author = "  by ReTerryDavis",
            Notes = "Install downloads victory.exe into your Game Folder (set in Settings). Launch Game starts it; Stop Game ends it."
        });
        AddDedicatedProfile(new RunnerProfile
        {
            Id = RunnerId.MiniXs.Value, Name = "MiniXS", Author = "  by Androtim", IsNew = true,
            Notes = "Runs MiniXS.exe from %LocalAppData%\\minixs. Install downloads a MiniXS release; Play starts the Game Executable from Settings in Series S or Series X mode. Runtime downloads the files it needs."
        });
        AddDedicatedProfile(new RunnerProfile
        {
            Id = CnfShortcutId(CnfRunner.Original), Name = "Original CNF",
            Notes = "The original Larp CNF build. Install, Launch Game and Game Settings are on the Larp Based page, which opens from this card."
        });
        AddDedicatedProfile(new RunnerProfile
        {
            Id = CnfShortcutId(CnfRunner.Gimzzy), Name = "Gimzzy",
            Notes = "Gimzzy - Based Larp-CNF runner. Install, Launch Game and Game Settings are on the Larp Based page, which opens from this card."
        });
        DedicatedProfiles = dedicatedProfiles.AsReadOnly();

        void AddDedicatedProfile(RunnerProfile fallback)
        {
            _profilesById.TryAdd(fallback.Definition.Id, fallback);
            dedicatedProfiles.Add(_profilesById[fallback.Definition.Id]);
        }
    }

    public RunnerProfile? FindCnfListRow(CnfRunner runner) =>
        FindProfile(CnfShortcutId(runner)) is { Definition.Cnf: not null } row ? row : null;

    public RunnerProfile? FindProfile(RunnerId id) => _profilesById.GetValueOrDefault(id);
    public RunnerProfile? FindProfile(string? id) => string.IsNullOrWhiteSpace(id) ? null : FindProfile(new RunnerId(id));
}
