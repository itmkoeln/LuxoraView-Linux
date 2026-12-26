using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using FluentIcons.Common;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// Diashow im eigenen schwarzen Vollbildfenster auf dem gewählten Bildschirm: Überblenden, Schieben, Zoom/Schwenk (Ken Burns) oder Schnitt,
/// Bildinfos, Bedienleiste bei Mausbewegung, Medientasten. Animierte Dateien laufen bis zum Ende.
/// Die Einstellungen werden live in die gespeicherten Einstellungen geschrieben.
/// </summary>
public partial class SlideshowWindow : Window
{
    public static new readonly (string Code, string Text)[] Transitions =
    {
        ("fade", "Überblenden"),
        ("slide", "Schieben"),
        ("kenburns", "Zoom und Schwenk (Ken Burns)"),
        ("cut", "Hart schneiden")
    };

    private sealed class Slot
    {
        public Grid Root = null!;
        public Grid Zoom = null!;
        public Image Img = null!;
        public TextBlock Notice = null!;
        public TranslateTransform Slide = new();
        public ScaleTransform Scale = new(1, 1);
        public TranslateTransform Pan = new();
    }

    private sealed class AnimState
    {
        public bool Active;
        public string Mode = "cut";
        public Slot? From;
        public Slot? To;
        public double SlideStartX;
        public double DurationMs;
        public Stopwatch Clock = new();
    }

    private sealed class KenBurnsState
    {
        public bool Active;
        public Slot? Target;
        public double S0, S1, Dx, Dy, DurationMs;
        public Stopwatch Clock = new();
    }

    private readonly IReadOnlyList<string> _files;
    private readonly Screen? _requestedScreen;
    private readonly AppSettings _s = SettingsStore.Current;
    private readonly Slot[] _slots = new Slot[2];
    private readonly DispatcherTimer _advance = new();
    private readonly DispatcherTimer _frames = new();
    private readonly DispatcherTimer _barHide = new() { Interval = TimeSpan.FromMilliseconds(2500) };
    private readonly DispatcherTimer _animTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Dictionary<string, PhotoInfo.Info> _infoCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _rnd = new();
    private readonly AnimState _anim = new();
    private readonly KenBurnsState _kb = new();
    private readonly Cursor _hiddenCursor;

    private List<int> _order = new();
    private int _pos;
    private int _front;
    private int _gen;
    private bool _paused, _infoHidden, _closing;
    private LoadedImage? _cur;
    private int _frameIndex, _frameLoops;
    private Point _lastMouse;
    private Task<LoadedImage>? _preload;
    private string? _preloadPath;

    /// <summary>Index (in der Dateiliste) des zuletzt gezeigten Bildes, damit der Viewer dort weitermacht.</summary>
    public int LastIndex { get; private set; } = -1;

    /// <summary>Alias für <see cref="LastIndex"/>.</summary>
    public int CurrentIndex => LastIndex;

    /// <summary>Parameterloser Konstruktor für den Avalonia-XAML-Loader.</summary>
    public SlideshowWindow() : this(Array.Empty<string>(), 0) { }

    public SlideshowWindow(IReadOnlyList<string> files, int startIndex, Screen? targetScreen = null)
    {
        InitializeComponent();
        Loc.Apply(this);
        _files = files;
        _requestedScreen = targetScreen;
        _hiddenCursor = CreateHiddenCursor();

        _slots[0] = new Slot { Root = SlotA, Zoom = ZoomA, Img = ImgA, Notice = NoticeA };
        _slots[1] = new Slot { Root = SlotB, Zoom = ZoomB, Img = ImgB, Notice = NoticeB };
        foreach (var sl in _slots)
        {
            sl.Root.RenderTransform = sl.Slide;
            var g = new TransformGroup();
            g.Children.Add(sl.Scale);
            g.Children.Add(sl.Pan);
            sl.Zoom.RenderTransform = g;
        }

        if (files.Count > 0)
            BuildOrder(Math.Clamp(startIndex, 0, files.Count - 1));

        Opened += async (_, _) =>
        {
            PlaceOnScreen();
            Activate();
            Focus();
            UpdateBar();
            ShowBar();
            if (_files.Count > 0)
                await ShowAsync(_pos, 0);
            else
                Close();
        };

        _advance.Tick += async (_, _) => { _advance.Stop(); await StepAsync(1); };
        _frames.Tick += OnFrameTick;
        _barHide.Tick += (_, _) => HideBar();
        _animTimer.Tick += OnAnimTick;

        PointerMoved += OnPointerMoveShowBar;
        PointerWheelChanged += async (_, e) =>
        {
            if (Math.Abs(e.Delta.Y) < 0.01) return;
            await StepAsync(e.Delta.Y > 0 ? -1 : 1);
            e.Handled = true;
        };
    }

