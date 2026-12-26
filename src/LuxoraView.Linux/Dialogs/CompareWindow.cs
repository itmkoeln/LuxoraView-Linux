using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using LuxoraView.Services;
using LuxoraView.Views;

namespace LuxoraView.Dialogs;

/// <summary>
/// Vergleichsansicht: 2 bis 4 Bilder nebeneinander. Zoom und Verschieben laufen auf Wunsch synchron (gleicher Bildausschnitt, auch bei
/// verschiedenen Auflösungen). Pfeile schieben das Fenster durch die Liste, 2/3/4 ändert die Anzahl, Enter öffnet das aktive Bild im Viewer.
/// </summary>
public sealed class CompareWindow : Window
{
    private sealed class Pane
    {
        public Border Frame = null!;
        public TextBlock Header = null!, Message = null!;
        public ImageCanvas Canvas = null!;
        public string? Path;
        public string Detail = "";
    }

    private readonly List<string> _list;
    private readonly AppSettings _s = SettingsStore.Current;
    private readonly Grid _paneGrid = new();
    private readonly TextBlock _hint = new();
    private readonly List<Pane> _panes = new();
    private int _start, _count, _active, _gen;
    private bool _syncing;

    /// <summary>Datei, die mit Enter oder Doppelklick auf die Kopfzeile im Viewer geöffnet werden soll.</summary>
    public string? OpenPath { get; private set; }

