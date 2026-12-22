// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Models;

namespace AmericasLauncher.Controls;

public partial class LaunchGameCard : Button
{
    internal RunnerCard Runner { get; }
    internal event Action<RunnerCard>? FavoriteClicked;
    private readonly string _portraitKey;
    private bool _hasPortrait;

    // Most cards use their title for accessibility and their runner ID for the portrait.
    // LMB displays an abbreviation, but screen readers should announce the full name.
    private sealed record CardAppearance(string Title, string Description, string? PortraitKey = null,
        string? NewBadgeKey = null, string? AutomationName = null);

    private const string LmbFullName = "Larp More Better";
    private static readonly Dictionary<RunnerId, CardAppearance> Appearances = new()
    {
        [RunnerId.Vodka] = new("Vodka", "Vodka - Nvidia Only", NewBadgeKey: "vodka"),
        [RunnerId.VodkaRdna] = new("Vodka-RDNA", "Vodka - AMD Radeon", NewBadgeKey: "vodkardna"),
        [RunnerId.Bogdy] = new("VIctory - Bogdy", "Best with AMD", PortraitKey: "foxhound"),
        [RunnerId.Lmb] = new("LMB", LmbFullName, PortraitKey: "revictory", AutomationName: LmbFullName)
    };

    internal LaunchGameCard(RunnerCard runner)
    {
        InitializeComponent();
        Runner = runner;
        var appearance = AppearanceFor(runner);
        TitleText.Text = appearance.Title;
        DescriptionText.Text = appearance.Description;
        AutomationProperties.SetName(this, appearance.AutomationName ?? appearance.Title);
        if (appearance.NewBadgeKey is { } key)
        {
            NewBadge.Tag = "new:" + key;
            NewBadge.Visibility = Visibility.Visible;
        }
        _portraitKey = appearance.PortraitKey ?? runner.Definition.Id.Value;
    }

    // Without cover art the status icon fills the tile. With a portrait the same
    // icon and tint form a small badge in the bottom corner.
    internal void ApplyCoverArt()
    {
        if (CoverPortraits.Brush(_portraitKey) is not { } portrait) return;
        _hasPortrait = true;
        Tile.Width = Tile.Height = 44;
        TileBackground.Background = portrait;
        StatusBadge.Width = StatusBadge.Height = 18;
        StatusBadge.HorizontalAlignment = HorizontalAlignment.Right;
        StatusBadge.VerticalAlignment = VerticalAlignment.Bottom;
        StatusBadge.Margin = new Thickness(0, 0, -4, -4);
        BadgeBackground.Visibility = Visibility.Visible;
        Tint.Margin = new Thickness(2);
        Tint.CornerRadius = new CornerRadius(7);
        Tint.Opacity = 0.55;
        Icon.FontSize = 9;
    }

    internal void SetStatus(bool selected, bool installed, bool hasUpdate)
    {
        // CnfVariantCard and the star style both use this tag to highlight the current card.
        Tag = selected ? "Selected" : null;
        if (installed) Tint.SetResourceReference(Border.BackgroundProperty, hasUpdate ? "Status.Warning" : "Status.Success");
        else Tint.Background = Brushes.Transparent;
        TileBackground.Opacity = !installed && _hasPortrait ? 0.6 : 1;

        Icon.Text = !installed ? "\uE896" : hasUpdate ? "\uE895" : "\uE73E";
        Icon.SetResourceReference(TextBlock.ForegroundProperty, installed ? "Text.Heading" : "Text.Muted");
    }

    private void Star_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // Keep the click from opening the runner as well.
        FavoriteClicked?.Invoke(Runner);
    }

    internal void SetFavorite(bool favorite)
    {
        Star.DataContext = favorite;
        StarGlyph.Text = favorite ? "\uE735" : "\uE734";
        Star.ToolTip = favorite ? "Remove from favourites" : "Add to favourites";
    }

    private static CardAppearance AppearanceFor(RunnerCard runner)
    {
        if (Appearances.TryGetValue(runner.Definition.Id, out var appearance)) return appearance;
        if (runner.Cnf is { } cnf)
            return new(RunnerRegistry.CnfDisplayName(cnf), RunnerRegistry.CnfCardDescription(cnf),
                PortraitKey: RunnerRegistry.CnfShortcutId(cnf));

        var profile = runner.Profile ?? throw new ArgumentException("Missing runner card text.", nameof(runner));
        return new(profile.Name, profile.Author);
    }
}
