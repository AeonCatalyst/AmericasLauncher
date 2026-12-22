// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Models;

/// <summary>
/// Identifies one card on Launch Game or Other Runners. Most cards wrap a RunnerProfile.
/// CNF cards carry a version instead, and LMB has its own panel. All three expose a RunnerId
/// so the console and play time can refer to the same runner across page changes.
/// </summary>
internal sealed record RunnerCard
{
    public RunnerDefinition Definition { get; }
    public RunnerPage Page => Definition.Page;
    public string RunnerId => Profile?.Id ?? Definition.Id.Value;
    public string FavoriteId { get; }

    // A runner with its own window still has a profile, play history and launcher logs.
    // Only the embedded console has no log to display on that card.
    public string? EmbeddedLogKey => Definition.Supports(RunnerCapability.ExternalConsole) ? null
        : Definition.Cnf is { } runner ? CnfId(runner) : RunnerId;

    public RunnerProfile? Profile { get; }
    // Selecting a CNF link in Other Runners only shows its profile. Opening the
    // actual panel selects the version and changes the active CNF folder.
    public CnfRunner? Cnf => Profile == null ? Definition.Cnf : null;
    public bool IsLmb => Definition == RunnerRegistry.Lmb;
    public bool IsLaunchGameProfile => Page == RunnerPage.LaunchGame && Profile != null;

    private RunnerCard(RunnerDefinition definition, RunnerProfile? profile = null, string? favoriteId = null)
    {
        Definition = definition;
        Profile = profile;
        FavoriteId = favoriteId ?? RunnerId;
    }

    public static RunnerCard ForProfile(RunnerProfile profile) => new(profile.Definition, profile);
    public static string CnfId(CnfRunner runner) => RunnerRegistry.GetCnfDefinition(runner).Id.Value;
    public static CnfRunner? CnfFromId(string? id) => RunnerRegistry.FindBuiltInDefinition(id)?.Cnf;
    public static RunnerCard ForCnf(CnfRunner runner) => new(RunnerRegistry.GetCnfDefinition(runner));

    // Existing configs store the LMB star under "cnf:lmb", but use "lmb" for Quick Play and logs.
    public static RunnerCard Lmb { get; } = new(RunnerRegistry.Lmb, favoriteId: "cnf:lmb");
}
