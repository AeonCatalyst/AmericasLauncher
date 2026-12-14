// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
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
        // Three centred lines: "Welcome" / "to" / "Americas Launcher".
        Brush light = ThemeBrushes.Get("Text.Heading");
        TextBlock Line(string value) => new()
        {
            Text = value,
            FontSize = 80,
            FontWeight = FontWeights.SemiBold,
            Foreground = light,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var text = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0,
            IsHitTestVisible = false,
            Children = { Line(Localizer.T("Welcome")), Line(Localizer.T("to")), BrandLine() },
        };
        // The launcher behind the setup is blurred until the setup is finished. The blur goes on the launcher's own
        // parts before the text layer is added, so the text itself stays sharp.
        ApplyWelcomeBlur();
        // A transparent layer over the whole window takes the clicks while the text is shown.
        var layer = new Grid { Background = Brushes.Transparent, Children = { text } };
        Grid.SetRowSpan(layer, Math.Max(1, RootGrid.RowDefinitions.Count));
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

    /// <summary>"Americas Launcher" in the launcher's colour sweep: red on the left, purple in the middle, navy on the right.</summary>
    private static TextBlock BrandLine()
    {
        var sweep = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromRgb(0xC4, 0x21, 0x2F), 0.0),
                new GradientStop(Color.FromRgb(0x76, 0x34, 0x5E), 0.5),
                new GradientStop(Color.FromRgb(0x3B, 0x3F, 0x73), 1.0),
            },
            new Point(0, 0.5), new Point(1, 0.5));
        sweep.Freeze();
        return new TextBlock
        {
            Text = "Americas Launcher",
            FontSize = 80,
            FontWeight = FontWeights.SemiBold,
            Foreground = sweep,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }

    private void ApplyWelcomeBlur()
    {
        foreach (UIElement child in RootGrid.Children)
            child.Effect = new BlurEffect { Radius = 60 };
    }

    private void ClearWelcomeBlur()
    {
        foreach (UIElement child in RootGrid.Children)
            child.Effect = null;
    }

    // The settings test button plays the same intro as the first start, then opens the setup.
    private void StartWelcomeSetup_Click(object sender, RoutedEventArgs e) => StartWelcomeIntro();

    private void ShowWelcomeSetup()
    {
        var setup = new WelcomeSetupWindow(this, _config);
        setup.ShowDialog();
        ClearWelcomeBlur();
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
