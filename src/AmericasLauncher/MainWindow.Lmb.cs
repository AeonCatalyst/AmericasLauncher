// SPDX-License-Identifier: GPL-2.0-only
using System;
using System.Collections.Generic;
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

    private void RefreshLmbCard()
    {
        if (CnfCardLmbTint != null) DimPortrait(CnfCardLmbTint, LmbService.IsInstalled);
        if (CnfCardLmb != null) CnfCardLmb.Tag = _lmbPanel != null ? "Selected" : null;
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
