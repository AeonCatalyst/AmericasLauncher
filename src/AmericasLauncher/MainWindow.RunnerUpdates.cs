// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

public partial class MainWindow
{
    private async void CheckLaunchGameUpdates_Click(object sender, RoutedEventArgs e) =>
        await LaunchGameUpdates.CheckAsync(InstalledUpdateChecks(LaunchGameCardsInDisplayOrder()));

    private async void CheckOtherRunnerUpdates_Click(object sender, RoutedEventArgs e) =>
        await OtherRunnersUpdates.CheckAsync(InstalledUpdateChecks(_otherRunners.Select(RunnerCard.ForProfile)));

    // Switching pages or starring a runner can reorder the list during a check.
    // Take a snapshot before starting requests so the summary keeps the original order.
    private List<RunnerUpdateCheck> InstalledUpdateChecks(IEnumerable<RunnerCard> cards) =>
        cards.Select(UpdateCheckFor).OfType<RunnerUpdateCheck>().ToList();

    /// <summary>Choose the check for one installed card, independently of the page displaying it.</summary>
    private RunnerUpdateCheck? UpdateCheckFor(RunnerCard card)
    {
        if (card.IsLmb)
            return LmbService.IsInstalled ? new("LMB", CheckLmbCardAsync) : null;

        if (card.Cnf is { } runner)
            return CnfFilesPresentIn(CnfFolderFor(runner))
                ? new(CnfDisplayName(runner), () => CheckCnfCardAsync(runner)) : null;

        if (card.Profile is not { } profile || !RunnerInstalled(profile)) return null;
        if (profile.IsPageRunner) return new(profile.DisplayName, () => CheckPageCardAsync(profile));
        return new(profile.DisplayName, () => CheckRunnerCardAsync(profile));
    }

    /// <summary>
    /// The panel can look up the latest release before installation. Batch checks
    /// only compare known local versions. Neither operation owns the selection.
    /// </summary>
    private async Task<UpdateStatus> CheckCnfCardAsync(CnfRunner runner, bool userInitiated = false)
    {
        if (runner == CnfActive && (_cnfBusy || _cnfRunning)) return UpdateStatus.NotChecked;
        var installedTag = CnfInstalledTag(runner);
        if (!userInitiated && !RunnerUpdateCheck.HasKnownTag(installedTag)) return UpdateStatus.NotChecked;

        bool ShowingRunner() => _selection.Current?.Cnf == runner && !_cnfBusy && !_cnfRunning;
        try
        {
            var check = _cnfReleases.CheckAsync(runner);
            if (userInitiated && ShowingRunner())
            {
                _cnfNote = null;
                _cnfUnreachable = false;
                UpdateCnfDetails();
            }

            var release = await check;
            if (release == null) return UpdateStatus.NotChecked;

            UpdateCnfCard(runner);
            if (ShowingRunner())
            {
                _cnfNote = null;
                _cnfUnreachable = false;
            }
            return release.CompareWith(installedTag);
        }
        catch (Exception ex)
        {
            if (userInitiated && ShowingRunner()) ShowCnfCheckError(runner, ex);
            else _runnerLogs.Get(RunnerRegistry.CnfId(runner)).Write("[!!] " + ex.Message);
            return UpdateStatus.Unknown;
        }
        finally
        {
            if (ShowingRunner()) UpdateCnfDetails();
        }
    }

    /// <summary>Refreshes the LMB badge and compares the installed version with the first release in the list.</summary>
    private async Task<UpdateStatus> CheckLmbCardAsync()
    {
        var releases = await LmbService.ListAsync(ApiHttp);
        RefreshLmbCard();
        return RunnerUpdateCheck.CompareTags(LmbService.InstalledVersion(), releases.FirstOrDefault()?.Version);
    }

    private void UpdateBogdyCard(RunnerService.BogdyUpdate update)
    {
        if (RuntimeBogdyProfile() is not { } profile) return;
        var hasUpdate = update.Status == UpdateStatus.UpdateAvailable;
        var compared = update.Status is UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable;
        SyncCardInstallState(profile, update.Installed, hasUpdate, checkedUpstream: compared);
        RefreshLaunchGameProfileCard(profile);
        if (SelectedProfile != profile || _launchCts != null) return;

        VersionText.Text = update.Installed && update.InstalledTag != null ? $"Release: {update.InstalledTag}" : "";
        if (!update.Installed) SetStatus("Not installed", "Text.StatusIdle");
        else if (compared) ShowRunnerUpdateStatus(hasUpdate, needsBuild: false);
    }

