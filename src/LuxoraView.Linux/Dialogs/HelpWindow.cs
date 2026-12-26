using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>Hilfe: Kurzanleitung und Übersicht aller Tastenkürzel (fünf Sprachen über <see cref="Loc"/>).</summary>
public sealed class HelpWindow : Window
{
    /// <summary>Wird gesetzt, wenn der Benutzer „Einführung zeigen“ wählt.</summary>
    public bool ShowTourRequested { get; private set; }

    public HelpWindow(bool shortcutsFirst = true)
    {
        Classes.Add("dialog");
        Title = Loc.T("Hilfe");
        Width = 760;
        Height = 700;
        MinWidth = 520;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        IBrush accent = Application.Current?.TryFindResource("AccentHiBrush", out var ar) == true && ar is IBrush ab
            ? ab
            : Brushes.CornflowerBlue;
        IBrush textBrush = Application.Current?.TryFindResource("TextBrush", out var tr) == true && tr is IBrush tb
            ? tb
            : Brushes.White;

        var tabs = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };

        // ---- Tastenkürzel
        var sc = new StackPanel { Margin = new Thickness(6, 10, 14, 10) };
        foreach (var (group, items) in HelpContent.Shortcuts)
        {
            sc.Children.Add(new TextBlock
            {
                Text = Loc.T(group),
                FontSize = 15,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 14, 0, 6),
                Foreground = accent
            });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            int row = 0;
            foreach (var (desc, keys) in items)
            {
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var d = new TextBlock
                {
                    Text = Loc.T(desc),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 16, 3),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var k = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 2, 0, 2),
                    Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
                    Child = new TextBlock
                    {
                        Text = TranslateKeys(keys),
                        FontFamily = new FontFamily("DejaVu Sans Mono, Liberation Mono, Consolas, monospace"),
                        FontSize = 12.5
                    }
                };
                Grid.SetRow(d, row);
                Grid.SetRow(k, row);
                Grid.SetColumn(k, 1);
                grid.Children.Add(d);
                grid.Children.Add(k);
                row++;
            }
            sc.Children.Add(grid);
        }
        var scTab = new TabItem
        {
            Header = Loc.T("Tastenkürzel"),
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = sc }
        };

        // ---- Kurzanleitung
        var gd = new StackPanel { Margin = new Thickness(6, 10, 14, 10) };
        foreach (var (title, text) in HelpContent.Guide)
        {
            gd.Children.Add(new TextBlock
            {
                Text = Loc.T(title),
                FontSize = 15,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 14, 0, 4),
                Foreground = accent
            });
            gd.Children.Add(new TextBlock
            {
                Text = Loc.T(text),
                TextWrapping = TextWrapping.Wrap,
                Foreground = textBrush
            });
        }
        var gdTab = new TabItem
        {
            Header = Loc.T("Kurzanleitung"),
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = gd }
        };

        if (shortcutsFirst) { tabs.Items.Add(scTab); tabs.Items.Add(gdTab); }
        else { tabs.Items.Add(gdTab); tabs.Items.Add(scTab); }

        var tour = new Button { Content = Loc.T("Einführung zeigen"), Margin = new Thickness(0, 0, 8, 0) };
        tour.Click += (_, _) => { ShowTourRequested = true; Close(); };
        var close = new Button { Content = Loc.T("Schließen"), IsDefault = true, IsCancel = true };
        close.Classes.Add("accent");
        close.Click += (_, _) => Close();

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        buttons.Children.Add(tour);
        buttons.Children.Add(close);

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.Children.Add(tabs);
        Grid.SetRow(buttons, 1);
        root.Children.Add(buttons);
        Content = root;
    }

    /// <summary>Übersetzt nur die deutschen Tastennamen („Strg“, „Umschalt“, „Entf“, „Leertaste“, „Mausrad“ …); Zeichen und Buchstaben bleiben.</summary>
    private static string TranslateKeys(string keys)
    {
        var parts = keys.Split("  ");
        return string.Join("   ", parts.Select(p => string.Join("+", p.Split('+').Select(x => Loc.T(x)))));
    }
}
