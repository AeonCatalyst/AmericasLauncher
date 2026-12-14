// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// New Setup for Vodka, VIctory - SandBar and VIctory-bogdy: Install, then Build, then Save and finish setup.
// Vodka asks its Xbox console and resolution first. The two channel runners install their Stable release.
public partial class MainWindow
{
    private void ShowQuickSetupDialog(RunnerProfile profile)
    {
        var isVodka = IsVodka(profile);
        var isChannel = RunnerService.IsChannelRunner(profile);
        var busy = false;
        var saved = false;

        var body = new StackPanel();
        RadioButton? seriesX = null;
        ComboBox? resolution = null;
        if (isVodka)
        {
            body.Children.Add(Txt("Xbox console", 14, "Text.Heading"));
            var consoles = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 16) };
            var x = ConsoleModeFor(profile) == "x";
            var s = new RadioButton { Content = "Series S", GroupName = "QuickSetupConsole", IsChecked = !x, Margin = new Thickness(0, 0, 28, 0), Foreground = Themed("Text.Body") };
            seriesX = new RadioButton { Content = "Series X", GroupName = "QuickSetupConsole", IsChecked = x, Foreground = Themed("Text.Body") };
            consoles.Children.Add(s);
            consoles.Children.Add(seriesX);
            body.Children.Add(consoles);

            body.Children.Add(Txt("Resolution", 14, "Text.Heading"));
            resolution = new ComboBox { Style = (Style)FindResource("ModernComboBox"), Margin = new Thickness(0, 6, 0, 0), MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var (tag, label) in VodkaResolutions) resolution.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
            var savedResolution = _config.Resolution.GetValueOrDefault("vodka", "default");
            resolution.SelectedItem = resolution.Items.Cast<ComboBoxItem>()
                .FirstOrDefault(i => string.Equals(i.Tag as string, savedResolution, StringComparison.OrdinalIgnoreCase))
                ?? resolution.Items[0];
            body.Children.Add(resolution);
        }

        var status = Txt("", 14, "Text.Muted");
        status.Margin = new Thickness(0, 22, 0, 0);
        body.Children.Add(status);

        var install = new Button { Content = "Install", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(22, 8, 22, 8), Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = "Save and finish setup", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(22, 8, 22, 8), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };

        var win = NewDialog($"New Setup: {profile.Name}", 620, isVodka ? 440 : 300);
        win.Content = DialogLayout(body, install, save, cancel);

        void SetBusy(bool value)
        {
            busy = value;
            install.IsEnabled = !value && !save.IsEnabled;
            cancel.IsEnabled = !value;
        }

        install.Click += async (_, _) =>
        {
            if (!RequireGamePaths()) return;
            SetBusy(true);
            try
            {
                status.Text = "Installing";
                var installed = isChannel
                    ? await _runners.UpdateVodkaSourceAsync(profile, VodkaSource.Stable, Log)
                    : await _runners.UpdateSourceAsync(profile, Log, reviewStep: false);
                if (!installed)
                {
                    status.Text = "The install did not finish. Check the log.";
                    return;
                }
                status.Text = "Install Done";
                status.Text = "Building";
                var built = await _runners.BuildAsync(profile, _config, Log);
                if (!built)
                {
                    status.Text = "The build did not finish. Check the log.";
                    return;
                }
                if (isChannel) VodkaSource.MarkBuilt(RunnerService.SourceDir(profile));
                status.Text = "Build Done";
                save.IsEnabled = true;
            }
            catch (Exception ex)
            {
                status.Text = "ERROR: " + ex.Message;
                Log("ERROR: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
                install.IsEnabled = !save.IsEnabled;
            }
        };

        save.Click += (_, _) =>
        {
            // The console and resolution are kept only when the setup is saved.
            if (isVodka && seriesX != null)
            {
                _config.ConsoleMode["vodka"] = seriesX.IsChecked == true ? "x" : "s";
                _config.Resolution["vodka"] = (resolution?.SelectedItem as ComboBoxItem)?.Tag as string ?? "default";
            }
            _config.OneClickRunnerId = profile.Id;
            _configService.Save(_config);
            _oneClickUpdateReady = false;
            saved = true;
            win.Close();
        };
        // Nothing closes the window while the install or build runs.
        win.Closing += (_, e) => { if (busy) e.Cancel = true; };
        win.ShowDialog();

        if (!saved) return;
        UpdateOneClickState();
        LocBox.Show("Setup completed.", "Quick Play", MessageBoxButton.OK, MessageBoxImage.Information);
        HomeNavButton.IsChecked = true;
        _ = RefreshVersionAsync();
    }
}
