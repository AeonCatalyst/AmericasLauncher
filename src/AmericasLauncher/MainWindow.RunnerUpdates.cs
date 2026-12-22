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
        if (IsBogdy(profile)) return new(profile.DisplayName, CheckBogdyCardAsync);
        return new(profile.DisplayName, () => CheckRunnerCardAsync(profile));
    }

    private async Task CheckCnfListRowAsync(CnfRunner runner)
    {
        try { await CheckCnfCardAsync(runner); }
        catch (Exception ex) { _runnerLogs.Get(RunnerRegistry.CnfId(runner)).Write("[!!] " + ex.Message); }
    }

    /// <summary>
    /// Checks one CNF installation and caches the release for its card.
    /// Discards the result if the folder, installed tag or platform changed during the request.
    /// Only the active, idle runner receives new download links in the detail panel.
    /// </summary>
    private async Task<UpdateStatus> CheckCnfCardAsync(CnfRunner runner)
    {
        var installedTag = CnfInstalledTag(runner);
        if (!RunnerUpdateCheck.HasKnownTag(installedTag)) return UpdateStatus.NotChecked;

        var folder = CnfFolderFor(runner);
        var platform = CnfPlatformFor(runner);
        var release = await ReadCnfReleaseAsync(runner, platform);

        if (folder != CnfFolderFor(runner) || !CnfFilesPresentIn(folder)) return UpdateStatus.NotChecked;
        if (platform != CnfPlatformFor(runner) || installedTag != CnfInstalledTag(runner)) return UpdateStatus.NotChecked;

        _cnfReleases[runner] = (platform, release.Tag);
        UpdateCnfCard(runner);
        if (_selection.Current?.Cnf == runner && !_cnfBusy && !_cnfRunning)
        {
            (_cnfLatestTag, _cnfLatestUrl, _cnfLatestUpdateUrl) = release;
            _cnfUnreachable = false;
            _cnfNote = null;
            UpdateCnfDetails();
        }

        return CnfIsNewerTag(release.Tag, installedTag) ? UpdateStatus.UpdateAvailable : UpdateStatus.UpToDate;
    }

    /// <summary>Refreshes the LMB badge and compares the installed version with the first release in the list.</summary>
    private async Task<UpdateStatus> CheckLmbCardAsync()
    {
        var releases = await LmbService.ListAsync(ApiHttp);
        RefreshLmbCard();
        return RunnerUpdateCheck.CompareTags(LmbService.InstalledVersion(), releases.FirstOrDefault()?.Version);
    }

    /// <summary>Checks Bogdy against the latest release that has a downloadable package.</summary>
    private async Task<UpdateStatus> CheckBogdyCardAsync()
    {
        var releases = await BogdyPackage.ListAsync();
        return UpdateBogdyCard(releases.FirstOrDefault()?.Tag);
    }

    /// <summary>Compares Bogdy's installed tag with the supplied tag. Keeps the current badge if either tag is unavailable.</summary>
    private UpdateStatus UpdateBogdyCard(string? latestTag)
    {
        var status = RunnerUpdateCheck.CompareTags(BogdyPackage.InstalledTag, latestTag);
        if (status is not (UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable)) return status;
        if (RuntimeBogdyProfile() is not { } profile) return status;

        SyncCardInstallState(profile, RunnerInstalled(profile), status == UpdateStatus.UpdateAvailable, checkedUpstream: true);
        RefreshLaunchGameProfileCard(profile);
        return status;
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

        // Vodka can run a published release even when an older source checkout is still present.
        var usesRelease = RunnerService.UsesRelease(profile);
        var status = usesRelease
            ? await RunnerService.CheckReleaseAsync(profile)
            : await _runners.CheckForUpdateAsync(profile);
        if (status is not (UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable)) return status;
        var needsBuild = !usesRelease && await NeedsRunnerBuildAsync(profile);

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

        // CNF keeps its own release cache and refreshes the matching row in CheckCnfCardAsync.
        if (profile.Definition.Cnf == null && status is (UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable))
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
