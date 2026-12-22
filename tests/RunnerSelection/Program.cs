// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Models;
using AmericasLauncher.Services;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Reject(Action action)
{
    try { action(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException("Accepted an invalid card.");
}

static RunnerProfile Profile(string id) => new() { Id = id };

static void CheckCards()
{
    foreach (var id in new[] { "darner", "revictory", "foxhound", "minixs", "custom1", "sandbar" })
    {
        var card = RunnerCard.ForProfile(Profile(id));
        Check(card.Page == RunnerPage.OtherRunners && card.RunnerId == id, id);
    }
    foreach (var id in new[] { "vodka", "vodka-rdna", "victory-bogdy", "kovak" })
    {
        var profile = Profile(id);
        var card = RunnerCard.ForProfile(profile);
        Check(card.Page == RunnerPage.LaunchGame && card.IsLaunchGameProfile, $"Wrong page for {id}.");
        Check(card.Profile == profile && card.RunnerId == id, $"Wrong profile for {id}.");
    }
    foreach (var runner in Enum.GetValues<CnfRunner>())
    {
        var card = RunnerCard.ForCnf(runner);
        Check(RunnerCard.CnfFromId(card.RunnerId) == runner, "CNF key did not round-trip.");
        Check(card.Cnf == runner && card.Profile == null && !card.IsLmb, runner.ToString());
        Check(card.RunnerId == "cnf:" + runner.ToString().ToLowerInvariant(), "Unexpected CNF key.");
    }
    Check(RunnerCard.CnfFromId("vodka") == null, "A profile was parsed as a CNF runner.");
    Check(RunnerCard.Lmb.IsLmb && RunnerCard.Lmb.RunnerId == "lmb", "Unexpected LMB key.");
}

static void CheckRegistry()
{
    var darner = Profile("darner");
    var custom = Profile("custom2");
    var userProfile = Profile("hand-edited");
    var registry = new RunnerRegistry([darner, custom, userProfile]);
    Check(registry.FindProfile("DARNER") == darner && registry.FindProfile("unknown") == null, "Incorrect ID lookup.");
    Check(registry.DedicatedProfiles.Select(p => p.Id).SequenceEqual(["darner", "foxhound", "revictory", "minixs", "cnf-original", "cnf-gimzzy"]),
        "Dedicated cards are missing or out of order.");
    foreach (var p in registry.DedicatedProfiles)
        Check(p.IsPageRunner && registry.FindProfile(p.Definition.Id) == p, "Two instances of " + p.Id);

    foreach (var runner in new[] { CnfRunner.Original, CnfRunner.Gimzzy })
    {
        var row = registry.FindCnfListRow(runner) ?? throw new Exception("Missing CNF row.");
        var card = RunnerCard.ForProfile(row);
        Check(card.Page == RunnerPage.OtherRunners && card.Cnf == null && row.Definition.Cnf == runner,
            "Selecting a CNF row should not open its panel.");
        Check(card.EmbeddedLogKey == RunnerCard.CnfId(runner) && registry.FindCard(row.Id)?.Cnf == runner,
            "The CNF row and its shortcut must use the same runner and log.");
    }
    Check(registry.FindCnfListRow(CnfRunner.Amd) == null, "AMD already has a card on Launch Game.");

    custom.Name = "Edited name";
    Check(registry.FindProfile("CUSTOM2")?.Name == custom.Name, "The registry copied a mutable custom profile.");
    Check(custom.Definition.InstallationMethods.SequenceEqual([InstallationKind.GitSource, InstallationKind.GitHubRelease]),
        "A custom runner needs both source and release actions.");
    Check(userProfile.Definition.InstallationMethods.SequenceEqual([InstallationKind.GitSource]),
        "An unknown runners.json profile lost its Git workflow.");
    Check(!RunnerRegistry.IsProfileId("CNF:original") && !RunnerRegistry.IsProfileId("LMB"),
        "Reserved cards can be shadowed by a profile.");
    var registryWithReservedIds = new RunnerRegistry([Profile("lmb"), Profile("cnf:amd"), Profile("amd")]);
    Check(registryWithReservedIds.ConfiguredProfiles.Count == 1 &&
        registryWithReservedIds.FindCard("amd")?.Profile?.Id == "amd" &&
        registryWithReservedIds.FindCardByHomeTag("amd")?.Cnf == CnfRunner.Amd, "Home tags and saved profile IDs collided.");
    Check(RunnerRegistry.FindBuiltInDefinition("cnf:amd") == RunnerCard.ForCnf(CnfRunner.Amd).Definition,
        "Registry and CNF card disagree.");
    Check(RunnerCard.Lmb.Definition.DefaultInstallationMethod == InstallationKind.LmbPackage, "LMB lost its own installer.");
    var secondRegistry = new RunnerRegistry([]);
    Check(secondRegistry.FindProfile(RunnerId.MiniXs) != registry.FindProfile(RunnerId.MiniXs), "Mutable page profiles leaked between windows.");

    Check(registry.FindCard("lmb") == RunnerCard.Lmb && registry.FindCard("custom2")?.Profile == custom,
        "Quick Play lost a runner without a built-in profile.");
    Check(registry.FindCardByHomeTag("amd")?.Cnf == CnfRunner.Amd &&
        registry.FindCardByHomeTag("minixs")?.Profile == registry.FindProfile(RunnerId.MiniXs),
        "Welcome setup and Home use different runner mappings.");
    Check(registry.FindCard("removed") == null, "Unknown Quick Play ID silently chose a different card.");
    foreach (var cnf in Enum.GetValues<CnfRunner>())
    {
        var id = RunnerCard.CnfId(cnf);
        Check(registry.FindCard(id)?.Cnf == cnf && RunnerRegistry.ParseCnfShortcut(RunnerRegistry.CnfShortcutId(cnf)) == cnf,
            "Saved choice and shortcut disagree for " + cnf);
    }
    Check(RunnerRegistry.ParseCnfShortcut("larp-amd") == CnfRunner.Amd &&
        RunnerRegistry.ParseCnfShortcut("original-cnf") == CnfRunner.Original, "Legacy aliases stopped working.");

    var legacyProfile = Profile("nvidia");
    _ = legacyProfile.Definition;
    legacyProfile.Id = "darner";
    Check(legacyProfile.IsPageRunner && legacyProfile.Definition.Id == RunnerId.Darner, "ID migration retained a stale definition.");
    Reject(() => new RunnerDefinition(RunnerId.Vodka, RunnerPage.LaunchGame, []));
    Reject(() => new RunnerDefinition(RunnerId.Vodka, RunnerPage.LaunchGame,
        [InstallationKind.GitSource, InstallationKind.GitSource]));
}

static void CheckRunnerLists()
{
    var registry = new RunnerRegistry(new[]
    {
        "custom", "custom2", "custom3", "darner", "sandbar", "victory-bogdy", "vodka", "vodka-rdna", "kovak", "hand-edited"
    }.Select(Profile));

    var launch = registry.LaunchGameCards;
    // A stale or duplicated ID in the added slots must not enqueue another check.
    var other = registry.OtherRunnerProfiles(["custom3", "custom", "CUSTOM3", "vodka", "missing"])
        .Select(RunnerCard.ForProfile).ToList();
    Check(launch.Select(card => card.RunnerId).SequenceEqual(
        ["vodka", "vodka-rdna", "cnf:community", "cnf:amd", "victory-bogdy", "lmb"]),
        "Launch Game includes a hidden runner or lost its default order.");
    Check(other.Select(card => card.RunnerId).SequenceEqual(
        ["sandbar", "hand-edited", "darner", "foxhound", "revictory", "minixs", "cnf-original", "cnf-gimzzy", "custom3", "custom"]),
        "Other Runners lost a profile, included an unused slot or changed the order of the added slots.");

    // A CNF link opens its panel on Launch Game. Only the list that displays the
    // row may include that installation in Check for all updates.
    foreach (var runner in Enum.GetValues<CnfRunner>())
    {
        var row = launch.Concat(other).Single(card => card.Definition.Cnf == runner);
        var panel = registry.FindCard(row.RunnerId);
        Check(panel?.Cnf == runner && panel.Page == RunnerPage.LaunchGame, "Incorrect CNF panel for " + runner);
        Check(row.Page == RunnerPage.LaunchGame ? row == panel : row.Profile == registry.FindCnfListRow(runner),
            "Wrong list for " + runner);
        Check(RunnerRegistry.ParseCnfShortcut(RunnerRegistry.CnfShortcutId(runner).ToUpperInvariant()) == runner,
            "The shortcut depends on case or list placement for " + runner);
    }

    Check(launch.Select(card => card.FavoriteId).SequenceEqual(
        ["vodka", "vodka-rdna", "cnf:community", "cnf:amd", "victory-bogdy", "cnf:lmb"]),
        "Launch Game lost saved favourites.");
    Check(other.All(card => card.FavoriteId == card.RunnerId), "Other Runners lost saved favourites.");
    Check(registry.FindCard("kovak")?.IsLaunchGameProfile == true, "A legacy shortcut lost its detail panel.");
    Check(registry.OtherRunnerProfiles([]).All(profile => !profile.IsCustom), "Removed slots stayed in the list.");
    var minimal = new RunnerRegistry([]);
    Check(minimal.LaunchGameCards.Select(card => card.RunnerId).SequenceEqual(["cnf:community", "cnf:amd", "lmb"]),
        "A missing profile caused an extra check or hid a standalone card.");
}

static void CheckInstallMethods()
{
    var vodka = Profile("vodka");
    var vodkaRdna = Profile("vodka-rdna");
    var bogdy = Profile("victory-bogdy");
    Check(vodka.Definition.DefaultInstallationMethod == InstallationKind.GitHubRelease && !vodka.UsesSourceChannels,
        "Vodka still uses a source channel.");
    Check(vodkaRdna.UsesSourceChannels && vodkaRdna.Definition.DefaultInstallationMethod.RequiresBuild(), "RDNA lost its build step.");
    Check(bogdy.Definition.DefaultInstallationMethod == InstallationKind.BogdyPackage, "Bogdy bypassed its package installer.");
    Check(vodka.Supports(RunnerCapability.ProPreset) && !vodkaRdna.Supports(RunnerCapability.ProPreset),
        "The three-way console switch must be specific to Vodka.");
    Check(!vodka.Supports(RunnerCapability.ShaderReplacement) && vodkaRdna.Supports(RunnerCapability.ShaderReplacement),
        "Wrong shader replacement action.");
    Check(bogdy.Supports(RunnerCapability.ConsolePicker) && !bogdy.Supports(RunnerCapability.ConsoleArgument),
        "Bogdy's picture mode must not enable --console in shortcuts.");
    Check(vodkaRdna.Supports(RunnerCapability.ConsoleArgument) && vodkaRdna.Supports(RunnerCapability.FirstInstallPresets),
        "RDNA lost its shortcut console or its first-install presets.");
    var kovak = Profile("kovak");
    Check(kovak.Supports(RunnerCapability.VodkaBuildTools) && !kovak.Supports(RunnerCapability.FirstInstallPresets),
        "Sharing build tools must not open another runner's first-install dialog.");
    Check(kovak.Definition.EnvironmentPrefix == "KOVAK_" && vodkaRdna.Definition.EnvironmentPrefix == "LARP_",
        "Incorrect launch option prefix.");
    foreach (var method in Enum.GetValues<InstallationKind>())
        Check(method.RequiresBuild() == (method is InstallationKind.GitSource or InstallationKind.ChannelSource),
            "Wrong Build availability for " + method);
}

static void CheckConsoleSelection()
{
    var state = new RunnerSelectionState();
    var foxHound = Profile("foxhound");
    var darner = Profile("darner");
    state.RestoreOtherRunner([foxHound, darner], foxHound.Id);
    state.ShowOtherRunners();
    Check(state.Current?.Profile == foxHound && state.Current.RunnerId == foxHound.Id && state.Current.EmbeddedLogKey == null,
        "An external console must leave the selected profile intact.");
    state.SelectOtherRunner(darner);
    Check(state.Current?.EmbeddedLogKey == darner.Id, "The next profile did not recover its embedded console.");
    state.ShowLaunchGameCard(RunnerCard.Lmb);
    Check(state.Current?.EmbeddedLogKey == "lmb", "LMB has a console without a profile.");
    state.ShowLaunchGameCard(RunnerCard.ForCnf(CnfRunner.Amd));
    Check(state.Current?.EmbeddedLogKey == "cnf:amd", "CNF lost its version-specific console.");
}

static void CheckNavigation()
{
    var darner = Profile("darner");
    var custom = Profile("custom1");
    var state = new RunnerSelectionState();
    var seen = new List<string?>();
    state.CurrentChanged += () => seen.Add(state.Current?.RunnerId);

    state.RestoreOtherRunner([custom, darner], "DARNER");
    Check(state.Current == null && state.OtherRunnersCard?.Profile == darner, "Startup activated a hidden card.");
    state.ShowOtherRunners();
    state.ShowOtherRunners();   // Re-entering the same page must not notify observers twice.
    state.RestoreOtherRunner([darner, custom], "darner");
    state.SelectOtherRunner(custom);

    state.ShowLaunchGameCard(RunnerCard.ForProfile(Profile("vodka-rdna")));
    var buildOwner = state.Current;
    state.ShowLaunchGameCard(RunnerCard.ForProfile(Profile("vodka")));
    state.ShowLaunchGameCard(RunnerCard.ForProfile(Profile("victory-bogdy")));
    Check(buildOwner?.RunnerId == "vodka-rdna", "Changing cards changed the captured operation owner.");
    Check(state.OtherRunnersCard?.Profile == custom, "Launch Game replaced the Other Runners selection.");

    state.RestoreOtherRunner([darner], "custom1");
    Check(state.Current?.RunnerId == "victory-bogdy", "Rebuilding Other Runners replaced the visible card.");
    state.ShowOtherRunners();
    Check(state.Current?.Profile == darner, "Removed custom runner was restored.");
    state.LeaveRunnerPages();
    state.LeaveRunnerPages();
    Check(!state.TryResumeLaunchGame(false), "A regular profile overrode the default Launch Game card.");
    Check(seen.SequenceEqual(["darner", "custom1", "vodka-rdna", "vodka", "victory-bogdy", "darner", null]),
        "Unexpected transitions: " + string.Join(", ", seen));
}

static void CheckResume()
{
    var state = new RunnerSelectionState();
    state.ShowLaunchGameCard(RunnerCard.ForCnf(CnfRunner.Amd));
    state.LeaveRunnerPages();
    Check(state.TryResumeLaunchGame(true) && state.Current?.Cnf == CnfRunner.Amd, "Lost a pending CNF prompt.");
    state.ShowLaunchGameCard(RunnerCard.Lmb);
    state.ShowOtherRunners();
    Check(state.Current == null, "Empty Other Runners list showed a card from Launch Game.");
    state.RestoreOtherRunner([Profile("minixs")], "vodka");
    Check(state.Current?.RunnerId == "minixs", "Legacy Vodka ID prevented Other Runners from loading.");
    Check(state.TryResumeLaunchGame(false) && state.Current == RunnerCard.Lmb, "Lost the LMB panel.");
    Check(state.LastCnf == CnfRunner.Amd, "LMB changed the previous CNF version.");
    var other = new RunnerSelectionState();
    Check(other.Current == null && other.LastCnf == CnfRunner.Original, "State leaked between windows.");
}

static void CheckInvalidSelection()
{
    var state = new RunnerSelectionState();
    state.ShowLaunchGameCard(RunnerCard.Lmb);
    foreach (var id in new[] { "", " ", RunnerProfile.AddCustomItemId, "cnf:community", "lmb", "vodka" })
        Reject(() => state.SelectOtherRunner(Profile(id)));
    Reject(() => state.ShowLaunchGameCard(RunnerCard.ForProfile(Profile("darner"))));
    Reject(() => RunnerCard.ForCnf((CnfRunner)999));
    Check(state.Current == RunnerCard.Lmb && state.OtherRunnersCard == null, "Rejected card changed the selection.");
}

CheckCards();
CheckRegistry();
CheckRunnerLists();
CheckInstallMethods();
CheckConsoleSelection();
CheckNavigation();
CheckResume();
CheckInvalidSelection();
Console.WriteLine("Runner selection checks passed.");
