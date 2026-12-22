// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// Other Runners builds its list from profiles, including custom slots the user has added.
// Both pages use the same registry and the detail panel in MainWindow.RunnerView.cs.
public partial class MainWindow
{
    private void ShowSkippedRunnerProfiles(object sender, RoutedEventArgs e)
    {
        Loaded -= ShowSkippedRunnerProfiles;
        var problems = _runnerRegistry.SkippedProfiles.Select(profile =>
        {
            var name = string.IsNullOrWhiteSpace(profile.Name) ? "" : $" ({profile.Name})";
            return $"• {profile.Id}{name} — {Localizer.T(profile.Reason)}";
        });
        var message = Localizer.T("The launcher skipped these profiles because their IDs are reserved.")
            + "\n\n" + string.Join("\n", problems)
            + "\n\n" + Localizer.T("Give each profile a unique ID in the file below, then restart the launcher.")
            + "\n" + ConfigService.RunnerListPath;
        LocBox.Show(this, message, "Reserved runner IDs", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // Display order, excluding the "Add Custom Runner" placeholder.
    private readonly List<RunnerProfile> _otherRunners = new();
    private bool _rebuildingOtherRunnersList;

    /// <summary>The last entry of the list. It is not a runner and is never selected.</summary>
    private readonly RunnerProfile _addCustomItem = new() { Id = RunnerProfile.AddCustomItemId, Name = "Add Custom Runner" };

    private static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Existing users keep their Custom Runners: a slot with a URL or a name counts as added.</summary>
    private void MigrateAddedCustomRunners()
    {
        var before = string.Join(",", _config.AddedCustomRunners);
        var added = _config.AddedCustomRunners.Where(RunnerIds.IsCustomSlot).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var migrateNames = added.Count == 0;
        foreach (var id in RunnerIds.CustomSlots)
        {
            if (added.Any(slot => SameId(slot, id))) continue;
            var named = migrateNames && _config.CustomRunnerNames.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n);
            if (!string.IsNullOrWhiteSpace(CustomUrl(id)) || named) added.Add(id);
        }
        _config.AddedCustomRunners = added;
        if (before != string.Join(",", added)) _configService.Save(_config);
    }

    /// <summary>
    /// Put favourites first, preserving the original order in each group. Keep Add Custom Runner
    /// last while a slot is free. Only real runners participate in selection and launch actions.
    /// At startup and after a star click the first row becomes the selection. Adding a custom
    /// runner can instead request a specific row. Callers save the resulting selection.
    /// </summary>
    private void RebuildOtherRunnersList(string? preferredId = null, bool selectFirst = false)
    {
        if (!selectFirst) preferredId ??= _selection.OtherRunnersCard?.RunnerId ?? _config.SelectedRunnerId;

        var runners = _runnerRegistry.OtherRunnerProfiles(_config.AddedCustomRunners).ToList();
        foreach (var runner in runners)
            runner.IsFavorite = IsRunnerFavorite(runner.Id);

        _otherRunners.Clear();
        _otherRunners.AddRange(runners.OrderByDescending(runner => runner.IsFavorite));
        var items = new List<RunnerProfile>(_otherRunners);
        if (_config.AddedCustomRunners.Count < RunnerIds.CustomSlots.Count) items.Add(_addCustomItem);
        ForgetSeenRunnerTags(items);

        // Replacing ItemsSource raises SelectionChanged with an empty selection first.
        _rebuildingOtherRunnersList = true;
        try
        {
            OtherRunnersBox.ItemsSource = items;
            RestoreOtherRunner(preferredId);
            OtherRunnersBox.SelectedItem = _selection.OtherRunnersRow;
        }
        finally { _rebuildingOtherRunnersList = false; }

        UpdateCustomRunnerBlocks();
        SyncPageRunnerStates();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Localizer.Apply(OtherRunnersBox));   // the new cards' tooltips and label
    }