    // ---------------------------------------------------------------- Bildschirm-Helfer
    internal static string ScreenId(Screen screen, int oneBasedIndex)
    {
        if (!string.IsNullOrWhiteSpace(screen.DisplayName))
            return screen.DisplayName;
        var b = screen.Bounds;
        return $"Screen-{oneBasedIndex}-{b.X}x{b.Y}-{b.Width}x{b.Height}";
    }

    internal static string ScreenLabel(Screen screen, int oneBasedIndex)
    {
        var name = !string.IsNullOrWhiteSpace(screen.DisplayName)
            ? screen.DisplayName
            : Loc.F("Bildschirm {0}", oneBasedIndex);
        var b = screen.Bounds;
        var prim = screen.IsPrimary ? $" ({Loc.T("Primär")})" : "";
        return $"{oneBasedIndex}. {name} – {b.Width}×{b.Height}{prim}";
    }

    public static Screen? FindScreen(Window? owner, string? monitorId)
    {
        var screens = owner?.Screens;
        if (screens == null) return null;
        if (!string.IsNullOrWhiteSpace(monitorId))
        {
            int idx = 1;
            foreach (var s in screens.All)
            {
                if (string.Equals(ScreenId(s, idx), monitorId, StringComparison.OrdinalIgnoreCase))
                    return s;
                idx++;
            }
        }
        return MonitorHelper.CurrentScreen(owner!);
    }

    private void PlaceOnScreen()
    {
        try
        {
            var screen = _requestedScreen ?? FindScreen(this, _s.SlideshowMonitor) ?? Screens.Primary ?? Screens.All.FirstOrDefault();
            if (screen != null)
            {
                var b = screen.Bounds;
                double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                Position = b.Position;
                Width = Math.Max(320, b.Width / scale);
                Height = Math.Max(240, b.Height / scale);
            }
            WindowState = WindowState.FullScreen;
        }
        catch
        {
            WindowState = WindowState.FullScreen;
        }
    }

