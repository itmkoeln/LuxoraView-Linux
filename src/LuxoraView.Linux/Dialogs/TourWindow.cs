using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>Kurze Einführung beim ersten Start (vier Seiten); erneut über Hilfe oder Menü.</summary>
public sealed class TourWindow : Window
{
    private int _page;
    private readonly TextBlock _title = new(), _text = new(), _counter = new();
    private readonly Button _back = new(), _next = new(), _skip = new();

    public TourWindow()
    {
        Classes.Add("dialog");
        Title = Loc.T("Einführung");
        Width = 540;
        Height = 340;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        IBrush accent = Application.Current?.TryFindResource("AccentHiBrush", out var ar) == true && ar is IBrush ab
            ? ab
            : Brushes.CornflowerBlue;
        IBrush dim = Application.Current?.TryFindResource("TextDimBrush", out var dr) == true && dr is IBrush db
            ? db
            : Brushes.Gray;

        _title.FontSize = 22;
        _title.FontWeight = FontWeight.SemiBold;
        _title.TextWrapping = TextWrapping.Wrap;
        _title.Foreground = accent;

        _text.FontSize = 15;
        _text.TextWrapping = TextWrapping.Wrap;
        _text.Margin = new Thickness(0, 14, 0, 0);

        _counter.Foreground = dim;
        _counter.VerticalAlignment = VerticalAlignment.Center;

        _skip.Content = Loc.T("Überspringen");
        _skip.Margin = new Thickness(0, 0, 8, 0);
        _skip.Click += (_, _) => Close();

        _back.Content = Loc.T("Zurück");
        _back.Margin = new Thickness(0, 0, 8, 0);
        _back.Click += (_, _) => { if (_page > 0) { _page--; Update(); } };

        _next.IsDefault = true;
        _next.Classes.Add("accent");
        _next.Click += (_, _) =>
        {
            if (_page >= HelpContent.Tour.Length - 1) { Close(); return; }
            _page++;
            Update();
        };

        var buttons = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(_skip);
        right.Children.Add(_back);
        right.Children.Add(_next);
        DockPanel.SetDock(right, Dock.Right);
        buttons.Children.Add(right);
        buttons.Children.Add(_counter);

        var top = new StackPanel();
        top.Children.Add(_title);
        top.Children.Add(_text);

        var root = new Grid { Margin = new Thickness(26) };
        root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.Children.Add(top);
        Grid.SetRow(buttons, 1);
        root.Children.Add(buttons);
        Content = root;
        Update();
    }

    private void Update()
    {
        var (title, text) = HelpContent.Tour[_page];
        _title.Text = Loc.T(title);
        _text.Text = Loc.T(text);
        _counter.Text = Loc.F("Seite {0} von {1}", _page + 1, HelpContent.Tour.Length);
        _back.IsEnabled = _page > 0;
        _next.Content = _page >= HelpContent.Tour.Length - 1 ? Loc.T("Los geht’s") : Loc.T("Weiter");
        _skip.IsVisible = _page < HelpContent.Tour.Length - 1;
    }
}