    // Clicking Add Custom Runner can briefly select the placeholder. Restore the previous card
    // until the add button has created a real profile for the settings dialog.
    private void OtherRunnersSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rebuildingOtherRunnersList) return;
        if (OtherRunnersBox.SelectedItem is RunnerProfile { IsAddItem: false } profile)
        {
            SelectOtherRunner(profile);
            return;
        }
        OtherRunnersBox.SelectedItem = _selection.OtherRunnersRow;
    }

    // Both lists share the CNF controls. During install or configure only the
    // owning version can use them, including after a favourite reorders the list.
    private bool CanSelectOtherRunner(RunnerProfile profile) =>
        profile.Definition.Cnf is not { } runner || !CnfHoldsPage || runner == CnfActive;

    private void RestoreOtherRunner(string? preferredId)
    {
        var choices = CnfHoldsPage ? _otherRunners.Where(CanSelectOtherRunner).ToList() : _otherRunners;
        _selection.RestoreOtherRunner(choices, preferredId);
    }

    private void SelectOtherRunner(RunnerProfile profile)
    {
        if (!CanSelectOtherRunner(profile))
        {
            OtherRunnersBox.SelectedItem = _selection.OtherRunnersRow;
            LocBox.Show("Wait until CNF has finished.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_selection.OtherRunnersRow == profile) return;
        _selection.SelectOtherRunner(profile);
        OtherRunnersBox.SelectedItem = _selection.OtherRunnersRow;
        SaveOtherRunnerSelection();
    }

    private void SaveOtherRunnerSelection()
    {
        if (_selection.OtherRunnersCard is not { } card || _config.SelectedRunnerId == card.RunnerId) return;
        _config.SelectedRunnerId = card.RunnerId;
        _configService.Save(_config);
    }

    // ---- Add / remove Custom Runners ------------------------------------------------------------------------------

    private System.Windows.Controls.StackPanel CustomBlock(string id) => id.ToLowerInvariant() switch
    {
        RunnerIds.Custom2 => CustomRunnerBlock2,
        RunnerIds.Custom3 => CustomRunnerBlock3,
        _ => CustomRunnerBlock1
    };

    /// <summary>Settings > Custom Runners shows a URL block only for added slots (or only <paramref name="only"/>, in the pop-up).</summary>
    private string? _customPopupSlot;   // set while a custom runner's settings pop-up shows its URL block

    private void UpdateCustomRunnerBlocks(string? only = null)
    {
        only ??= _customPopupSlot;
        var first = true;
        foreach (var id in RunnerIds.CustomSlots)
        {
            var show = only != null ? SameId(id, only) : _config.AddedCustomRunners.Contains(id, StringComparer.OrdinalIgnoreCase);
            var block = CustomBlock(id);
            block.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) continue;
            block.Margin = new Thickness(0, first ? 0 : 16, 0, 0);
            first = false;
        }
        if (only == null) CustomRunnerCard.Visibility = _config.AddedCustomRunners.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddCustomRunner_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var free = RunnerIds.CustomSlots.FirstOrDefault(id => !_config.AddedCustomRunners.Contains(id, StringComparer.OrdinalIgnoreCase));
        if (free == null || _runnerRegistry.FindProfile(free) is not { } profile) return;

        var previousId = _selection.OtherRunnersCard?.RunnerId;
        _config.AddedCustomRunners.Add(free);
        _configService.Save(_config);
        RebuildOtherRunnersList(free);
        SaveOtherRunnerSelection();
        var kept = ShowRunnerSettingsPopup(profile, finishSetup: false, isNew: true);   // name and GitHub URL
        if (kept || !string.IsNullOrWhiteSpace(profile.GitUrl)) return;

        // Cancelled (or closed) without a URL: undo the add and go back to the runner that was selected before.
        var (box, status) = CustomUi(free);
        if (box != null) box.Text = "";
        if (status != null) status.Text = "";
        _config.AddedCustomRunners.RemoveAll(x => SameId(x, free));
        _runnerLogs.Remove(free);
        _configService.Save(_config);
        RebuildOtherRunnersList(previousId);
        SaveOtherRunnerSelection();
    }

    /// <summary>Takes a Custom Runner off the list: clears its URL and name. Nothing on disk is deleted.</summary>
    private void RemoveCustomRunner(RunnerProfile profile)
    {
        var id = profile.Id;
        _runnerLogs.Remove(id);
        SetCustomUrl(id, "");
        _config.InstalledVersions.Remove(id);
        profile.GitUrl = "";
        var (box, status) = CustomUi(id);
        if (box != null) box.Text = "";
        if (status != null) status.Text = "";

        _config.CustomRunnerNames.Remove(id);
        profile.SetCustomName(null);
        _config.AddedCustomRunners.RemoveAll(x => SameId(x, id));
        _config.FavoriteRunnerIds.RemoveAll(x => SameId(x, id));
        profile.IsFavorite = false;
        profile.HealthState = RunnerHealthState.NotInstalled;
        if (SameId(_config.OneClickRunnerId, id))
        {
            _config.OneClickRunnerId = "";
            _quickPlayUpdateReady = false;
        }
        _configService.Save(_config);

        RebuildOtherRunnersList(selectFirst: true);
        UpdateOneClickState();
        SaveOtherRunnerSelection();
    }

    private static bool IsMiniXs(RunnerProfile? profile) => profile?.Definition.Id == RunnerIds.MiniXs;
    private static bool IsFoxHound(RunnerProfile? profile) => profile?.Definition.Id == RunnerIds.FoxHound;
    private static bool IsReVIctory(RunnerProfile? profile) => profile?.Definition.Id == RunnerIds.ReVictory;

    private bool RunnerInstalled(RunnerProfile profile)
    {
        if (profile.Definition.Cnf is { } runner) return CnfFilesPresentIn(CnfFolderFor(runner));
        return profile.IsPageRunner ? GetPageRunnerActions(profile).IsInstalled() : _runners.IsInstalled(profile);
    }

    /// <summary>Returns the executable path and installed tag used to detect a changed installation during a check.</summary>
    private (string Exe, string Tag) PageRunnerFiles(RunnerProfile profile)
    {
        var actions = GetPageRunnerActions(profile);
        return (actions.GetExecutablePath(), actions.GetVersionTag());
    }

    // Keep an update badge only while the same executable and version are installed.
    private readonly Dictionary<RunnerProfile, (string Exe, string Tag)> _pageUpdates = new();

    /// <summary>Reflects a single runner's release check on its card using the same tag comparison as the batch.</summary>
    private void UpdatePageRelease(RunnerProfile profile, string latestTag)
    {
        var status = RunnerUpdateCheck.CompareTags(PageRunnerFiles(profile).Tag, latestTag);
        SetPageUpdate(profile, status == UpdateStatus.UpdateAvailable);
    }

    /// <summary>Records or clears the pending update for this installation and refreshes the badge immediately.</summary>
    private void SetPageUpdate(RunnerProfile profile, bool available)
    {
        if (available) _pageUpdates[profile] = PageRunnerFiles(profile);
        else _pageUpdates.Remove(profile);
        RefreshPageCardState(profile);
    }

    /// <summary>Keeps the update badge across redraws until the installation disappears or its path or tag changes.</summary>
    private void RefreshPageCardState(RunnerProfile profile)
    {
        if (!RunnerInstalled(profile))
        {
            _pageUpdates.Remove(profile);
            profile.HealthState = RunnerHealthState.NotInstalled;
            return;
        }

        if (profile.Definition.Cnf is { } runner)
        {
            profile.HealthState = HasCnfUpdate(runner) ? RunnerHealthState.UpdateAvailable : RunnerHealthState.UpToDate;
            return;
        }

        if (_pageUpdates.TryGetValue(profile, out var files) && files == PageRunnerFiles(profile))
        {
            profile.HealthState = RunnerHealthState.UpdateAvailable;
            return;
        }

        _pageUpdates.Remove(profile);
        profile.HealthState = RunnerHealthState.UpToDate;
    }

    /// <summary>
    /// Refreshes page runner badges after navigation or a change to an installation.
    /// A pending update stays visible when the list is rebuilt or the selected card changes.
    /// </summary>
    private void SyncPageRunnerStates()
    {
        if (_config == null || _profiles == null) return;   // a page updated its state before the list exists
        _ = RefreshMiniXsPageAsync();   // MiniXS: its runtime check (the card's Play and yellow dot) is read again
        foreach (var profile in _runnerRegistry.DedicatedProfiles)
            RefreshPageCardState(profile);
        if (SelectedProfile is { IsPageRunner: true }) UpdatePageRunnerUi();
    }

    /// <summary>
    /// Sets the panel's actions for the selected runner. A page runner gets Launch Game (or Install when it is not
    /// installed), Install and Check for updates; Update Source, Build and GitHub belong to the git runners and are
    /// hidden. Called after every other button update, so it has the last word.
    /// </summary>
    private void UpdatePageRunnerUi()
    {
        ApplyPageRunnerUi();
        // Even after navigation or a list rebuild selects another card, the primary button stops the running game.
        if (_launchCts != null && LaunchButton != null)
        {
            SetLaunchButtonAction(RunnerPrimaryAction.Stop);
            LaunchButton.IsEnabled = !_stopRequested;   // clickable until it was clicked once (LaunchButtonEnabled)
        }
    }

    private void ApplyPageRunnerUi()
    {
        if (PageRunnerOpenButton == null || UninstallButton == null) return;
        UninstallButton.Visibility = Visibility.Collapsed;
        // Vodka and other source runners return early, so clear MiniXS controls before choosing the new layout.
        if (!IsMiniXs(SelectedProfile))
        {
            MiniXsInstallMenu.IsOpen = false;
            MiniXsCardRows.Visibility = Visibility.Collapsed;
            MiniXsNotesCard.Visibility = Visibility.Collapsed;
            MiniXsConsoleSwitch.Visibility = Visibility.Collapsed;
        }

        var isFoxHound = IsFoxHound(SelectedProfile);
        CustomReleaseButton.Visibility = Visibility.Collapsed;   // Custom Runners with releases only (set below)
        // The gear on the banner is the gear on the card: the runner's settings or options.
        RunnerGearButton.Visibility = SelectedProfile != null ? Visibility.Visible : Visibility.Collapsed;
        RunnerGearButton.ToolTip = isFoxHound ? "Settings"
            : IsReVIctory(SelectedProfile) ? "More options"
            : SelectedProfile is { IsPageRunner: true } ? "Open its page: settings, updates and the log."
            : "Launch options for this runner";
        LaunchButton.ToolTip = isFoxHound && FoxHoundInstalled
            ? "Starts Foxhound.exe. Its settings (resolution, DLSS, folders ...) are in its own window." : null;
        // Vodka and VIctory-Bogdy turn the primary button grey until they are built: every other runner gets it back.
        LaunchButton.Style = (Style)FindResource("PlayButton");
        if (SelectedProfile is not { IsPageRunner: true } profile)
        {
            // A page runner that is not installed hides Install and the version line and makes the primary button
            // "Install": the next card must not inherit that.
            InstallButton.Visibility = Visibility.Visible;
            VersionText.Visibility = Visibility.Visible;
            if (_launchCts == null) SetLaunchButtonAction(RunnerPrimaryAction.Play);
            // The page chooses where Check for updates lives. ConfigureRunnerCardActions
            // has already configured Install and Build for the installation method.
            var onLaunchGame = SelectedProfile?.Definition.Page == RunnerPage.LaunchGame;
            PageRunnerOpenButton.Visibility = Visibility.Collapsed;
            PageRunnerCheckButton.Visibility = onLaunchGame ? Visibility.Collapsed : Visibility.Visible;
            PageRunnerReleasesButton.Visibility = Visibility.Collapsed;
            PageRunnerNoteText.Visibility = Visibility.Collapsed;
            RunnerGithubButton.Visibility = Visibility.Visible;
            VodkaCheckButton.Visibility = onLaunchGame ? Visibility.Visible : Visibility.Collapsed;
            SyncGitCheckButton();

            if (onLaunchGame && SelectedProfile is { } launchProfile)
            {
                LaunchButton.IsEnabled = LaunchButtonEnabled(launchProfile);
                LaunchButton.Style = (Style)FindResource(_runners.IsInstalled(launchProfile) ? "PlayButton" : "DockButton");
            }
            else
            {
                System.Windows.Data.BindingOperations.ClearBinding(RunnerColorLegendText, TextBlock.TextProperty);
                ApplyCustomReleaseButton();
            }
            ApplySourceUninstallButton();
            SyncActionDock(LaunchActionDock);
            return;
        }

        var actions = GetPageRunnerActions(profile);
        var installed = actions.IsInstalled();
        var busy = actions.IsBusy();
        var running = actions.IsRunning();
        var versionTag = actions.GetVersionTag();
        var idle = !busy && !running && _launchCts == null;
        var isDarner = IsDarnerProfile(profile);

        UpdateSourceButton.Visibility = Visibility.Collapsed;
        RunnerGithubButton.Visibility = Visibility.Collapsed;
        PageRunnerOpenButton.Visibility = IsMiniXs(profile) ? Visibility.Visible : Visibility.Collapsed;   // Only MiniXS exposes the legacy Open page link.
        DarnerActionDock.Visibility = isDarner ? Visibility.Visible : Visibility.Collapsed;
        if (isDarner) UpdateDarnerButtons();
        PageRunnerCheckButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        PageRunnerCheckButton.IsEnabled = idle;
        PageRunnerReleasesButton.Visibility = actions.OpenReleases != null ? Visibility.Visible : Visibility.Collapsed;
        PageRunnerNoteText.Visibility = Visibility.Collapsed;
        // Darner and ReVIctory run inside the launcher: while one runs, the primary button stops it.
        VodkaCheckButton.Visibility = Visibility.Collapsed;
        var primaryAction = actions.GetPrimaryAction(installed, running);
        if (_launchCts == null) SetLaunchButtonAction(primaryAction, actions.PlayLabel);
        LaunchButton.IsEnabled = idle || primaryAction == RunnerPrimaryAction.Stop;
        // Darner's Install goes to its page; FoxHound's and ReVIctory's opens their menu here (Install last / Install old).
        InstallButton.Content = isDarner ? "Install / Update" : "Install ▾";
        InstallButton.Tag = "\uE896";
        InstallButton.ToolTip = actions.InstallToolTip;
        InstallButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;   // not installed: the primary button installs
        InstallButton.IsEnabled = idle;
        var canUninstall = actions.CanUninstall?.Invoke() == true;
        UninstallButton.Visibility = installed && canUninstall && RunnerService.LinkedExe(profile) == null
            ? Visibility.Visible : Visibility.Collapsed;
        UninstallButton.IsEnabled = idle;

        // Darner and MiniXS bind this line to live controls. A different card
        // must never keep receiving progress from the previous runner.
        System.Windows.Data.BindingOperations.ClearBinding(RunnerColorLegendText, TextBlock.TextProperty);
        actions.ShowStatus(installed);
        // Only a real version is worth a line; "not installed" is already said above and "unknown" says nothing.
        var hasVersion = installed && !string.IsNullOrWhiteSpace(versionTag);
        VersionText.Text = hasVersion ? "Emulator version: " + versionTag : "";
        VersionText.Visibility = hasVersion ? Visibility.Visible : Visibility.Collapsed;
        SyncActionDock(LaunchActionDock);
        if (IsMiniXs(profile)) MiniXsApplyLaunchUi(installed, idle);
        else RuntimeButton.Visibility = Visibility.Collapsed;
        if (running) SetStatus("Running...", "Accent.Light");
        else if (busy) SetStatus("Working...", "Accent.Light");
        else if (installed) SetStatus("Installed", "Status.SuccessVivid");
        else SetStatus("Not installed", "Text.StatusIdle");
    }

    private void ShowDarnerStatus(bool installed)
    {
        // Darner fills the status line when its page opens for the first time.
        RunnerColorLegendText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text))
        {
            Source = DarnerStatusText,
            Converter = new FallbackText(Localizer.T(installed ? "Installed" : "Not installed yet. Click Install."))
        });
    }

    private void ApplySourceUninstallButton()
    {
        UninstallButton.Visibility = SelectedProfile is { } profile && _runners.IsInstalled(profile) && HasRemovableBuild(profile)
            ? Visibility.Visible : Visibility.Collapsed;
        UninstallButton.IsEnabled = !Progress.IsIndeterminate && _launchCts == null;
    }

    /// <summary>Shows the bound text, or the fallback while that text is still empty.</summary>
    private sealed class FallbackText(string fallback) : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type t, object p, System.Globalization.CultureInfo c) =>
            value is string s && s.Trim().Length > 0 ? s : fallback;
        public object ConvertBack(object value, Type t, object p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;
    }

    private void DarnerGameSettings_Click(object sender, RoutedEventArgs e)
    {
        LoadDarnerSettings();
        ShowSettingsDialog(NvSettingsExpander, BuiltInRunners.Darner.Title, "Game Settings");
    }

    private void FoxHoundSettings_Click(object sender, RoutedEventArgs e)
    {
        LoadFoxSettings();
        ShowSettingsDialog(FoxSettingsExpander, BuiltInRunners.FoxHound.Title, "Settings");
    }

    /// <summary>Opens a page's settings in a pop-up, as CNF's Game Settings does: the expander's controls move into the
    /// window while it is open and go back when it closes, so their handlers and saving stay the same.</summary>
    private void ShowSettingsDialog(Expander host, string runner, string title)
    {
        if (host.Content is not UIElement content) return;
        host.Content = null;
        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 8, 0), Content = content
        };
        var heading = new TextBlock
        {
            Text = title, FontFamily = (System.Windows.Media.FontFamily)FindResource("Font.Display"),
            FontSize = (double)FindResource("Type.Subtitle"), FontWeight = FontWeights.SemiBold, Foreground = Themed("Text.Heading")
        };
        var subtitle = new TextBlock
        {
            Text = runner, FontSize = (double)FindResource("Type.Small"), Foreground = Themed("Text.Muted"), Margin = new Thickness(0, 2, 0, 16)
        };
        var close = new Button { Content = "Close", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(22, 8, 22, 8), IsCancel = true };
        var win = NewDialog($"{runner}: {Localizer.T(title)}", 980, 800);
        win.MinWidth = 700;
        win.MinHeight = 460;
        var grid = new Grid { Margin = new Thickness(24, 20, 20, 20) };
        for (var i = 0; i < 4; i++)
            grid.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        grid.Children.Add(heading);
        Grid.SetRow(subtitle, 1); grid.Children.Add(subtitle);
        Grid.SetRow(scroller, 2); grid.Children.Add(scroller);
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        bar.Children.Add(close);
        Grid.SetRow(bar, 3); grid.Children.Add(bar);
        win.Content = grid;
        close.Click += (_, _) => win.Close();
        win.Closed += (_, _) => { scroller.Content = null; host.Content = content; };
        win.ShowDialog();
    }

    /// <summary>Show a short status and matching dot on the banner.</summary>
    private static void SetPagePill(TextBlock pill, System.Windows.Shapes.Ellipse dot, System.Windows.Shapes.Ellipse lineDot,
                                    bool running, bool busy, bool installed)
    {
        var (text, key) = running ? ("Running...", "Accent.Light")
            : busy ? ("Working...", "Accent.Light")
            : installed ? ("Installed", "Status.SuccessVivid")
            : ("Not installed", "Text.StatusIdle");
        pill.Text = text;
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
        lineDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
    }

    private bool _checkingSourceChannel;

    /// <summary>A failed check must not clear a pending update or restore the old card's buttons.</summary>
    private async void VodkaCheck_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is { } bogdy && IsBogdy(bogdy)) { await BogdyCheckAsync(); return; }
        if (SelectedProfile is not { } profile || _checkingSourceChannel || Progress.IsIndeterminate || _launchCts != null) return;
        if (profile.Definition.Id == RunnerIds.Vodka)
        {
            await CheckVodkaReleaseAsync(profile);
            return;
        }
        if (!profile.UsesSourceChannels) return;
        var log = _runnerLogs.WriterFor(profile.Id);
        _checkingSourceChannel = true;
        SyncGitCheckButton();
        try
        {
            var dir = RunnerService.SourceDir(profile);
            if (!RunnerService.HasSource(profile))
            {
                log("Install the source before checking for updates.");
                return;
            }
            var state = VodkaSource.ReadState(dir);
            if (state.Channel != VodkaSource.Stable)
            {
                log("Only Stable releases are checked for updates. The installed source is not Stable.");
                return;
            }
            var request = ++_refreshCounter;
            var status = await _runners.CheckForUpdateAsync(profile);
            if (request != _refreshCounter || SelectedProfile != profile || Progress.IsIndeterminate || _launchCts != null
                || dir != RunnerService.SourceDir(profile) || state != VodkaSource.ReadState(dir)) return;
            if (status is not (UpdateStatus.UpToDate or UpdateStatus.UpdateAvailable))
            {
                if (RunnerInstalled(profile)) SyncCardInstallState(profile, installed: true);
                SetStatus("Could not check for updates", "Text.StatusIdle");
                log("Could not check for updates.");
                return;
            }
            var newer = status == UpdateStatus.UpdateAvailable;
            profile.HealthState = newer || HasUnbuiltChannelChanges(profile) ? RunnerHealthState.UpdateAvailable
                : RunnerInstalled(profile) ? RunnerHealthState.UpToDate : RunnerHealthState.NotInstalled;
            if (newer) SetStatus("New update available", "Status.WarningVivid");
            else if (HasUnbuiltChannelChanges(profile)) SetStatus("Source newer than build", "Status.WarningVivid");
            else SetStatus("Up to date", "Status.SuccessVivid");
            log(newer ? "A newer version is available. Use Update Source to update."
                : "Up to date.");
            UpdateRunnerLegendAndButtons(profile);
            UpdateCnfCards();
        }
        catch (Exception ex) { log("ERROR: " + ex.Message); }
        finally
        {
            _checkingSourceChannel = false;
            SyncGitCheckButton();
        }
    }

    private static void SyncActionDock(Border dock)
    {
        var any = dock.Child is Panel panel && panel.Children.OfType<UIElement>().Any(c => c.Visibility == Visibility.Visible);
        dock.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The shared update button dispatches to the selected runner's own check. Source builds
    /// refresh their version, while custom runners can also compare installed GitHub releases.
    /// </summary>
    private void PageRunnerCheck_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is { IsPageRunner: false })
        {
            // A git runner: the same check as when its card is selected; the answer shows in the pill.
            // A Custom Runner also reads its GitHub releases again and compares the installed one with the latest.
            if (!Progress.IsIndeterminate && _launchCts == null)
                _ = SelectedProfile is { IsCustom: true } custom ? CheckCustomRunnerAsync(custom) : RefreshVersionAsync();
            return;
        }
        if (SelectedProfile is not { IsPageRunner: true } profile) return;
        GetPageRunnerActions(profile).CheckForUpdates(sender, e);
    }

    private void PageRunnerReleases_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is { IsPageRunner: true } profile)
            GetPageRunnerActions(profile).OpenReleases?.Invoke(sender, e);
    }

    /// <summary>Darner's releases page.</summary>
    private void DarnerReleases_Click(object sender, RoutedEventArgs e)
    {
        try { AmericasLauncher.Services.ExternalLink.Open($"{DarnerSite}/{DarnerRepo}/releases"); } catch { }
    }

    private void PageRunnerOpen_Click(object sender, RoutedEventArgs e)
    {
        // The MiniXS card still exposes Open page in XAML. This handler currently performs no navigation.
    }

    // ---- Favourites ----------------------------------------------------------------------------------------------

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;   // not a click on the card
        if (sender is not System.Windows.Controls.Button { Tag: RunnerProfile profile }) return;

        var nowFavorite = ToggleRunnerFavorite(profile.Id);

        RebuildOtherRunnersList(selectFirst: true);
        SaveOtherRunnerSelection();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (OtherRunnersBox.ItemContainerGenerator.ContainerFromItem(profile) is not DependencyObject container) return;
            if (FindByName<System.Windows.Controls.Button>(container, "StarButton") is not { } star) return;
            star.Focus();   // the card was rebuilt: keep keyboard and controller focus on its star
            if (nowFavorite) PopStar(star);
        });
    }

    /// <summary>
    /// Clicking the current card requests an update check even though selection stays the same.
    /// Wait for the list to process the click before checking which runner owns the buttons.
    /// </summary>
    private void OtherRunnersBox_CardClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1) return;   // the second click of a double-click is not another request
        Dispatcher.BeginInvoke(RunnerOpened, System.Windows.Threading.DispatcherPriority.Background);   // also the card already selected
        for (var d = e.OriginalSource as DependencyObject; d != null && d != OtherRunnersBox;
             d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is System.Windows.Controls.Primitives.ButtonBase) return;   // the star and the card's other buttons
            if (d is System.Windows.Controls.ListBoxItem { DataContext: RunnerProfile { IsAddItem: false } profile })
            {
                var shown = profile == _selection.OtherRunnersRow;
                Dispatcher.BeginInvoke(() =>
                {
                    // Check the clicked CNF version without locking the shared panel. A stale
                    // response cannot replace the links for a different version selected later.
                    if (_selection.Current?.Cnf is { } runner && profile.Definition.Cnf == runner)
                        _ = CheckCnfCardAsync(runner, userInitiated: true);
                    else if (SelectedProfile == profile && (shown || profile.IsPageRunner)) ClickCheckForUpdates();
                }, System.Windows.Threading.DispatcherPriority.Background);
                return;
            }
        }
    }

    /// <summary>Presses the shown runner's own "Check for updates", only when the player could press it now.</summary>
    private void ClickCheckForUpdates()
    {
        if (SelectedProfile is not { } profile) return;
        // Release checks work before installation too. Skip them while the runner is busy.
        if (profile.IsPageRunner)
        {
            if (!GetPageRunnerActions(profile).IsBusy()) PageRunnerCheck_Click(this, new RoutedEventArgs());
            return;
        }
        var button = profile.Definition.Page == RunnerPage.LaunchGame ? VodkaCheckButton : PageRunnerCheckButton;
        if (button is { IsEnabled: true, Visibility: Visibility.Visible })
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    /// <summary>A short scale pop on the star that was just filled (skipped when Windows animations are off).</summary>
    private static void PopStar(FrameworkElement star)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var scale = new ScaleTransform(1, 1);
        star.RenderTransformOrigin = new Point(0.5, 0.5);
        star.RenderTransform = scale;
        var pop = new DoubleAnimationUsingKeyFrames();
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    private static T? FindByName<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T fe && fe.Name == name) return fe;
            if (FindByName<T>(child, name) is { } found) return found;
        }
        return null;
    }
}
