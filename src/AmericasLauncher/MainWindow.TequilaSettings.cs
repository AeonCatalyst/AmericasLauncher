using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AmericasLauncher.Models;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>Tequila's Game Settings: the GameSetup options (the game folder stays on Settings).</summary>
public partial class MainWindow
{
    private void TequilaGameSettings_Click(object sender, RoutedEventArgs e) => ShowTequilaGameSettings();

    private void ShowTequilaGameSettings()
    {
        var values = TequilaSettings.LoadValues();
        var options = TequilaSettings.ReadIni(TequilaSettings.OptionsPath);
        var combos = new Dictionary<string, ComboBox>();
        var rows = new StackPanel();
        foreach (var field in TequilaSettings.Fields)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock
            {
                Text = field.Label, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                Foreground = ThemeBrushes.Get("Text.Body"), TextWrapping = TextWrapping.Wrap,
            });
            var combo = new ComboBox
            {
                ItemsSource = field.Choices.Select(c => c.Label).ToList(),
                SelectedIndex = Math.Max(0, Array.FindIndex(field.Choices, c => c.Value == values[field.Id])),
                MinWidth = 320,
            };
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            rows.Children.Add(row);
            combos[field.Id] = combo;
        }

        var safeguards = new CheckBox
        {
            Content = "Disable safeguards (unlock all)",
            IsChecked = !string.Equals(options.GetValueOrDefault("safeguards"), "on", StringComparison.OrdinalIgnoreCase)
                && options.ContainsKey("safeguards"),
            Margin = new Thickness(0, 14, 0, 0),
        };
        var fourK = new CheckBox
        {
            Content = "4K Output Test (fixed 4K, memory caps kept)",
            IsChecked = string.Equals(options.GetValueOrDefault("four_k_output_test"), "on", StringComparison.OrdinalIgnoreCase),
            Margin = new Thickness(0, 6, 0, 0),
        };
        var status = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 12, 0, 0),
            Foreground = ThemeBrushes.Get("Text.Muted"),
            Text = "Changes apply the next time the game starts.",
        };
        var save = new Button { Content = "Save", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 6, 18, 7), Margin = new Thickness(0, 14, 10, 0), IsDefault = true };
        var close = new Button { Content = "Close", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 6, 18, 7), Margin = new Thickness(0, 14, 0, 0), IsCancel = true };
        var window = new Window
        {
            Title = "Tequila game settings",
            Owner = this,
            Width = 620,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = ThemeBrushes.Get("Surface.Card"),
        };
        ThemeService.ApplyWindowTheme(window);

        save.Click += (_, _) =>
        {
            var chosen = TequilaSettings.Fields.ToDictionary(
                f => f.Id, f => f.Choices[combos[f.Id].SelectedIndex].Value, StringComparer.OrdinalIgnoreCase);
            try
            {
                // "Disable safeguards" checked means safeguards off.
                TequilaSettings.Save(chosen, safeguardsOn: safeguards.IsChecked != true, fourK: fourK.IsChecked == true);
                status.Text = "Saved. The new settings apply the next time the game starts.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                status.Text = "Could not save: " + ex.Message;
            }
        };
        close.Click += (_, _) => window.Close();

        window.Content = new ScrollViewer
        {
            MaxHeight = 680,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children =
                {
                    rows, safeguards, fourK, status,
                    new StackPanel { Orientation = Orientation.Horizontal, Children = { save, close } },
                },
            },
        };
        window.ShowDialog();
    }
}
