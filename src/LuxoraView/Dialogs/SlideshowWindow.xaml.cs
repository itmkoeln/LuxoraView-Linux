using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// Diashow im eigenen schwarzen Vollbildfenster auf dem gewählten Bildschirm: Überblenden, Schieben, Zoom/Schwenk oder Schnitt,
/// Bildinfos, Bedienleiste bei Mausbewegung, Medientasten. Videos und animierte Dateien laufen bis zum Ende.
/// Die Einstellungen werden live in die gespeicherten Einstellungen geschrieben.
/// </summary>
public partial class SlideshowWindow : Window
{
    public static readonly (string Code, string Text)[] Transitions =
    {
        ("fade", "Überblenden"), ("slide", "Schieben"), ("kenburns", "Zoom und Schwenk (Ken Burns)"), ("cut", "Hart schneiden")
    };

    private sealed class Slot
    {
        public Grid Root = null!, Zoom = null!;
        public Image Img = null!;
        public MediaElement Vid = null!;
        public TranslateTransform Slide = null!;
        public ScaleTransform Scale = null!;
        public TranslateTransform Pan = null!;
    }

    private readonly IReadOnlyList<string> _files;
    private readonly MonitorHelper.MonitorInfo _monitor;
    private readonly AppSettings _s = SettingsStore.Current;
    private readonly Slot[] _slots = new Slot[2];
    private readonly DispatcherTimer _advance = new();
    private readonly DispatcherTimer _frames = new();
    private readonly DispatcherTimer _barHide = new() { Interval = TimeSpan.FromMilliseconds(2500) };
    private readonly Dictionary<string, PhotoInfo.Info> _infoCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _rnd = new();

    private List<int> _order = new();
    private int _pos;
    private int _front;                 // Index des sichtbaren Slots
    private bool _trans;                // Übergang läuft
    private Slot? _transFrom, _transTo;
    private int _gen;
    private bool _paused, _infoHidden, _closing;
    private LoadedImage? _cur;
    private int _frameIndex, _frameLoops;
    private Point _lastMouse;
    private Task<LoadedImage>? _preload;
    private string? _preloadPath;

    /// <summary>Index (in der Dateiliste) des zuletzt gezeigten Bildes, damit der Viewer dort weitermacht.</summary>
    public int LastIndex { get; private set; } = -1;

