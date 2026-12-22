// SPDX-License-Identifier: GPL-2.0-only
namespace AmericasLauncher.Models;

/// <summary>
/// Identifies one card on Launch Game or Other Runners. Most cards wrap a RunnerProfile.
/// CNF cards carry a version instead, and LMB has its own panel. All three expose a runner ID
/// so the console and play time can refer to the same runner across page changes.
/// </summary>
internal sealed record RunnerCard
{
    public RunnerDefinition Definition { get; }

    // Definition.Page places the row in a list. A CNF link shows its profile there,
    // then opens the full panel on Launch Game with the very same definition and ID.
    public RunnerPage Page => Cnf != null ? RunnerPage.LaunchGame : Definition.Page;
    public string RunnerId => Profile?.Id ?? Definition.Id;
    public string Title => Profile?.DisplayName ?? BuiltInRunners.TitleFor(Definition.Id);

    // A runner with its own window still has a profile, play history and launcher logs.
    // Only the embedded console has no log to display on that card.
    public string? EmbeddedLogKey => Definition.Supports(RunnerCapability.ExternalConsole) ? null : RunnerId;

    public RunnerProfile? Profile { get; }

    // Selecting a CNF link in Other Runners only shows its profile. Opening the
    // actual panel selects the version and changes the active CNF folder.
    public CnfRunner? Cnf => Profile == null ? Definition.Cnf : null;
    public bool IsLmb => Definition == RunnerRegistry.Lmb;
    public bool IsLaunchGameProfile => Page == RunnerPage.LaunchGame && Profile != null;

    private RunnerCard(RunnerDefinition definition, RunnerProfile? profile = null)
    {
        Definition = definition;
        Profile = profile;
    }

    public static RunnerCard ForProfile(RunnerProfile profile) => new(profile.Definition, profile);
    public static RunnerCard ForCnf(CnfRunner runner) => new(RunnerRegistry.GetCnfDefinition(runner));

    public static RunnerCard Lmb { get; } = new(RunnerRegistry.Lmb);
}
