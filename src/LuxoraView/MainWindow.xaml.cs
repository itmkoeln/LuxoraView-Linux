using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using LuxoraView.Services;
using LuxoraView.Views;

namespace LuxoraView;

public partial class MainWindow : Window
{
    private readonly string? _startPath;
    private FullscreenWindow? _fs;
    private readonly IntPtr _startMonitor;

    public ViewerView Viewer { get; } = new();

    public MainWindow(string? startPath)
    {
        InitializeComponent();
        Loc.Apply(this);
        ApplyTransparency();
        _startPath = startPath;
        // Datei per Doppelklick/Explorer geöffnet: Fenster auf den Bildschirm des Explorers legen
        _startMonitor = startPath != null ? MonitorHelper.ExplorerMonitor() : IntPtr.Zero;
        ViewerHost.Content = Viewer;
        ApplySavedBounds();

        Viewer.TitleChanged += name =>
        {
            TitleText.Text = string.IsNullOrEmpty(name) ? "LuxoraView" : name + " – LuxoraView";
            Title = TitleText.Text;
            if (_fs != null) _fs.Title = Title;
        };
        Viewer.FullscreenToggleRequested += ToggleFullscreen;
        Viewer.FullscreenExitRequested += ExitFullscreen;

        PreviewKeyDown += (_, e) => { if (Viewer.HandleKey(e)) e.Handled = true; };
        StateChanged += (_, _) => UpdateMaximizeState();
        SourceInitialized += (_, _) =>
        {
            EnableDarkFrame();
            if (_startMonitor != IntPtr.Zero) MonitorHelper.PlaceOnMonitor(new WindowInteropHelper(this).Handle, _startMonitor);
        };
        Loaded += async (_, _) =>
        {
            Viewer.Focus();
            if (_startPath != null) await Viewer.OpenPathAsync(_startPath);
            Viewer.RestoreInfoPanel();
            _ = Viewer.MaybeShowTourAsync();
        };
        Closing += OnClosing;
    }

    /// <summary>Halbtransparentes Fenster (wie der Vollbildmodus): muss vor dem ersten Anzeigen gesetzt werden.</summary>
    private void ApplyTransparency()
    {
        var s = SettingsStore.Current;
        if (!s.WindowTransparency) return;
        byte a = (byte)(Math.Clamp(s.WindowBackdropOpacity, 0.3, 1.0) * 255);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        if (WindowChrome.GetWindowChrome(this) is { } chrome) chrome.GlassFrameThickness = new Thickness(0);
        TitleBar.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(a, 0x1D, 0x1F, 0x26));
        RootGrid.Clip = null;
    }

    /// <summary>Von einer weiteren gestarteten Instanz weitergereichte Datei öffnen und das Fenster nach vorn holen.</summary>
    public async Task OpenExternalAsync(string path)
    {
        var monitor = !string.IsNullOrEmpty(path) && _fs == null ? MonitorHelper.ExplorerMonitor() : IntPtr.Zero;
        if (!string.IsNullOrEmpty(path)) await Viewer.OpenPathAsync(path);
        var target = (Window?)_fs ?? this;
        if (target.WindowState == WindowState.Minimized) target.WindowState = WindowState.Normal;
        if (monitor != IntPtr.Zero)
        {
            // auf den Bildschirm des Explorers verschieben; ein maximiertes Fenster dafür kurz normalisieren
            bool max = WindowState == WindowState.Maximized;
            if (max) WindowState = WindowState.Normal;
            MonitorHelper.PlaceOnMonitor(new WindowInteropHelper(this).Handle, monitor);
            if (max) WindowState = WindowState.Maximized;
        }
        target.Show();
        target.Activate();
        target.Topmost = true; target.Topmost = _fs != null;   // Vordergrund erzwingen, im Vollbild bleibt Topmost an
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
        _fs.PreviewKeyDown += (_, e) => { if (Viewer.HandleKey(e)) e.Handled = true; };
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

    // ---------------------------------------------------------------- Fenster
    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaximizeState()
    {
        bool max = WindowState == WindowState.Maximized;
        BtnMax.Content = max ? "" : "";
        RootGrid.Margin = max ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
    }

    private void EnableDarkFrame()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int on = 1;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        }
        catch { }
    }

    private void ApplySavedBounds()
    {
        var s = SettingsStore.Current;
        if (!s.RememberWindow) return;
        if (!double.IsNaN(s.WindowLeft) && !double.IsNaN(s.WindowTop))
        {
            // nur wiederherstellen, wenn das Fenster noch sichtbar liegt
            if (s.WindowLeft > SystemParameters.VirtualScreenLeft - 50 && s.WindowTop > SystemParameters.VirtualScreenTop - 10 &&
                s.WindowLeft < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
                s.WindowTop < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = s.WindowLeft; Top = s.WindowTop;
            }
        }
        Width = Math.Max(MinWidth, s.WindowWidth);
        Height = Math.Max(MinHeight, s.WindowHeight);
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _fs?.AllowClose();
        var s = SettingsStore.Current;
        if (s.RememberWindow)
        {
            s.WindowMaximized = WindowState == WindowState.Maximized;
            var b = RestoreBounds;
            s.WindowLeft = b.Left; s.WindowTop = b.Top; s.WindowWidth = b.Width; s.WindowHeight = b.Height;
        }
        SettingsStore.Save();
        Viewer.Navigator.Dispose();
    }
}
