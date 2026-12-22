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

    public RunnerPage Page => Definition.Page;
    public string RunnerId => Profile?.Id ?? Definition.Id;
    public string Title => Profile?.DisplayName ?? BuiltInRunners.TitleFor(Definition.Id);

    // A runner with its own window still has a profile, play history and launcher logs.
    // Only the embedded console has no log to display on that card.
    public string? EmbeddedLogKey => Definition.Supports(RunnerCapability.ExternalConsole) ? null : RunnerId;

    public RunnerProfile? Profile { get; }

    public CnfRunner? Cnf => Definition.Cnf;
    public bool IsLmb => Definition == RunnerRegistry.Lmb;
    public bool IsLaunchGameProfile => Page == RunnerPage.LaunchGame && Profile != null;

    public bool AcceptsConsoleArgument => Cnf is { } variant ? variant != CnfRunner.Gimzzy
        : IsLmb || Definition.Supports(RunnerCapability.ConsoleArgument);

    private RunnerCard(RunnerDefinition definition, RunnerProfile? profile = null)
    {
        Definition = definition;
        Profile = profile;
    }

    // Original CNF and Gimzzy have list rows in Other Runners. Selecting a row
    // opens the same CNF panel as Quick Play, with no generic profile actions.
    public static RunnerCard ForProfile(RunnerProfile profile) =>
        profile.Definition.Cnf is { } runner ? ForCnf(runner) : new(profile.Definition, profile);
    public static RunnerCard ForCnf(CnfRunner runner) => new(RunnerRegistry.GetCnfDefinition(runner));

    public static RunnerCard Lmb { get; } = new(RunnerRegistry.Lmb);
}
