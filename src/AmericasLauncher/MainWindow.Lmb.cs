// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// CNF page: Larp More Better (LMB). Its card shows <see cref="LmbPanel"/> in the detail area, the same place as Vodka's
/// and Larpcity's panels. Other CNF cards give that area back.
/// </summary>
public partial class MainWindow
{
    private LmbPanel? _lmbPanel;

    private void CnfCardLmb_Click(object sender, RoutedEventArgs e)
    {
        if (_lmbPanel?.IsBusy == true) { LmbBusyNotice(); return; }
        if (_cnfChecking || CnfHoldsPage)
        {
            LocBox.Show("Wait until CNF has finished.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_vodkaOnCnf) SetVodkaOnCnf(false);
        ShowLmbPanel();
    }

    private bool _lmbLatestRequested;

    /// <summary>The card: green when installed, yellow when a newer release exists, dimmed when not installed.</summary>
    private void RefreshLmbCard()
    {
        if (CnfCardLmbTint != null)
        {
            var installed = LmbService.IsInstalled;
            var installedVersion = LmbService.InstalledVersion();
            var update = installed && installedVersion != null && LmbService.LatestVersion != null && LmbService.LatestVersion != installedVersion;
            if (installed) CnfCardLmbTint.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, update ? "Status.Warning" : "Status.Success");
            else CnfCardLmbTint.Background = System.Windows.Media.Brushes.Transparent;
            DimPortrait(CnfCardLmbTint, installed);
        }
        if (CnfCardLmb != null) CnfCardLmb.Tag = _lmbPanel != null ? "Selected" : null;
        if (!_lmbLatestRequested && LmbService.LatestVersion == null)
        {
            _lmbLatestRequested = true;
            _ = LoadLmbLatestAsync();
        }
    }

    /// <summary>One release lookup at startup, so the card shows an update without opening LMB.</summary>
    private async Task LoadLmbLatestAsync()
    {
        try { await LmbService.ListAsync(ApiHttp); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException or InvalidOperationException or System.Text.Json.JsonException)
        {
            return;
        }
        RefreshLmbCard();
    }

    private static void LmbBusyNotice() =>
        LocBox.Show("Wait until LMB has finished.", "Larp More Better", MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>Called when another CNF card is opened: gives the detail area back to the normal CNF panel.</summary>
    private bool HideLmbPanel()
    {
        if (_lmbPanel == null) return true;
        if (_lmbPanel.IsBusy) { LmbBusyNotice(); return false; }
        _lmbPanel = null;
        if (CnfLmbHost != null) { CnfLmbHost.Content = null; CnfLmbHost.Visibility = Visibility.Collapsed; }
        if (CnfDetailScroll != null) CnfDetailScroll.Visibility = Visibility.Visible;
        RefreshLmbCard();
        return true;
    }

    private void ShowLmbPanel()
    {
        if (CnfLmbHost == null || CnfDetailScroll == null) return;
        var panel = new LmbPanel(_keyArtCover, () => _config.GameFolder, ApiHttp, LmbPickVersion);
        panel.StateChanged += RefreshLmbCard;
        panel.ExportRequested += () => ExportLog_Click(new System.Windows.Controls.Button { Tag = panel.Output }, new RoutedEventArgs());
        _lmbPanel = panel;
        CnfDetailScroll.Visibility = Visibility.Collapsed;
        CnfLmbHost.Content = panel;
        CnfLmbHost.Visibility = Visibility.Visible;
        RefreshLmbCard();
    }

    /// <summary>The version list: only vX.X.X is shown for each release.</summary>
    private LmbService.Release? LmbPickVersion(List<LmbService.Release> releases)
    {
        var win = NewDialog("Select version", 300, 380);
        win.SizeToContent = SizeToContent.Height;
        win.ResizeMode = ResizeMode.NoResize;
        var list = new System.Windows.Controls.ListBox { Height = 220, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var r in releases) list.Items.Add("v" + r.Version);
        list.SelectedIndex = 0;
        var ok = new System.Windows.Controls.Button { Content = "Install", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new System.Windows.Controls.Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        ok.Click += (_, _) => win.DialogResult = true;
        list.MouseDoubleClick += (_, _) => win.DialogResult = true;
        win.Content = DialogLayout(new UIElement[] { Txt("Choose a release to install.", 13, "Text.BodyMuted"), list }, ok, cancel);
        return win.ShowDialog() == true && list.SelectedIndex >= 0 ? releases[list.SelectedIndex] : null;
    }
}