    internal SlideshowWindow(IReadOnlyList<string> files, int startIndex, MonitorHelper.MonitorInfo monitor)
    {
        InitializeComponent();
        Loc.Apply(this);
        _files = files;
        _monitor = monitor;

        _slots[0] = new Slot { Root = SlotA, Zoom = ZoomA, Img = ImgA, Vid = VidA };
        _slots[1] = new Slot { Root = SlotB, Zoom = ZoomB, Img = ImgB, Vid = VidB };
        foreach (var sl in _slots)
        {
            sl.Slide = (TranslateTransform)sl.Root.RenderTransform;
            var g = (TransformGroup)sl.Zoom.RenderTransform;
            sl.Scale = (ScaleTransform)g.Children[0];
            sl.Pan = (TranslateTransform)g.Children[1];
        }

        BuildOrder(Math.Clamp(startIndex, 0, files.Count - 1));

        // Fenster zunächst grob auf den Zielbildschirm; die genaue Pixelgröße setzt Place()
        Left = monitor.Bounds.Left; Top = monitor.Bounds.Top; Width = monitor.Width; Height = monitor.Height;
        SourceInitialized += (_, _) =>
        {
            Place();
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WndProc);
        };
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Place));
        ContentRendered += (_, _) => Place();
        Loaded += async (_, _) =>
        {
            Activate(); Focus();
            UpdateBar();
            ShowBar();
            await ShowAsync(_pos, 0);
        };

        _advance.Tick += async (_, _) => { _advance.Stop(); await StepAsync(1); };
        _frames.Tick += OnFrameTick;
        _barHide.Tick += (_, _) => HideBar();
        MouseMove += OnMouseMoveShowBar;
        MouseWheel += async (_, e) => { await StepAsync(e.Delta > 0 ? -1 : 1); e.Handled = true; };
    }

    // ---------------------------------------------------------------- Fenster / Bildschirm
    private void Place()
    {
        try
        {
            var h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var b = _monitor.Bounds;
            Native.SetWindowPos(h, new IntPtr(-1), b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top, Native.SWP_NOACTIVATE);
        }
        catch { }
    }

    private const int WM_APPCOMMAND = 0x0319;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_APPCOMMAND) return IntPtr.Zero;
        int cmd = (int)((lParam.ToInt64() >> 16) & 0x0FFF);
        switch (cmd)
        {
            case 14: _ = Dispatcher.InvokeAsync(TogglePause); break;                 // Wiedergabe/Pause
            case 46: _ = Dispatcher.InvokeAsync(() => SetPaused(false)); break;      // Wiedergabe
            case 47: _ = Dispatcher.InvokeAsync(() => SetPaused(true)); break;       // Pause
            case 11: _ = Dispatcher.InvokeAsync(() => StepAsync(1)); break;          // nächster Titel
            case 12: _ = Dispatcher.InvokeAsync(() => StepAsync(-1)); break;         // vorheriger Titel
            case 13: _ = Dispatcher.InvokeAsync(Close); break;                       // Stopp
            default: return IntPtr.Zero;
        }
        handled = true;
        return new IntPtr(1);
    }

    // ---------------------------------------------------------------- Reihenfolge
    private void BuildOrder(int startFileIndex)
    {
        int n = _files.Count;
        _order = Enumerable.Range(0, n).ToList();
        if (_s.SlideshowShuffle)
        {
            Shuffle(_order);
            int at = _order.IndexOf(startFileIndex);
            (_order[0], _order[at]) = (_order[at], _order[0]);
            _pos = 0;
        }
        else _pos = startFileIndex;
    }

    private void Shuffle(List<int> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _rnd.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private int CurrentFileIndex => _order[Math.Clamp(_pos, 0, _order.Count - 1)];

    /// <summary>Eine Position vor/zurück; am Ende je nach Einstellung von vorn (bei Zufall neu gemischt) oder beenden.</summary>
    private async Task StepAsync(int delta)
    {
        if (_closing) return;
        int n = _order.Count;
        int target = _pos + delta;
        if (target >= n)
        {
            if (!_s.SlideshowLoop) { Close(); return; }
            if (_s.SlideshowShuffle)
            {
                int last = _order[n - 1];
                Shuffle(_order);
                if (n > 1 && _order[0] == last) (_order[0], _order[1]) = (_order[1], _order[0]);
            }
            target = 0;
        }
        else if (target < 0)
        {
            if (!_s.SlideshowLoop) return;
            target = n - 1;
        }
        await ShowAsync(target, delta >= 0 ? 1 : -1);
    }

    // ---------------------------------------------------------------- Laden und Anzeigen
    private Task<LoadedImage> GetLoad(string path)
    {
        if (_preload != null && string.Equals(_preloadPath, path, StringComparison.OrdinalIgnoreCase))
        {
            var t = _preload; _preload = null; _preloadPath = null;
            return t;
        }
        return ImageLoader.LoadAsync(path, CancellationToken.None);
    }

    private void StartPreload()
    {
        int n = _order.Count;
        int next = _pos + 1 < n ? _pos + 1 : (_s.SlideshowLoop && !_s.SlideshowShuffle ? 0 : -1);
        if (next < 0) return;
        var path = _files[_order[next]];
        if (string.Equals(path, _preloadPath, StringComparison.OrdinalIgnoreCase)) return;
        _preloadPath = path;
        _preload = ImageLoader.LoadAsync(path, CancellationToken.None);
        _preload.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }

    private async Task ShowAsync(int pos, int dir)
    {
        int gen = ++_gen;
        _advance.Stop();
        _pos = pos;

        LoadedImage? img = null;
        int n = _order.Count;
        for (int tries = 0; tries < Math.Min(n, 6) && img == null; tries++)
        {
            var path = _files[_order[_pos]];
            try { img = await GetLoad(path); }
            catch { img = null; }
            if (gen != _gen || _closing) return;
            if (img == null || (!img.IsVideo && img.Frames.Count == 0))
            {
                img = null;
                _pos = (_pos + 1) % n;       // nicht ladbare Datei überspringen
            }
        }
        if (img == null) { Close(); return; }

        Present(img, dir, gen);
        StartPreload();
    }

    private double DisplaySeconds(LoadedImage img)
    {
        double t = Math.Clamp(_s.SlideshowSeconds, 1, 600);
        if (img.Frames.Count > 1 && img.Delays.Count > 0)
        {
            double cycle = img.Delays.Sum(d => d.TotalSeconds) * (img.LoopCount > 0 ? img.LoopCount : 1);
            t = Math.Max(t, Math.Min(cycle, 300));   // Animation bis zum Ende laufen lassen
        }
        return t;
    }

    private void Present(LoadedImage img, int dir, int gen)
    {
        CompleteTransition();
        var front = _slots[_front];
        int backIndex = 1 - _front;
        var back = _slots[backIndex];
        bool first = _cur == null;
        _cur = img;
        LastIndex = CurrentFileIndex;

        PrepareSlot(back, img);
        Panel.SetZIndex(front.Root, 1);
        Panel.SetZIndex(back.Root, 2);
        UpdateInfo(img.Path, gen);

        string mode = _s.SlideshowTransition;
        if (first && mode == "slide") mode = "fade";
        bool animated = img.IsVideo || img.Frames.Count > 1;
        double seconds = img.IsVideo ? 0 : DisplaySeconds(img);

        _transFrom = front; _transTo = back; _trans = true;
        void Done() { if (_trans && ReferenceEquals(_transTo, back)) CompleteTransition(); }

        switch (mode)
        {
            case "cut":
                back.Root.Opacity = 1;
                Done();
                break;

            case "slide":
            {
                double w = Math.Max(ActualWidth, 200) * dir;
                back.Root.Opacity = 1;
                var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
                var inAnim = new DoubleAnimation(w, 0, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease };
                inAnim.Completed += (_, _) => Done();
                var outAnim = new DoubleAnimation(0, -w, TimeSpan.FromMilliseconds(650)) { EasingFunction = ease };
                back.Slide.BeginAnimation(TranslateTransform.XProperty, inAnim);
                front.Slide.BeginAnimation(TranslateTransform.XProperty, outAnim);
                break;
            }

            default:   // fade und kenburns: weich überblenden
            {
                double ms = mode == "kenburns" ? 900 : 700;
                back.Root.Opacity = 0;
                var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms));
                fade.Completed += (_, _) => Done();
                back.Root.BeginAnimation(OpacityProperty, fade);
                if (mode == "kenburns" && !animated) StartKenBurns(back, seconds + 1);
                break;
            }
        }

        // Wiedergabe der neuen Datei
        if (img.IsVideo)
        {
            // Ende kommt über MediaEnded
        }
        else
        {
            if (img.Frames.Count > 1 && img.Delays.Count > 0)
            {
                _frameIndex = 0; _frameLoops = 0;
                _frames.Interval = img.Delays[0];
                if (!_paused) _frames.Start();
            }
            else _frames.Stop();
            _advance.Interval = TimeSpan.FromSeconds(seconds);
            if (!_paused) _advance.Start();
        }
        if (img.IsVideo) _frames.Stop();
    }

    private void StartKenBurns(Slot slot, double seconds)
    {
        bool zoomIn = _rnd.Next(2) == 0;
        double s0 = zoomIn ? 1.0 : 1.12, s1 = zoomIn ? 1.12 : 1.0;
        double w = Math.Max(ActualWidth, 200), h = Math.Max(ActualHeight, 200);
        double dx = (_rnd.NextDouble() - 0.5) * 0.05 * w, dy = (_rnd.NextDouble() - 0.5) * 0.05 * h;
        var d = TimeSpan.FromSeconds(Math.Max(2, seconds));
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        slot.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(s0, s1, d) { EasingFunction = ease });
        slot.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(s0, s1, d) { EasingFunction = ease });
        slot.Pan.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-dx, dx, d) { EasingFunction = ease });
        slot.Pan.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-dy, dy, d) { EasingFunction = ease });
    }

    private static void ResetSlot(Slot sl)
    {
        sl.Root.BeginAnimation(OpacityProperty, null);
        sl.Slide.BeginAnimation(TranslateTransform.XProperty, null);
        sl.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        sl.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        sl.Pan.BeginAnimation(TranslateTransform.XProperty, null);
        sl.Pan.BeginAnimation(TranslateTransform.YProperty, null);
        sl.Slide.X = 0; sl.Scale.ScaleX = 1; sl.Scale.ScaleY = 1; sl.Pan.X = 0; sl.Pan.Y = 0;
    }

    private static void ClearSlot(Slot sl)
    {
        try { sl.Vid.Stop(); } catch { }
        sl.Vid.Source = null;
        sl.Vid.Visibility = Visibility.Collapsed;
        sl.Img.Source = null;
    }

    private void PrepareSlot(Slot sl, LoadedImage img)
    {
        ResetSlot(sl);
        sl.Root.Opacity = 0;
        sl.Root.Visibility = Visibility.Visible;
        if (img.IsVideo)
        {
            sl.Img.Source = null;
            sl.Vid.Visibility = Visibility.Visible;
            sl.Vid.Source = img.VideoUri;
            sl.Vid.Play();
            if (_paused) sl.Vid.Pause();
        }
        else
        {
            sl.Vid.Stop(); sl.Vid.Source = null; sl.Vid.Visibility = Visibility.Collapsed;
            sl.Img.Source = img.Frames[0];
        }
    }

    /// <summary>Beendet einen laufenden Übergang sofort: neuer Slot vorn, alter Slot geleert.</summary>
    private void CompleteTransition()
    {
        if (!_trans || _transFrom == null || _transTo == null) return;
        _trans = false;
        var from = _transFrom; var to = _transTo;
        // Slide/Opacity des neuen Slots festschreiben, Ken-Burns bleibt (läuft auf Zoom/Pan)
        to.Root.BeginAnimation(OpacityProperty, null);
        to.Slide.BeginAnimation(TranslateTransform.XProperty, null);
        to.Root.Opacity = 1; to.Slide.X = 0;
        ResetSlot(from);
        from.Root.Visibility = Visibility.Collapsed;
        ClearSlot(from);
        _front = Array.IndexOf(_slots, to);
        _transFrom = _transTo = null;
    }

    private Slot ActiveSlot => _trans && _transTo != null ? _transTo : _slots[_front];

    // ---------------------------------------------------------------- Animierte Dateien, Videos
    private void OnFrameTick(object? sender, EventArgs e)
    {
        var img = _cur;
        if (img == null || img.Frames.Count < 2) { _frames.Stop(); return; }
        _frameIndex++;
        if (_frameIndex >= img.Frames.Count)
        {
            _frameIndex = 0; _frameLoops++;
            if (img.LoopCount > 0 && _frameLoops >= img.LoopCount) { _frames.Stop(); return; }
        }
        ActiveSlot.Img.Source = img.Frames[_frameIndex];
        _frames.Interval = _frameIndex < img.Delays.Count ? img.Delays[_frameIndex] : TimeSpan.FromMilliseconds(100);
    }

    private async void OnMediaEnded(object sender, RoutedEventArgs e)
    {
        if (_closing || _cur?.IsVideo != true || !ReferenceEquals(sender, ActiveSlot.Vid)) return;
        if (_paused) return;
        await StepAsync(1);
    }

    private async void OnMediaFailed(object? sender, ExceptionRoutedEventArgs e)
    {
        if (_closing || _cur?.IsVideo != true || !ReferenceEquals(sender, ActiveSlot.Vid)) return;
        int gen = _gen;
        await Task.Delay(1500);
        if (gen == _gen && !_closing && !_paused) await StepAsync(1);
    }

    // ---------------------------------------------------------------- Pause
    private void TogglePause() => SetPaused(!_paused);

    private void SetPaused(bool pause)
    {
        if (_paused == pause) return;
        _paused = pause;
        var sl = ActiveSlot;
        if (pause)
        {
            _advance.Stop(); _frames.Stop();
            if (_cur?.IsVideo == true) { try { sl.Vid.Pause(); } catch { } }
        }
        else if (_cur != null)
        {
            if (_cur.IsVideo) { try { sl.Vid.Play(); } catch { } }
            else
            {
                if (_cur.Frames.Count > 1) _frames.Start();
                _advance.Interval = TimeSpan.FromSeconds(DisplaySeconds(_cur));
                _advance.Start();
            }
        }
        UpdateBar();
    }

    // ---------------------------------------------------------------- Bildinfos
    private async void UpdateInfo(string path, int gen)
    {
        bool name = _s.SlideshowShowName, date = _s.SlideshowShowDate, cam = _s.SlideshowShowCamera, counter = _s.SlideshowShowCounter;
        PhotoInfo.Info? info = null;
        if (date || cam)
        {
            if (!_infoCache.TryGetValue(path, out var cached))
            {
                try { cached = await Task.Run(() => PhotoInfo.Read(path)); } catch { cached = new PhotoInfo.Info(null, ""); }
                _infoCache[path] = cached;
            }
            info = cached;
        }
        if (gen != _gen || _closing) return;

        string l1 = name ? Path.GetFileName(path) : "";
        string l2 = date && info?.Taken is { } d ? d.ToString("D") : "";
        string l3 = cam ? info?.Camera ?? "" : "";
        if (l1.Length == 0 && l2.Length > 0) { l1 = l2; l2 = ""; }
        if (l2.Length == 0 && l3.Length > 0) { l2 = l3; l3 = ""; }
        InfoLine1.Text = l1; InfoLine2.Text = l2; InfoLine3.Text = l3;
        InfoLine1.Visibility = l1.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InfoLine2.Visibility = l2.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InfoLine3.Visibility = l3.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        InfoBox.Visibility = !_infoHidden && l1.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        CounterText.Text = Loc.F("Bild {0} von {1}", CurrentFileIndex + 1, _files.Count);
        CounterBox.Visibility = !_infoHidden && counter ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------------------------------------------------------------- Bedienleiste
    private void OnMouseMoveShowBar(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _lastMouse.X) + Math.Abs(p.Y - _lastMouse.Y) < 4) return;
        _lastMouse = p;
        ShowBar();
    }

    private void ShowBar()
    {
        Bar.Visibility = Visibility.Visible;
        Cursor = Cursors.Arrow;
        _barHide.Stop(); _barHide.Start();
    }

    private void HideBar()
    {
        if (Bar.IsMouseOver) return;
        _barHide.Stop();
        Bar.Visibility = Visibility.Collapsed;
        Cursor = Cursors.None;
    }

    private static string ShortLabel(string code) => code switch
    {
        "slide" => Loc.T("Schieben"),
        "kenburns" => "Ken Burns",
        "cut" => Loc.T("Schnitt"),
        _ => Loc.T("Überblenden")
    };

    private void UpdateBar()
    {
        BtnPlay.Content = _paused ? "\uE768" : "\uE769";
        TxtSeconds.Text = $"{_s.SlideshowSeconds:0.#} s";
        TransLabel.Text = ShortLabel(_s.SlideshowTransition);
        BtnShuffle.Opacity = _s.SlideshowShuffle ? 1 : 0.4;
        BtnLoop.Opacity = _s.SlideshowLoop ? 1 : 0.4;
        BtnInfo.Opacity = _infoHidden ? 0.4 : 1;
    }

    private async void OnPrev(object sender, RoutedEventArgs e) { ShowBar(); await StepAsync(-1); }
    private async void OnNext(object sender, RoutedEventArgs e) { ShowBar(); await StepAsync(1); }
    private void OnPlayPause(object sender, RoutedEventArgs e) { ShowBar(); TogglePause(); }
    private void OnShorter(object sender, RoutedEventArgs e) => ChangeSeconds(-1);
    private void OnLonger(object sender, RoutedEventArgs e) => ChangeSeconds(1);
    private void OnTransition(object sender, RoutedEventArgs e) => CycleTransition();
    private void OnShuffle(object sender, RoutedEventArgs e) => ToggleShuffle();
    private void OnLoop(object sender, RoutedEventArgs e) => ToggleLoop();
    private void OnInfo(object sender, RoutedEventArgs e) => ToggleInfo();
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void ChangeSeconds(int dir)
    {
        double v = _s.SlideshowSeconds;
        v += dir * (v >= 20 ? 5 : v >= 10 ? 2 : 1);
        _s.SlideshowSeconds = Math.Clamp(v, 1, 600);
        if (!_paused && _cur is { IsVideo: false } && _advance.IsEnabled)
        {
            _advance.Stop();
            _advance.Interval = TimeSpan.FromSeconds(DisplaySeconds(_cur));
            _advance.Start();
        }
        UpdateBar(); ShowBar();
    }

    private void CycleTransition()
    {
        int i = Array.FindIndex(Transitions, t => t.Code == _s.SlideshowTransition);
        _s.SlideshowTransition = Transitions[(i + 1) % Transitions.Length].Code;
        UpdateBar(); ShowBar();
    }

    private void ToggleShuffle()
    {
        _s.SlideshowShuffle = !_s.SlideshowShuffle;
        BuildOrder(CurrentFileIndex);
        _preload = null; _preloadPath = null;
        StartPreload();
        UpdateBar(); ShowBar();
    }

    private void ToggleLoop() { _s.SlideshowLoop = !_s.SlideshowLoop; UpdateBar(); ShowBar(); }

    private void ToggleInfo()
    {
        _infoHidden = !_infoHidden;
        if (_infoHidden) { InfoBox.Visibility = Visibility.Collapsed; CounterBox.Visibility = Visibility.Collapsed; }
        else if (_cur != null) UpdateInfo(_cur.Path, _gen);
        UpdateBar(); ShowBar();
    }

    // ---------------------------------------------------------------- Tastatur
    protected override async void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;
        switch (key)
        {
            case Key.Escape: Close(); break;
            case Key.Space: case Key.MediaPlayPause: ShowBar(); TogglePause(); break;
            case Key.Right: case Key.Down: case Key.PageDown: case Key.MediaNextTrack: ShowBar(); await StepAsync(1); break;
            case Key.Left: case Key.Up: case Key.PageUp: case Key.MediaPreviousTrack: ShowBar(); await StepAsync(-1); break;
            case Key.Home: ShowBar(); await ShowAsync(0, -1); break;
            case Key.End: ShowBar(); await ShowAsync(_order.Count - 1, 1); break;
            case Key.MediaStop: Close(); break;
            case Key.Add: case Key.OemPlus: ChangeSeconds(1); break;
            case Key.Subtract: case Key.OemMinus: ChangeSeconds(-1); break;
            case Key.T: CycleTransition(); break;
            case Key.S: ToggleShuffle(); break;
            case Key.L: ToggleLoop(); break;
            case Key.I: ToggleInfo(); break;
            case Key.F4 when (Keyboard.Modifiers & ModifierKeys.Alt) != 0: e.Handled = false; break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing = true;
        _gen++;
        _advance.Stop(); _frames.Stop(); _barHide.Stop();
        foreach (var sl in _slots) { try { sl.Vid.Close(); } catch { } }
        try { SettingsStore.Save(); } catch { }
        base.OnClosed(e);
    }
}