    private static Cursor CreateHiddenCursor()
    {
        try
        {
            var wb = new WriteableBitmap(new PixelSize(1, 1), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
            using (var fb = wb.Lock())
            {
                System.Runtime.InteropServices.Marshal.WriteInt32(fb.Address, 0);
            }
            return new Cursor(wb, new PixelPoint(0, 0));
        }
        catch
        {
            return Cursor.Default;
        }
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
            if (at >= 0) (_order[0], _order[at]) = (_order[at], _order[0]);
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

    private int CurrentFileIndex => _order.Count == 0 ? -1 : _order[Math.Clamp(_pos, 0, _order.Count - 1)];

    private async Task StepAsync(int delta)
    {
        if (_closing || _order.Count == 0) return;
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
            var t = _preload;
            _preload = null;
            _preloadPath = null;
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
                _pos = (_pos + 1) % n;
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
            t = Math.Max(t, Math.Min(cycle, 300));
        }
        return t;
    }

    private void Present(LoadedImage img, int dir, int gen)
    {
        CompleteTransition();
        StopKenBurns();

        var front = _slots[_front];
        int backIndex = 1 - _front;
        var back = _slots[backIndex];
        bool first = _cur == null;
        _cur = img;
        LastIndex = CurrentFileIndex;

        PrepareSlot(back, img);
        front.Root.ZIndex = 1;
        back.Root.ZIndex = 2;
        UpdateInfo(img.Path, gen);

        string mode = _s.SlideshowTransition;
        if (first && mode == "slide") mode = "fade";
        bool animated = img.IsVideo || img.Frames.Count > 1;
        double seconds = DisplaySeconds(img);

        _anim.From = front;
        _anim.To = back;
        _anim.Mode = mode;

        switch (mode)
        {
            case "cut":
                back.Root.Opacity = 1;
                _anim.Active = true;
                CompleteTransition();
                break;

            case "slide":
                _anim.SlideStartX = Math.Max(Bounds.Width, 200) * (dir == 0 ? 1 : dir);
                back.Root.Opacity = 1;
                back.Slide.X = _anim.SlideStartX;
                front.Slide.X = 0;
                _anim.DurationMs = 650;
                _anim.Clock.Restart();
                _anim.Active = true;
                EnsureAnimTimer();
                break;

            default: // fade & kenburns
                back.Root.Opacity = 0;
                _anim.DurationMs = mode == "kenburns" ? 900 : 700;
                _anim.Clock.Restart();
                _anim.Active = true;
                if (mode == "kenburns" && !animated)
                    StartKenBurns(back, seconds + 1);
                EnsureAnimTimer();
                break;
        }

        if (!img.IsVideo && img.Frames.Count > 1 && img.Delays.Count > 0)
        {
            _frameIndex = 0;
            _frameLoops = 0;
            _frames.Interval = img.Delays[0];
            if (!_paused) _frames.Start();
        }
        else
        {
            _frames.Stop();
        }

        _advance.Interval = TimeSpan.FromSeconds(seconds);
        if (!_paused) _advance.Start();
    }

    private void StartKenBurns(Slot slot, double seconds)
    {
        bool zoomIn = _rnd.Next(2) == 0;
        double w = Math.Max(Bounds.Width, 200);
        double h = Math.Max(Bounds.Height, 200);
        _kb.Target = slot;
        _kb.S0 = zoomIn ? 1.0 : 1.12;
        _kb.S1 = zoomIn ? 1.12 : 1.0;
        _kb.Dx = (_rnd.NextDouble() - 0.5) * 0.05 * w;
        _kb.Dy = (_rnd.NextDouble() - 0.5) * 0.05 * h;
        _kb.DurationMs = Math.Max(2000, seconds * 1000.0);
        _kb.Clock.Restart();
        _kb.Active = true;
        slot.Scale.ScaleX = slot.Scale.ScaleY = _kb.S0;
        slot.Pan.X = -_kb.Dx;
        slot.Pan.Y = -_kb.Dy;
    }

    private void StopKenBurns()
    {
        _kb.Active = false;
        _kb.Target = null;
        _kb.Clock.Stop();
    }

    private void EnsureAnimTimer()
    {
        if (!_animTimer.IsEnabled) _animTimer.Start();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (_anim.Active && _anim.From != null && _anim.To != null)
        {
            double t = Math.Clamp(_anim.Clock.Elapsed.TotalMilliseconds / Math.Max(1, _anim.DurationMs), 0, 1);
            if (_anim.Mode == "slide")
            {
                double eased = EaseInOutCubic(t);
                _anim.To.Slide.X = _anim.SlideStartX * (1.0 - eased);
                _anim.From.Slide.X = -_anim.SlideStartX * eased;
            }
            else
            {
                _anim.To.Root.Opacity = t;
            }

            if (t >= 1.0)
                CompleteTransition();
        }

        if (_kb.Active && _kb.Target != null && !_paused)
        {
            double t = Math.Clamp(_kb.Clock.Elapsed.TotalMilliseconds / Math.Max(1, _kb.DurationMs), 0, 1);
            double eased = EaseInOutSine(t);
            double s = _kb.S0 + (_kb.S1 - _kb.S0) * eased;
            _kb.Target.Scale.ScaleX = _kb.Target.Scale.ScaleY = s;
            _kb.Target.Pan.X = -_kb.Dx + 2 * _kb.Dx * eased;
            _kb.Target.Pan.Y = -_kb.Dy + 2 * _kb.Dy * eased;
            if (t >= 1.0)
                _kb.Active = false;
        }

        if (!_anim.Active && !_kb.Active)
            _animTimer.Stop();
    }

    private static double EaseInOutCubic(double t) =>
        t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

    private static double EaseInOutSine(double t) =>
        -(Math.Cos(Math.PI * t) - 1) / 2;

    private static void ResetSlot(Slot sl)
    {
        sl.Slide.X = 0;
        sl.Scale.ScaleX = 1;
        sl.Scale.ScaleY = 1;
        sl.Pan.X = 0;
        sl.Pan.Y = 0;
    }

    private static void ClearSlot(Slot sl)
    {
        sl.Img.Source = null;
        sl.Notice.IsVisible = false;
        sl.Notice.Text = "";
    }

    private static void PrepareSlot(Slot sl, LoadedImage img)
    {
        ResetSlot(sl);
        sl.Root.Opacity = 0;
        sl.Root.IsVisible = true;
        if (img.IsVideo)
        {
            sl.Img.Source = null;
            sl.Notice.Text = Path.GetFileName(img.Path) + "\n" + Loc.T("Video (externe Wiedergabe)");
            sl.Notice.IsVisible = true;
        }
        else
        {
            sl.Notice.IsVisible = false;
            sl.Img.Source = img.Frames[0];
        }
    }

    private void CompleteTransition()
    {
        if (!_anim.Active || _anim.From == null || _anim.To == null) return;
        _anim.Active = false;
        _anim.Clock.Stop();
        var from = _anim.From;
        var to = _anim.To;
        to.Root.Opacity = 1;
        to.Slide.X = 0;
        ResetSlot(from);
        from.Root.IsVisible = false;
        ClearSlot(from);
        _front = Array.IndexOf(_slots, to);
        _anim.From = _anim.To = null;
    }

    private Slot ActiveSlot => _anim.Active && _anim.To != null ? _anim.To : _slots[_front];

    // ---------------------------------------------------------------- Animierte Dateien
    private void OnFrameTick(object? sender, EventArgs e)
    {
        var img = _cur;
        if (img == null || img.Frames.Count < 2) { _frames.Stop(); return; }
        _frameIndex++;
        if (_frameIndex >= img.Frames.Count)
        {
            _frameIndex = 0;
            _frameLoops++;
            if (img.LoopCount > 0 && _frameLoops >= img.LoopCount) { _frames.Stop(); return; }
        }
        ActiveSlot.Img.Source = img.Frames[_frameIndex];
        _frames.Interval = _frameIndex < img.Delays.Count ? img.Delays[_frameIndex] : TimeSpan.FromMilliseconds(100);
    }

    // ---------------------------------------------------------------- Pause
    private void TogglePause() => SetPaused(!_paused);

    private void SetPaused(bool pause)
    {
        if (_paused == pause) return;
        _paused = pause;
        if (pause)
        {
            _advance.Stop();
            _frames.Stop();
            if (_kb.Active) _kb.Clock.Stop();
        }
        else if (_cur != null)
        {
            if (_kb.Active) { _kb.Clock.Start(); EnsureAnimTimer(); }
            if (!_cur.IsVideo && _cur.Frames.Count > 1) _frames.Start();
            _advance.Interval = TimeSpan.FromSeconds(DisplaySeconds(_cur));
            _advance.Start();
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
                try { cached = await Task.Run(() => PhotoInfo.Read(path)); }
                catch { cached = new PhotoInfo.Info(null, ""); }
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

        InfoLine1.Text = l1;
        InfoLine2.Text = l2;
        InfoLine3.Text = l3;
        InfoLine1.IsVisible = l1.Length > 0;
        InfoLine2.IsVisible = l2.Length > 0;
        InfoLine3.IsVisible = l3.Length > 0;
        InfoBox.IsVisible = !_infoHidden && l1.Length > 0;

        CounterText.Text = Loc.F("Bild {0} von {1}", CurrentFileIndex + 1, _files.Count);
        CounterBox.IsVisible = !_infoHidden && counter;
    }

    // ---------------------------------------------------------------- Bedienleiste
    private void OnPointerMoveShowBar(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _lastMouse.X) + Math.Abs(p.Y - _lastMouse.Y) < 4) return;
        _lastMouse = p;
        ShowBar();
    }

