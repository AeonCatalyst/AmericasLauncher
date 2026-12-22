// SPDX-License-Identifier: GPL-2.0-only
using static AmericasLauncher.Models.InstallationKind;
using static AmericasLauncher.Models.ExistingInstallationKind;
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

    private sealed record CnfVariant(CnfRunner Variant, BuiltInRunner Runner, string Description);

    private static readonly Dictionary<CnfRunner, CnfVariant> CnfVariants = new CnfVariant[]
    {
        new(CnfRunner.Original, BuiltInRunners.CnfOriginal, "The original Larp CNF build."),
        new(CnfRunner.Community, BuiltInRunners.CnfCommunity, "Community CNF-Larp"),
        new(CnfRunner.Amd, BuiltInRunners.CnfAmd, "Community Larp for AMD Gpu"),
        new(CnfRunner.Gimzzy, BuiltInRunners.CnfGimzzy, "Gimzzy - Based from Larp")
    }.ToDictionary(variant => variant.Variant);

    private static RunnerDefinition CnfEntry(CnfRunner runner, RunnerPage page) =>
        new(CnfId(runner), page, [CnfPackage],
            launcherOptions: new(CanCloseOnStart: false, CanCloseOnExit: true), cnf: runner,
            existingInstallation: runner == CnfRunner.Gimzzy ? null : new(Folder, @"bin\larp.exe"));

    // Default order on each page before favourites. Moving a CNF entry between lists changes
    // which page checks it for updates. Both lists open the same CNF panel.
    private static readonly RunnerDefinition[] ListedDefinitions =
    [
        new(RunnerIds.Vodka, RunnerPage.LaunchGame, [GitHubRelease],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            capabilities: VodkaFamilyCapabilities | ProPreset | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp,
            existingInstallation: new(Executable, "vodka.exe", PreferredForUnknownBuild: true)),
        new(RunnerIds.VodkaRdna, RunnerPage.LaunchGame, [ChannelSource],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            capabilities: VodkaFamilyCapabilities | ShaderReplacement | SharedQuickSetup | FirstLaunchNotice | FirstInstallPresets,
            launchOptions: LaunchOptionFormat.Larp, existingInstallation: new(Executable, "vodka.exe")),
        CnfEntry(CnfRunner.Community, RunnerPage.LaunchGame),
        CnfEntry(CnfRunner.Amd, RunnerPage.LaunchGame),
        new(RunnerIds.Bogdy, RunnerPage.LaunchGame, [BogdyPackage],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            capabilities: DirectRuntime | ConsolePicker | SharedQuickSetup,
            existingInstallation: new(ExistingInstallationKind.None, "victory-amd.exe")),
        new(RunnerIds.Lmb, RunnerPage.LaunchGame, [LmbPackage],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true)),

        new(RunnerIds.Sandbar, RunnerPage.OtherRunners, [GitSource],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            capabilities: SharedQuickSetup,
            existingInstallation: new(Executable, "victory.exe")),
        new(RunnerIds.Darner, RunnerPage.OtherRunners, [DedicatedRelease],
            launcherOptions: new(CanCloseOnStart: false, CanCloseOnExit: false),
            existingInstallation: new(Folder, "darner.exe", AllowEmptyFolder: true)),
        new(RunnerIds.FoxHound, RunnerPage.OtherRunners, [DedicatedRelease],
            launcherOptions: new(CanCloseOnStart: false, CanCloseOnExit: false),
            capabilities: ExternalConsole,
            existingInstallation: new(Folder, "Foxhound.exe", AllowEmptyFolder: true)),
        new(RunnerIds.ReVictory, RunnerPage.OtherRunners, [DedicatedRelease],
            launcherOptions: new(CanCloseOnStart: false, CanCloseOnExit: false),
            existingInstallation: new(Folder, "victory.exe", AllowEmptyFolder: true)),
        new(RunnerIds.MiniXs, RunnerPage.OtherRunners, [DedicatedRelease],
            launcherOptions: new(CanCloseOnStart: false, CanCloseOnExit: false),
            existingInstallation: new(Folder, "MiniXS.exe")),

        CnfEntry(CnfRunner.Original, RunnerPage.OtherRunners),
        CnfEntry(CnfRunner.Gimzzy, RunnerPage.OtherRunners)
    ];

    private static readonly Dictionary<string, RunnerDefinition> DefinitionsById =
        ListedDefinitions.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

    static RunnerRegistry()
    {
        // Old runners.json files may still contain Project-Kovak. Shortcuts can
        // open its panel, but it no longer has a row in either list.
        DefinitionsById.Add(RunnerIds.Kovak, new(RunnerIds.Kovak, RunnerPage.LaunchGame, [ChannelSource],
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            capabilities: VodkaFamilyCapabilities | ShaderReplacement, launchOptions: LaunchOptionFormat.Kovak,
            existingInstallation: new(Executable)));
    }

    public static RunnerDefinition Lmb => DefinitionsById[RunnerIds.Lmb];

    private static CnfVariant GetCnfVariant(CnfRunner runner) =>
        CnfVariants.TryGetValue(runner, out var variant) ? variant : throw new ArgumentOutOfRangeException(nameof(runner));

    public static BuiltInRunner GetCnfRunner(CnfRunner runner) => GetCnfVariant(runner).Runner;
    public static string CnfId(CnfRunner runner) => GetCnfRunner(runner).Id;
    public static RunnerDefinition GetCnfDefinition(CnfRunner runner) => DefinitionsById[CnfId(runner)];
    public static CnfRunner? CnfFromId(string? id) => FindBuiltInDefinition(id)?.Cnf;
    public static string CnfCardDescription(CnfRunner runner) => GetCnfVariant(runner).Description;
    public static string CnfDisplayName(CnfRunner runner) =>
        CnfVariants.TryGetValue(runner, out var variant) ? variant.Runner.Title : runner.ToString();

    public static RunnerDefinition? FindBuiltInDefinition(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : DefinitionsById.GetValueOrDefault(id);

    // A saved Quick Play choice may refer to a removed profile. Leave it unselected
    // so the player can choose again instead of launching a different runner.
    public RunnerCard? FindCard(string? id)
    {
        var definition = FindBuiltInDefinition(id);
        if (definition == Lmb) return RunnerCard.Lmb;
        if (definition?.Cnf is { } cnf) return RunnerCard.ForCnf(cnf);
        return FindProfile(id) is { } profile ? RunnerCard.ForProfile(profile) : null;
    }

    public static bool IsProfileId(string? id) => ProfileIdConflict(id) == null;

    // Startup, shortcuts and card creation share this check. A profile can
    // own an old shortcut alias such as "Community" if the ID is free.
    private static string? ProfileIdConflict(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "The profile needs an ID.";
        id = id.Trim();
        switch (id.ToLowerInvariant())
        {
            case ReservedRunnerIds.QuickPlay:
                return "This ID starts the Quick Play selection on Home.";
            case ReservedRunnerIds.AddCustomItem:
                return "This ID opens Add Custom Runner.";
        }

        if (id.StartsWith(ReservedRunnerIds.LegacyCnfPrefix, StringComparison.OrdinalIgnoreCase))
            return "The cnf: prefix is reserved for older CNF shortcuts and settings.";

        // CNF rows on Other Runners have real profiles. The standalone CNF
        // and LMB cards on Launch Game already exist without runners.json.
        var definition = FindBuiltInDefinition(id);
        return definition == Lmb || definition is { Cnf: not null, Page: RunnerPage.LaunchGame }
            ? "This ID belongs to a built-in Launch Game card."
            : null;
    }

    public static RunnerDefinition GetProfileDefinition(RunnerProfile profile)
    {
        if (!IsProfileId(profile.Id))
            throw new ArgumentException("Expected a profile with a non-reserved runner ID.", nameof(profile));
        if (DefinitionsById.TryGetValue(profile.Id, out var known)) return known;

        // Hand-added Git profiles and custom slots can both run the player's own executable.
        // Only custom slots also offer to install a release from the configured repository.
        InstallationKind[] methods = profile.IsCustom ? [GitSource, GitHubRelease] : [GitSource];
        return new RunnerDefinition(profile.Id, RunnerPage.OtherRunners, methods,
            launcherOptions: new(CanCloseOnStart: true, CanCloseOnExit: true),
            existingInstallation: new(Executable));
    }

    private readonly Dictionary<string, RunnerProfile> _profilesById = new(StringComparer.OrdinalIgnoreCase);
    internal sealed record SkippedProfile(string Id, string Name, string Reason);
    public IReadOnlyList<SkippedProfile> SkippedProfiles { get; }
    public IReadOnlyList<RunnerProfile> ConfiguredProfiles { get; }
    public IReadOnlyList<RunnerProfile> DedicatedProfiles { get; }
    public IReadOnlyList<RunnerProfile> CnfRows { get; }
    public IReadOnlyList<RunnerCard> LaunchGameCards { get; }

    // List the standalone cards first, then profiles in file order. A built-in
    // added by the launcher (such as MiniXS) is also eligible without a JSON row.
    private IEnumerable<RunnerCard> SetupCards =>
        CnfVariants.Keys.Select(RunnerCard.ForCnf)
            .Append(RunnerCard.Lmb)
            .Concat(_profilesById.Values
                .Where(profile => profile.Definition.Cnf == null && profile.Definition.Id != RunnerIds.Kovak)
                .Select(RunnerCard.ForProfile));

    // Darner and MiniXS have setup dialogs. The other dedicated downloads
    // launch from their own cards and have no Home setup to save.
    public IEnumerable<RunnerCard> QuickPlayCards => SetupCards.Where(card =>
        card.Profile?.IsCustom != true && (!card.Definition.Offers(DedicatedRelease)
            || card.Definition.Id is RunnerIds.Darner or RunnerIds.MiniXs));

    public IEnumerable<RunnerCard> SteamCards(IEnumerable<string> addedCustomIds) =>
        SetupCards.Where(card => card.Profile?.IsCustom != true
            || addedCustomIds.Contains(card.RunnerId, StringComparer.OrdinalIgnoreCase));

    // These profiles run via RunnerService. A CNF row only identifies a card in
    // the list and dedicated downloads supply their own executable paths.
    public IEnumerable<RunnerProfile> ExecutableProfiles => ConfiguredProfiles.Where(profile =>
        profile.Definition.Cnf == null && !profile.Definition.Offers(DedicatedRelease));

    // Older versions built Vodka and Bogdy from source. Keep their old directories
    // in the ownership checks even after switching to packaged downloads.
    public IEnumerable<RunnerProfile> ProfilesWithSourceFolders => ConfiguredProfiles.Where(profile =>
        profile.Definition.InstallationMethods.Any(method => method.RequiresBuild())
        || profile.Definition.Id is RunnerIds.Vodka or RunnerIds.Bogdy);

    public RunnerRegistry(IEnumerable<RunnerProfile> profiles)
    {
        var configured = new List<RunnerProfile>();
        var skipped = new List<SkippedProfile>();
        foreach (var profile in profiles)
        {
            if (ProfileIdConflict(profile.Id) is { } reason)
            {
                skipped.Add(new(profile.Id, profile.Name, reason));
                continue;
            }

            configured.Add(profile);
            _profilesById.Add(profile.Definition.Id, profile);
        }
        ConfiguredProfiles = configured.AsReadOnly();
        SkippedProfiles = skipped.AsReadOnly();

        RegisterDedicatedProfiles();

        // Missing profiles in a hand-edited runners.json have no working card.
        // CNF and LMB are independent of that file.
        LaunchGameCards = ListedDefinitions
            .Where(entry => entry.Page == RunnerPage.LaunchGame)
            .Select(entry => FindCard(entry.Id))
            .OfType<RunnerCard>()
            .ToList().AsReadOnly();

        // Action registration follows the installer, independently of the card's page.
        DedicatedProfiles = ListedDefinitions.Where(entry => entry.Offers(DedicatedRelease))
            .Select(entry => FindProfile(entry.Id)).OfType<RunnerProfile>().ToList().AsReadOnly();
        CnfRows = ListedDefinitions.Where(entry => entry.Cnf != null && entry.Page == RunnerPage.OtherRunners)
            .Select(entry => FindProfile(entry.Id)).OfType<RunnerProfile>().ToList().AsReadOnly();
    }

    private void RegisterDedicatedProfiles()
    {
        // Darner comes from runners.json. FoxHound, ReVIctory and MiniXS normally have
        // no row there. Reuse an existing row if present so the card, Quick Play and
        // shortcuts all see the same name and installation status.
        if (FindProfile(RunnerIds.Darner) is { } darner)
            darner.Author = "  by TrustNo1-Coder";

        void AddDefault(RunnerProfile profile) => _profilesById.TryAdd(profile.Definition.Id, profile);

        AddDefault(new RunnerProfile
        {
            Id = RunnerIds.FoxHound, Author = "  by readmet3xt-lab",
            Notes = "Runs standalone. Install downloads the FoxHound zip and unpacks it; Launch Game starts Foxhound.exe, which has its own settings window (press F1 in the game for its settings)."
        });
        AddDefault(new RunnerProfile
        {
            Id = RunnerIds.ReVictory, Author = "  by ReTerryDavis",
            Notes = "Install downloads victory.exe into your Game Folder (set in Settings). Launch Game starts it; Stop Game ends it."
        });
        AddDefault(new RunnerProfile
        {
            Id = RunnerIds.MiniXs, Author = "  by Androtim", IsNew = true,
            Notes = "Runs MiniXS.exe from %LocalAppData%\\minixs. Install downloads a MiniXS release; Play starts the Game Executable from Settings in Series S or Series X mode. Runtime downloads the files it needs."
        });
        foreach (var entry in ListedDefinitions)
        {
            if (entry.Page != RunnerPage.OtherRunners || entry.Cnf is not { } runner) continue;
            var variant = GetCnfVariant(runner);
            AddDefault(new RunnerProfile
            {
                Id = entry.Id,
                IsNew = runner == CnfRunner.Gimzzy,
                Notes = variant.Description
            });
        }
    }

    /// <summary>
    /// List built-in source runners first, then release downloads and finally added custom slots.
    /// Profiles already shown on Launch Game stay out of this list.
    /// </summary>
    public IEnumerable<RunnerProfile> OtherRunnerProfiles(IEnumerable<string> addedCustomIds)
    {
        foreach (var profile in ExecutableProfiles)
            if (profile.Definition.Page == RunnerPage.OtherRunners && !profile.IsCustom)
                yield return profile;
        foreach (var profile in DedicatedProfiles)
            if (profile.Definition.Page == RunnerPage.OtherRunners)
                yield return profile;
        foreach (var row in CnfRows)
            yield return row;
        foreach (var id in addedCustomIds.Distinct(StringComparer.OrdinalIgnoreCase))
            if (FindProfile(id) is { IsCustom: true } custom)
                yield return custom;
    }

    // Discovery recognizes a build even if the player removed its profile. Only
    // configured profiles and the standalone CNF and LMB definitions can be used.
    public static IEnumerable<(string Id, string Exe)> DetectableExecutables =>
        ListedDefinitions.Where(entry => entry.Cnf == null && entry.ExistingInstallation.RelativeExe != null)
            .Select(entry => (entry.Id, entry.ExistingInstallation.RelativeExe!));

    public RunnerDefinition? FindDefinition(string? id)
    {
        var definition = FindBuiltInDefinition(id);
        if (definition == Lmb || definition?.Cnf != null) return definition;
        return FindProfile(id)?.Definition;
    }

    public IEnumerable<RunnerDefinition> ImportTargets => ListedDefinitions.Where(entry =>
        entry.ExistingInstallation.Kind != ExistingInstallationKind.None && FindDefinition(entry.Id) != null);

    public RunnerProfile? FindCnfListRow(CnfRunner runner) =>
        FindProfile(CnfId(runner));

    public string DisplayName(string id) => FindProfile(id)?.DisplayName ?? BuiltInRunners.TitleFor(id);

    public RunnerProfile? FindProfile(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : _profilesById.GetValueOrDefault(id);
}
