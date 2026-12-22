// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// Launch Game and Other Runners have separate card lists but share the detail area on the right.
// Sidebar clicks, Home shortcuts and Quick Play all update the same selection. Its CurrentChanged
// event calls UpdateRunnerView so the banner, actions and console follow the same card.
public partial class MainWindow
{
    private readonly RunnerSelectionState _selection = new();
    private string? _revealedRunnerId;

    // CNF and LMB have cards without profiles. Use _selection.Current when an action also applies to them.
    private RunnerProfile? SelectedProfile => _selection.Current?.Profile;

    private void SyncRunnerNavigation()
    {
        if (OtherRunnersNavButton.IsChecked == true)
        {
            // The previously selected row can be another CNF version while a
            // Launch Game installation still owns the shared panel.
            if (_selection.OtherRunnersRow is { } row && !CanSelectOtherRunner(row))
            {
                RestoreOtherRunner(null);
                OtherRunnersBox.SelectedItem = _selection.OtherRunnersRow;
            }
            _selection.ShowOtherRunners();
            SyncPageRunnerStates();
        }
        else if (LaunchGameNavButton.IsChecked == true) OpenLaunchGamePage();
        else _selection.LeaveRunnerPages();
    }

    private void OpenLaunchGamePage()
    {
        // Setting LaunchGameNavButton.IsChecked runs this handler synchronously. A shortcut may
        // already have selected its target, such as Vodka-RDNA. Opening Vodka here would replace it.
        if (_selection.Current?.Page == RunnerPage.LaunchGame) return;

        if (_selection.TryResumeLaunchGame(CnfHoldsPage)) return;
        if (RuntimeVodkaProfile() is { } vodka) _selection.ShowLaunchGameCard(RunnerCard.ForProfile(vodka));
        else if (!OpenCnfCard(CnfRunner.Community)) OpenCnfCard(CnfActive);
    }

    private void OpenLaunchGameCard(RunnerCard card)
    {
        _selection.ShowLaunchGameCard(card);
        LaunchGameNavButton.IsChecked = true;
    }

    /// <summary>
    /// Quick Play and --play use the buttons on the selected profile. If the requested profile
    /// is missing or the page is busy, return false so the caller cannot act on a different card.
    /// </summary>
    private bool TryShowRunnerProfile(RunnerProfile profile)
    {
        var card = RunnerCard.ForProfile(profile);
        if (card.Page == RunnerPage.LaunchGame)
        {
            if (_cnfBusy || _cnfRunning || _vodkaMoving || !HideLmbPanel()) return false;
            OpenLaunchGameCard(card);
        }
        else
        {
            var item = _otherRunners.FirstOrDefault(candidate => SameId(candidate.Id, profile.Id));
            if (item == null || !CanSelectOtherRunner(item)) return false;
            SelectOtherRunner(item);
            OtherRunnersNavButton.IsChecked = true;
        }
        return SameId(_selection.Current?.RunnerId, profile.Id);
    }

    // Home links open the runner's card and trigger its usual checks. Quick Play starts a game.
    private void HomeRunnerChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string runnerId }) return;
        // CNF can block a card change while waiting for input in its console.
        // The pending prompt can belong to a card on either runner page.
        if (CnfHoldsPage) OpenCnfCard(CnfActive);
        if (_runnerRegistry.FindCard(runnerId) is { } card) OpenRunnerCard(card);
    }

    private void OpenRunnerCard(RunnerCard card)
    {
        if (card.IsLmb) SelectLmbRunner();
        else if (card.Cnf is { } cnf) CnfSelectRunner(cnf);
        else if (card.Profile is { } profile)
        {
            if (card.Page == RunnerPage.LaunchGame) OpenLaunchGameProfile(card);
            else TryShowRunnerProfile(profile);
        }
    }

    private void UpdateRunnerView()
    {
        ++_refreshCounter; // Ignore results still in flight for the previous card.
        if (_selection.Current is not { } card)
        {
            RunnerView.Visibility = Visibility.Collapsed;
            RunnerConsole.BindLog(null);
            return;
        }

        var isLaunchGame = card.Page == RunnerPage.LaunchGame;
        OtherRunnersLibrary.Visibility = isLaunchGame ? Visibility.Collapsed : Visibility.Visible;
        LaunchGameLibrary.Visibility = isLaunchGame ? Visibility.Visible : Visibility.Collapsed;
        // The Actions panels share a grid cell. Only the visible list may receive a click.
        OtherRunnersUpdates.Visibility = OtherRunnersLibrary.Visibility;
        LaunchGameUpdates.Visibility = LaunchGameLibrary.Visibility;
        LaunchBannerText.DataContext = card.Profile;

        ShowRunnerActions(card);
        BindRunnerConsole(card);
        RunnerView.Visibility = Visibility.Visible;

        // For CNF, UpdateCnfState supplies the release check result when it refreshes the cards.
        // Vodka-family cards and LMB need their selection highlight updated here instead.
        if (isLaunchGame && card.Cnf == null) UpdateCnfCards();
        if (card.Cnf is { } runner) ShowCnfDetails(runner);
        else if (card.Profile is { } profile) ShowProfileDetails(profile);
    }

    private void ShowProfileDetails(RunnerProfile profile)
    {
        if (_revealedRunnerId != profile.Id)
        {
            _revealedRunnerId = profile.Id;
            RevealBannerText(LaunchBannerText);
        }

        if (profile.Definition.Page == RunnerPage.LaunchGame)
        {
            LaunchSummary.ScrollToTop();
            UpdateVodkaFirstLaunchText(profile);
        }
        UpdateRunnerLegendAndButtons(profile);
        _ = RefreshVersionAsync();
    }

    // The card determines which actions are available. A profile still uses the
    // standard action bar when its process owns a separate window for output.
    private void ShowRunnerActions(RunnerCard card)
    {
        LaunchSummary.Visibility = card.Profile != null ? Visibility.Visible : Visibility.Collapsed;
        Progress.Visibility = LaunchSummary.Visibility;
        CnfSummary.Visibility = card.Cnf != null ? Visibility.Visible : Visibility.Collapsed;
        CnfLmbHost.Visibility = card.IsLmb ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void RevealBannerText(FrameworkElement text)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var shift = new TranslateTransform(0, 10);
        text.RenderTransform = shift;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(220);
        text.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, time) { EasingFunction = ease });
    }

    private void RunnerDetails_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Reserve room for the input and two log lines even with the first-launch notice.
        var maxHeight = Math.Max(0, e.NewSize.Height - 116);
        LaunchSummary.MaxHeight = maxHeight;
        CnfSummary.MaxHeight = maxHeight;
        CnfLmbHost.MaxHeight = maxHeight;
    }
}
