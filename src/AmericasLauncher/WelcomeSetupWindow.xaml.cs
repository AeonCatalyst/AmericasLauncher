// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

// The first-start welcome setup: three pages in a fixed-size window with no title bar and no close button.
// It ends only with Finish. It is shown modally over the launcher, so nothing behind it can be clicked.
public partial class WelcomeSetupWindow : Window
{
    private const int PageCount = 3;

    private readonly MainWindow _owner;
    private readonly AppConfig _config;
    private readonly Button[] _steps;
    private readonly Grid[] _pages;
    private int _page;
    private bool _finished;
    private bool _languageReady;

    public WelcomeSetupWindow(MainWindow owner, AppConfig config)
    {
        InitializeComponent();
        _owner = owner;
        _config = config;
        Owner = owner;
        _steps = new[] { Step0, Step1, Step2 };
        _pages = new[] { Page0, Page1, Page2 };

        // Set the language before the handler is attached, so the restored value does not count as a change.
        LanguageBox.SelectedValue = Localizer.Language;
        LanguageBox.SelectionChanged += Language_Changed;

        // A setup that ran in another window (CNF keeps running after its dialog closes) is seen when this one is back.
        Activated += (_, _) => UpdateFooter();
        Loaded += (_, _) =>
        {
            // A screen smaller than 1280x720 (at this Windows scale) gets the largest size that fits.
            var area = SystemParameters.WorkArea;
            if (Width > area.Width) Width = area.Width;
            if (Height > area.Height) Height = area.Height;
            Localizer.Apply(this);
            ShowPage(0);
        };
        // Only Finish may close the window. Alt+F4 and the system menu are refused until then.
        Closing += (_, e) => { if (!_finished) e.Cancel = true; };
    }

    /// <summary>A page is complete when the next page may be reached.</summary>
    private bool PageComplete(int page) => page switch
    {
        0 => true,
        // The runner page: a Quick Play setup must be saved first.
        1 => _owner.QuickSetupSaved,
        _ => false,
    };

    private bool GameChosen => !string.IsNullOrWhiteSpace(_config.GameFolder) && !string.IsNullOrWhiteSpace(_config.GameExe);

    private void GoTo(int page)
    {
        if (page < 0 || page >= PageCount) return;
        // Forward moves stop at the first page that is not complete, so Set folder and exe must be done before How to use.
        for (var i = 0; i < page; i++)
            if (!PageComplete(i)) return;
        ShowPage(page);
    }

    private void ShowPage(int page)
    {
        _page = page;
        for (var i = 0; i < PageCount; i++)
            _pages[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
        UpdateSteps();
        UpdateFooter();
    }

    /// <summary>Steps up to the current page are blue.</summary>
    private void UpdateSteps()
    {
        for (var i = 0; i < PageCount; i++)
        {
            var reached = i <= _page;
            _steps[i].Background = ThemeBrushes.Get(reached ? "Accent.Blue" : "Surface.Elevated");
            _steps[i].BorderBrush = ThemeBrushes.Get(reached ? "Accent.Blue" : "Border.Strong");
            _steps[i].Foreground = ThemeBrushes.Get(reached ? "Text.OnAccent" : "Text.Secondary");
        }
    }

    private void UpdateFooter()
    {
        RecommendText.Visibility = _page == 0 && !GameChosen ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = _page == 0 ? Visibility.Collapsed : Visibility.Visible;
        NextButton.IsEnabled = _page != 1 || PageComplete(1);
        if (_page == PageCount - 1)
            NextButton.Content = Localizer.T("Finish");
        else if (_page == 0)
            NextButton.Content = Localizer.T(GameChosen ? "Next" : "Skip");
        else
            NextButton.Content = Localizer.T("Next");
    }

    private void Step_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var page)) GoTo(page);
    }

    private void Back_Click(object sender, RoutedEventArgs e) => GoTo(_page - 1);

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_page == PageCount - 1) Finish();
        else GoTo(_page + 1);
    }

    private void Finish()
    {
        _finished = true;
        _config.WelcomeSetupDone = true;
        _owner.SaveSetupProgress();
        DialogResult = true;
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedItem is not ComboBoxItem { Tag: string language }) return;
        // The launcher's own language changes too: Localizer updates every open window, this one included.
        _owner.SetupLanguage(language);
        UpdateFooter();
    }

    private void SelectGameFolder_Click(object sender, RoutedEventArgs e)
    {
        _owner.ChooseGameFolder(this);
        UpdateFooter();
    }

    private void SelectGameExe_Click(object sender, RoutedEventArgs e)
    {
        _owner.ChooseGameExe(this);
        UpdateFooter();
    }

    // The runner buttons set the runner up as if it had been picked in New Setup.
    private void RunnerChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag }) _owner.StartQuickSetupFromWelcome(tag, this);
        UpdateFooter();
    }

    private void OtherRunners_Click(object sender, RoutedEventArgs e)
    {
        _owner.ShowNewSetupFromWelcome(this);
        UpdateFooter();
    }
}