    private void ShowBar()
    {
        Bar.IsVisible = true;
        Cursor = Cursor.Default;
        _barHide.Stop();
        _barHide.Start();
    }

    private void HideBar()
    {
        if (Bar.IsPointerOver) return;
        _barHide.Stop();
        Bar.IsVisible = false;
        Cursor = _hiddenCursor;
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
        IconPlay.Symbol = _paused ? Symbol.Play : Symbol.Pause;
        TxtSeconds.Text = $"{_s.SlideshowSeconds:0.#} s";
        TransLabel.Text = ShortLabel(_s.SlideshowTransition);
        BtnShuffle.Opacity = _s.SlideshowShuffle ? 1 : 0.4;
        BtnLoop.Opacity = _s.SlideshowLoop ? 1 : 0.4;
        BtnInfo.Opacity = _infoHidden ? 0.4 : 1;
    }

    private async void OnPrev(object? sender, RoutedEventArgs e) { ShowBar(); await StepAsync(-1); }
    private async void OnNext(object? sender, RoutedEventArgs e) { ShowBar(); await StepAsync(1); }
    private void OnPlayPause(object? sender, RoutedEventArgs e) { ShowBar(); TogglePause(); }
    private void OnShorter(object? sender, RoutedEventArgs e) => ChangeSeconds(-1);
    private void OnLonger(object? sender, RoutedEventArgs e) => ChangeSeconds(1);
    private void OnTransition(object? sender, RoutedEventArgs e) => CycleTransition();
    private void OnShuffle(object? sender, RoutedEventArgs e) => ToggleShuffle();
    private void OnLoop(object? sender, RoutedEventArgs e) => ToggleLoop();
    private void OnInfo(object? sender, RoutedEventArgs e) => ToggleInfo();
    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void ChangeSeconds(int dir)
    {
        double v = _s.SlideshowSeconds;
        v += dir * (v >= 20 ? 5 : v >= 10 ? 2 : 1);
        _s.SlideshowSeconds = Math.Clamp(v, 1, 600);
        if (!_paused && _cur != null && _advance.IsEnabled)
        {
            _advance.Stop();
            _advance.Interval = TimeSpan.FromSeconds(DisplaySeconds(_cur));
            _advance.Start();
        }
        UpdateBar();
        ShowBar();
    }

