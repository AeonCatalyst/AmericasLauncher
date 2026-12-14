// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// First-start welcome: the text "Welcome to Americas Launcher" fades in and out over the launcher, then the
// welcome setup window opens. Nothing behind the text or the setup window can be clicked until the setup is finished.
public partial class MainWindow
{
    /// <summary>True until the welcome setup has been finished (or was never due on an existing install).</summary>
    private bool WelcomePending => _config.WelcomeSetupDone != true;

    private void StartWelcomeIntroIfPending()
    {
        if (WelcomePending) StartWelcomeIntro();
    }

    private void StartWelcomeIntro()
    {
        var text = new TextBlock
        {
            Text = Localizer.T("Welcome to Americas Launcher"),
            FontSize = 40,
            FontWeight = FontWeights.SemiBold,
            Foreground = ThemeBrushes.Get("Text.Heading"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0,
            IsHitTestVisible = false,
        };
        // A transparent layer over the whole window takes the clicks while the text is shown.
        var layer = new Grid { Background = Brushes.Transparent, Children = { text } };
        var span = Math.Max(1, RootGrid.RowDefinitions.Count);
        Grid.SetRowSpan(layer, span);
        Grid.SetColumnSpan(layer, Math.Max(1, RootGrid.ColumnDefinitions.Count));
        Panel.SetZIndex(layer, 1000);
        RootGrid.Children.Add(layer);

        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2100))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3000))));
        fade.Completed += (_, _) =>
        {
            RootGrid.Children.Remove(layer);
            ShowWelcomeSetup();
        };
        text.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // The settings test button plays the same intro as the first start, then opens the setup.
    private void StartWelcomeSetup_Click(object sender, RoutedEventArgs e) => StartWelcomeIntro();

    private void ShowWelcomeSetup()
    {
        var setup = new WelcomeSetupWindow(this, _config);
        setup.ShowDialog();
        // The launcher's language box follows the language picked in the setup.
        SyncLanguageBox();
    }

    /// <summary>Called by the welcome setup: saves the language and updates the launcher.</summary>
    internal void SetupLanguage(string language)
    {
        _config.Language = language;
        _configService.Save(_config);
        Localizer.SetLanguage(language);
        SyncLanguageBox();
        UpdateTitleSection(_titleNav);
        UpdatePlayTimeViews();
    }

    internal void SaveSetupProgress() => _configService.Save(_config);

    private void SyncLanguageBox()
    {
        _languageInit = true;
        LanguageBox.SelectedValue = Localizer.Language;
        _languageInit = false;
    }
}
