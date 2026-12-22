// SPDX-License-Identifier: GPL-2.0-only
using AmericasLauncher.Models;

namespace AmericasLauncher.Services;

/// <summary>
/// Tracks which card one launcher window is showing. Other Runners remembers its selection
/// across page changes. Launch Game normally opens on Vodka, with exceptions in TryResumeLaunchGame.
/// A build or game captures its runner ID when it starts so later card clicks cannot redirect its output.
/// </summary>
internal sealed class RunnerSelectionState
{
    private RunnerPage? _visiblePage;
    private RunnerCard? _launchGameCard;

    public RunnerProfile? OtherRunnersRow { get; private set; }
    public RunnerCard? OtherRunnersCard { get; private set; }
    // Install and configure still need the same CNF folder if the user switches to Home or Settings.
    public CnfRunner LastCnf { get; private set; } = CnfRunner.Original;

    // Home, Settings and an empty Other Runners list have no visible card.
    public RunnerCard? Current => _visiblePage switch
    {
        RunnerPage.LaunchGame => _launchGameCard,
        RunnerPage.OtherRunners => OtherRunnersCard,
        _ => null
    };

    /// <summary>
    /// Refresh the shared panel only when its card changes. Reordering favourites or restoring
    /// a selection in the hidden list must leave the visible console and its input alone.
    /// </summary>
    public event Action? CurrentChanged;

    // Only list restoration can fall back to the first card, e.g. after removing a custom runner.
    public void RestoreOtherRunner(IReadOnlyList<RunnerProfile> profiles, string? preferredId)
    {
        var profile = profiles.FirstOrDefault(candidate => string.Equals(candidate.Id, preferredId, StringComparison.OrdinalIgnoreCase))
            ?? profiles.FirstOrDefault();
        SelectOtherRunner(profile);
    }

    // Updating the list selection from Home or Settings must leave the visible page alone.
    public void SelectOtherRunner(RunnerProfile? profile)
    {
        var card = profile == null ? null : RunnerCard.ForProfile(profile);
        if (card?.Page == RunnerPage.LaunchGame)
            throw new ArgumentException("Expected a profile from Other Runners.", nameof(profile));
        if (OtherRunnersRow == profile) return;

        OtherRunnersRow = profile;
        OtherRunnersCard = card;
        if (_visiblePage == RunnerPage.OtherRunners) NotifyCardChanged();
    }

    public void ShowOtherRunners() => ShowPage(RunnerPage.OtherRunners);
    public void LeaveRunnerPages() => ShowPage(null);

    public void ShowLaunchGameCard(RunnerCard card)
    {
        if (card.Page != RunnerPage.LaunchGame)
            throw new ArgumentException("Expected a card from Launch Game.", nameof(card));
        if (Current == card) return;

        _launchGameCard = card;
        _visiblePage = RunnerPage.LaunchGame;
        NotifyCardChanged();
    }

    /// <summary>
    /// Return to a CNF operation that may be waiting for input, or to the LMB panel left open
    /// when the user switched pages. Return false to let the caller open the default card.
    /// </summary>
    public bool TryResumeLaunchGame(bool cnfHoldsPage)
    {
        if (cnfHoldsPage && RunnerRegistry.GetCnfDefinition(LastCnf).Page == RunnerPage.LaunchGame)
            ShowLaunchGameCard(RunnerCard.ForCnf(LastCnf));
        else if (_launchGameCard is { IsLmb: true }) ShowLaunchGameCard(_launchGameCard);
        else return false;
        return true;
    }

    private void ShowPage(RunnerPage? page)
    {
        var previous = Current;
        _visiblePage = page;
        if (Current != previous) NotifyCardChanged();
    }

    private void NotifyCardChanged()
    {
        // Restoring a favourite in a hidden list must not redirect a CNF operation.
        if (Current?.Cnf is { } runner) LastCnf = runner;
        CurrentChanged?.Invoke();
    }
}