    /// <summary>
    /// Checks a source or release installation and updates its card.
    /// The badge also shows a pending local build. The returned status counts only upstream updates.
    /// </summary>
    private async Task<UpdateStatus> CheckRunnerCardAsync(RunnerProfile profile)
    {
        var url = profile.GitUrl;
        var exe = RunnerService.ExePath(profile);
        var lastWrite = File.GetLastWriteTimeUtc(exe);

        // A Vodka release or Bogdy package can coexist with an old checkout.
        // Only a runner launched from source can have a pending build.
        var method = RunnerService.InstallationMethodForUpdate(profile);
        var status = await _runners.CheckForUpdateAsync(profile);
        if (status is not (UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable)) return status;
        var needsBuild = method.RequiresBuild() && await NeedsRunnerBuildAsync(profile);

        // Discard a result for a repository or executable replaced during the check.
        if (profile.GitUrl != url || RunnerService.ExePath(profile) != exe) return UpdateStatus.NotChecked;
        if (!RunnerInstalled(profile) || File.GetLastWriteTimeUtc(exe) != lastWrite) return UpdateStatus.NotChecked;

        var hasUpdate = status == UpdateStatus.UpdateAvailable;
        SyncCardInstallState(profile, installed: true, updateAvailable: hasUpdate || needsBuild, checkedUpstream: true);
        RefreshLaunchGameProfileCard(profile);
        if (SelectedProfile == profile && _launchCts == null && !Progress.IsIndeterminate)
            ShowRunnerUpdateStatus(hasUpdate, needsBuild);

        return status;
    }

    /// <summary>Checks whether the downloaded source revision differs from the one used for the installed build.</summary>
    private async Task<bool> NeedsRunnerBuildAsync(RunnerProfile profile)
    {
        if (profile.UsesSourceChannels) return HasUnbuiltChannelChanges(profile);
        var built = BuiltVersion(profile);
        if (built == null) return false;

        var source = await _runners.GetSourceVersionAsync(profile);
        return source != "" && !string.Equals(source, built, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Shows the selected runner's status, giving an upstream update priority over a pending local build.</summary>
    private void ShowRunnerUpdateStatus(bool hasUpdate, bool needsBuild)
    {
        if (hasUpdate) SetStatus("New update available", "Status.WarningVivid");
        else if (needsBuild) SetStatus("Source newer than build", "Status.WarningVivid");
        else SetStatus("Up to date", "Status.SuccessVivid");
    }

    /// <summary>Applies a release check only if the installed executable path and tag still match the original request.</summary>
    private async Task<UpdateStatus> CheckPageCardAsync(RunnerProfile profile)
    {
        var files = PageRunnerFiles(profile);
        if (!RunnerUpdateCheck.HasKnownTag(files.Tag)) return UpdateStatus.NotChecked;

        var status = await GetPageRunnerActions(profile).CheckInstalledVersionAsync(files.Tag);
        if (!RunnerInstalled(profile) || files != PageRunnerFiles(profile)) return UpdateStatus.NotChecked;

        if (status is UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable)
            SetPageUpdate(profile, status == UpdateStatus.UpdateAvailable);

        return status;
    }

    /// <summary>
    /// Looks for a newer MiniXS release on the installed channel.
    /// Returns <see cref="UpdateStatus.Unknown"/> if the channel changes or the feed has no eligible release.
    /// </summary>
    private static async Task<UpdateStatus> CheckMiniXsChannelAsync(string installedTag)
    {
        var channel = MiniXsService.LoadState().Channel;
        var releases = await MiniXsService.GetReleasesAsync().WaitAsync(TimeSpan.FromSeconds(25));
        if (channel != MiniXsService.LoadState().Channel) return UpdateStatus.Unknown;
        if (releases.Count == 0) return UpdateStatus.Unknown;
        if (channel == "stable" && releases.All(r => r.PreRelease)) return UpdateStatus.Unknown;

        var update = MiniXsService.FindUpdate(releases, installedTag, channel);
        return update == null ? UpdateStatus.UpToDate : UpdateStatus.UpdateAvailable;
    }
}
