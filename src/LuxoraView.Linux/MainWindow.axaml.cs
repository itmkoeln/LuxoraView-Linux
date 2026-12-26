using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using LuxoraView.Services;
using LuxoraView.Views;

namespace LuxoraView;

public partial class MainWindow : Window
{
    private readonly string? _startPath;
    private FullscreenWindow? _fs;
    private PixelPoint? _normalPos;
    private Size? _normalSize;
    private Screen? _lastScreen;

    public ViewerView Viewer { get; } = new();

    public MainWindow() : this(null) { }

    public MainWindow(string? startPath)
    {
        InitializeComponent();
        Loc.Apply(this);
        ApplyTransparency();
        _startPath = startPath;
        ViewerHost.Content = Viewer;
        ApplySavedBounds();

        Viewer.TitleChanged += name =>
        {
            Title = string.IsNullOrEmpty(name) ? "LuxoraView" : name + " – LuxoraView";
            if (_fs != null) _fs.Title = Title;
        };
        Viewer.FullscreenToggleRequested += ToggleFullscreen;
        Viewer.FullscreenExitRequested += ExitFullscreen;

        AddHandler(KeyDownEvent, (_, e) => { if (Viewer.HandleKey(e)) e.Handled = true; }, RoutingStrategies.Tunnel);

        PositionChanged += (_, _) =>
        {
            TrackNormalBounds();
            CheckMonitorChanged();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ClientSizeProperty || e.Property == WindowStateProperty)
                TrackNormalBounds();
        };

        Opened += async (_, _) =>
        {
            _lastScreen = MonitorHelper.CurrentScreen(this);
            Viewer.Focus();
            if (_startPath != null) await Viewer.OpenPathAsync(_startPath);
            Viewer.RestoreInfoPanel();
            _ = Viewer.MaybeShowTourAsync();
        };
        Closing += OnClosing;
    }

    /// <summary>Halbtransparentes Fenster (benötigt Compositor): Fallback ist ein deckender Hintergrund.</summary>
    private void ApplyTransparency()
    {
        var s = SettingsStore.Current;
        if (!s.WindowTransparency) return;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None };
        Background = Brushes.Transparent;
    }

    private void TrackNormalBounds()
    {
        if (WindowState != WindowState.Normal) return;
        _normalPos = Position;
        if (ClientSize.Width >= MinWidth && ClientSize.Height >= MinHeight)
            _normalSize = ClientSize;
    }

    private void CheckMonitorChanged()
    {
        var cur = MonitorHelper.CurrentScreen(this);
        if (cur == null || Equals(cur.DisplayName, _lastScreen?.DisplayName) && cur.Bounds == _lastScreen?.Bounds) return;
        _lastScreen = cur;
        _ = Viewer.OnMonitorChangedAsync();
    }

    /// <summary>Von einer weiteren gestarteten Instanz weitergereichte Datei öffnen und das Fenster nach vorn holen.</summary>
    public async Task OpenExternalAsync(string path)
    {
        if (!string.IsNullOrEmpty(path)) await Viewer.OpenPathAsync(path);
        var target = (Window?)_fs ?? this;
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        target.Show();
        target.Activate();
        target.Focus();
        Viewer.Focus();
    }

    // ---------------------------------------------------------------- Vollbild
    public void ToggleFullscreen()
    {
        if (_fs == null) EnterFullscreen(); else ExitFullscreen();
    }

    private void EnterFullscreen()
    {
        if (_fs != null) return;
        _fs = new FullscreenWindow(this) { Title = Title };
        _fs.AddHandler(KeyDownEvent, (_, e) => { if (Viewer.HandleKey(e)) e.Handled = true; }, RoutingStrategies.Tunnel);
        ViewerHost.Content = null;
        _fs.Content = Viewer;
        Viewer.SetFullscreenMode(true);
        _fs.Show();
        Hide();
        _fs.Activate();
        Viewer.Focus();
    }

    private void ExitFullscreen()
    {
        if (_fs == null) return;
        var fs = _fs;
        _fs = null;
        Viewer.SetFullscreenMode(false);
        fs.Content = null;
        ViewerHost.Content = Viewer;
        fs.AllowClose();
        fs.Close();
        Show();
        Activate();
        Viewer.Focus();
    }

    // ---------------------------------------------------------------- Fenstergröße / -position
    private void ApplySavedBounds()
    {
        var s = SettingsStore.Current;
        if (!s.RememberWindow) return;

        double w = Math.Max(MinWidth, double.IsNaN(s.WindowWidth) ? 1280 : s.WindowWidth);
        double h = Math.Max(MinHeight, double.IsNaN(s.WindowHeight) ? 820 : s.WindowHeight);
        Width = w;
        Height = h;

        if (!double.IsNaN(s.WindowLeft) && !double.IsNaN(s.WindowTop))
        {
            var pos = new PixelPoint((int)Math.Round(s.WindowLeft), (int)Math.Round(s.WindowTop));
            if (MonitorHelper.IsPositionVisible(this, pos, new Size(w, h)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = pos;
                _normalPos = pos;
            }
        }
        _normalSize = new Size(w, h);
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        _fs?.AllowClose();
        _fs?.Close();
        var s = SettingsStore.Current;
        if (s.RememberWindow)
        {
            s.WindowMaximized = WindowState == WindowState.Maximized;
            var pos = _normalPos ?? Position;
            var size = _normalSize ?? ClientSize;
            s.WindowLeft = pos.X;
            s.WindowTop = pos.Y;
            if (size.Width >= MinWidth) s.WindowWidth = size.Width;
            if (size.Height >= MinHeight) s.WindowHeight = size.Height;
        }
        SettingsStore.Save();
        Viewer.Navigator.Dispose();
    }
}