    public CompareWindow(IReadOnlyList<string> files, int start)
    {
        _list = files.ToList();
        _start = Math.Clamp(start, 0, Math.Max(0, _list.Count - 1));
        _count = Math.Clamp(_s.CompareCount, 2, 4);
        _count = Math.Min(_count, _list.Count);

        Classes.Add("dialog");
        Title = Loc.T("Bilder vergleichen");
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 1280;
        Height = 760;
        WindowState = WindowState.Maximized;
        ShowInTaskbar = false;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.Children.Add(_paneGrid);

        _hint.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xB2));
        _hint.FontSize = 12;
        _hint.Margin = new Thickness(12, 6, 12, 6);
        _hint.TextTrimming = TextTrimming.CharacterEllipsis;
        var bar = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x1F, 0x26)), Child = _hint };
        Grid.SetRow(bar, 1);
        root.Children.Add(bar);
        Content = root;

        Opened += async (_, _) => { Focus(); await BuildAsync(); };
        Closed += (_, _) => { _s.CompareCount = _count; try { SettingsStore.Save(); } catch { } };
    }

    // ---------------------------------------------------------------- Aufbau
    private async Task BuildAsync()
    {
        int gen = ++_gen;
        if (_list.Count == 0) return;

        _count = Math.Min(Math.Clamp(_count, 2, 4), _list.Count);
        _start = Math.Clamp(_start, 0, Math.Max(0, _list.Count - _count));
        if (_active >= _count) _active = 0;

        _panes.Clear();
        _paneGrid.Children.Clear();
        _paneGrid.RowDefinitions.Clear();
        _paneGrid.ColumnDefinitions.Clear();

        int cols = _count == 4 ? 2 : _count;
        int rows = _count == 4 ? 2 : 1;
        for (int c = 0; c < cols; c++) _paneGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        for (int r = 0; r < rows; r++) _paneGrid.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));

        for (int i = 0; i < _count; i++)
        {
            var pane = MakePane(i);
            pane.Path = _list[_start + i];
            Grid.SetColumn(pane.Frame, i % cols);
            Grid.SetRow(pane.Frame, i / cols);
            _paneGrid.Children.Add(pane.Frame);
            _panes.Add(pane);
        }
        UpdateHint();
        UpdateActiveFrame();

        var loads = _panes.Select(p => LoadPaneAsync(p, gen)).ToList();
        await Task.WhenAll(loads);
        if (gen != _gen) return;
        foreach (var p in _panes) p.Canvas.FitToWindow();
        UpdateHeaders();
    }

    private Pane MakePane(int index)
    {
        var pane = new Pane();
        pane.Header = new TextBlock
        {
            Foreground = Brushes.White,
            FontSize = 13,
            Margin = new Thickness(10, 6, 10, 6),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        pane.Header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(pane.Header).Properties.IsLeftButtonPressed) return;
            SetActive(index);
            if (e.ClickCount == 2 && pane.Path != null)
            {
                OpenPath = pane.Path;
                Close();
            }
        };

        pane.Canvas = new ImageCanvas { AllowUpscaleToFit = true, Background = Brushes.Black };
        pane.Message = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xB2)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(20),
            IsHitTestVisible = false
        };

        var inner = new Grid();
        inner.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        inner.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        inner.Children.Add(pane.Header);

        var area = new Grid();
        area.Children.Add(pane.Canvas);
        area.Children.Add(pane.Message);
        Grid.SetRow(area, 1);
        inner.Children.Add(area);

        pane.Frame = new Border
        {
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Background = new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1A)),
            Child = inner,
            Margin = new Thickness(1)
        };
        pane.Canvas.AddHandler(InputElement.PointerPressedEvent, (_, _) => SetActive(index), RoutingStrategies.Tunnel);
        pane.Canvas.ZoomChanged += () => OnPaneViewChanged(pane);
        return pane;
    }

    private async Task LoadPaneAsync(Pane pane, int gen)
    {
        var path = pane.Path!;
        pane.Message.Text = Loc.T("Lädt …");
        try
        {
            var img = await ImageLoader.LoadAsync(path, CancellationToken.None);
            if (gen != _gen) return;
            if (img.IsVideo)
            {
                pane.Message.Text = Loc.T("Videos lassen sich nicht vergleichen.");
                pane.Detail = "";
                return;
            }
            if (img.Frames.Count == 0)
            {
                pane.Message.Text = Loc.T("Bild konnte nicht geladen werden");
                return;
            }
            pane.Canvas.SetImage(img.Frames[0], resetView: true);
            pane.Message.Text = "";
            long size = 0;
            try { size = new FileInfo(path).Length; } catch { }
            pane.Detail = $"{img.PixelWidth:N0} × {img.PixelHeight:N0} px · {FormatSize(size)}";
        }
        catch (Exception ex)
        {
            if (gen != _gen) return;
            pane.Message.Text = Loc.T("Bild konnte nicht geladen werden") + "\n" + ex.Message;
        }
    }

    private static string FormatSize(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.##} {u[i]}";
    }

    // ---------------------------------------------------------------- Zoom synchron
    private void OnPaneViewChanged(Pane source)
    {
        UpdateHeaders();
        if (_syncing || !_s.CompareSync || !source.Canvas.HasContent) return;
        _syncing = true;
        try
        {
            bool fit = source.Canvas.IsFit;
            var (zoom, focus) = source.Canvas.GetView();
            foreach (var p in _panes)
            {
                if (ReferenceEquals(p, source) || !p.Canvas.HasContent) continue;
                if (fit) p.Canvas.FitToWindow();
                else p.Canvas.SetView(zoom, focus);
            }
        }
        finally { _syncing = false; }
        UpdateHeaders();
    }

    private void UpdateHeaders()
    {
        foreach (var p in _panes)
        {
            if (p.Path == null) continue;
            string zoom = p.Canvas.HasContent ? $" · {p.Canvas.Zoom * 100:0} %" : "";
            p.Header.Text = Path.GetFileName(p.Path) + (p.Detail.Length > 0 ? "  ·  " + p.Detail : "") + zoom;
        }
    }

    private void SetActive(int index)
    {
        _active = Math.Clamp(index, 0, Math.Max(0, _panes.Count - 1));
        UpdateActiveFrame();
    }

    private void UpdateActiveFrame()
    {
        IBrush accent = Application.Current?.TryFindResource("AccentBrush", out var r) == true && r is IBrush b
            ? b
            : Brushes.DodgerBlue;
        for (int i = 0; i < _panes.Count; i++)
            _panes[i].Frame.BorderBrush = i == _active ? accent : Brushes.Transparent;
    }

    private void UpdateHint()
    {
        string sync = _s.CompareSync ? Loc.T("synchron") : Loc.T("getrennt");
        string nav = _list.Count > _count ? Loc.T("←/→ weiter · ") : "";
        string count = _list.Count > 2 ? Loc.T("2/3/4 Anzahl · ") : "";
        _hint.Text = Loc.F("Z Zoom {0} · 0 einpassen · 1 100 % · {1}{2}Enter im Viewer öffnen · Esc schließen", sync, count, nav);
    }

    // ---------------------------------------------------------------- Tastatur
    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Z: case Key.S:
                _s.CompareSync = !_s.CompareSync;
                UpdateHint();
                if (_s.CompareSync && _panes.Count > 0)
                    OnPaneViewChanged(_panes[Math.Clamp(_active, 0, _panes.Count - 1)]);
                break;
            case Key.D0: case Key.NumPad0: case Key.F:
                _syncing = true;
                try { foreach (var p in _panes) p.Canvas.FitToWindow(); } finally { _syncing = false; }
                UpdateHeaders();
                break;
            case Key.D1: case Key.NumPad1:
                _syncing = true;
                try { foreach (var p in _panes) p.Canvas.ActualSize(); } finally { _syncing = false; }
                UpdateHeaders();
                break;
            case Key.Add: case Key.OemPlus: ZoomAll(1.25); break;
            case Key.Subtract: case Key.OemMinus: ZoomAll(1 / 1.25); break;
            case Key.D2 or Key.NumPad2: await SetCountAsync(2); break;
            case Key.D3 or Key.NumPad3: await SetCountAsync(3); break;
            case Key.D4 or Key.NumPad4: await SetCountAsync(4); break;
            case Key.Right or Key.PageDown or Key.Down:
                if (_start + _count < _list.Count) { _start++; await BuildAsync(); }
                break;
            case Key.Left or Key.PageUp or Key.Up:
                if (_start > 0) { _start--; await BuildAsync(); }
                break;
            case Key.Enter:
                if (_active < _panes.Count && _panes[_active].Path != null)
                {
                    OpenPath = _panes[_active].Path;
                    Close();
                }
                break;
            default: e.Handled = false; break;
        }
    }

    private void ZoomAll(double factor)
    {
        _syncing = true;
        try { foreach (var p in _panes) p.Canvas.ZoomBy(factor); } finally { _syncing = false; }
        UpdateHeaders();
    }

    private async Task SetCountAsync(int n)
    {
        n = Math.Min(n, _list.Count);
        if (n < 2 || n == _count) return;
        _count = n;
        await BuildAsync();
    }
}