    private void CycleTransition()
    {
        int i = Array.FindIndex(Transitions, t => t.Code == _s.SlideshowTransition);
        _s.SlideshowTransition = Transitions[(i + 1) % Transitions.Length].Code;
        UpdateBar();
        ShowBar();
    }

    private void ToggleShuffle()
    {
        _s.SlideshowShuffle = !_s.SlideshowShuffle;
        if (_order.Count > 0) BuildOrder(CurrentFileIndex);
        _preload = null;
        _preloadPath = null;
        StartPreload();
        UpdateBar();
        ShowBar();
    }

    private void ToggleLoop() { _s.SlideshowLoop = !_s.SlideshowLoop; UpdateBar(); ShowBar(); }

    private void ToggleInfo()
    {
        _infoHidden = !_infoHidden;
        if (_infoHidden) { InfoBox.IsVisible = false; CounterBox.IsVisible = false; }
        else if (_cur != null) UpdateInfo(_cur.Path, _gen);
        UpdateBar();
        ShowBar();
    }

    // ---------------------------------------------------------------- Tastatur
    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = true;
        switch (e.Key)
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
            case Key.F4 when (e.KeyModifiers & KeyModifiers.Alt) != 0: e.Handled = false; break;
            default: e.Handled = false; break;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closing = true;
        _gen++;
        _advance.Stop();
        _frames.Stop();
        _barHide.Stop();
        _animTimer.Stop();
        try { SettingsStore.Save(); } catch { }
        base.OnClosed(e);
    }
}
