using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Common;
using LuxoraView.Dialogs;
using LuxoraView.Platform;
using LuxoraView.Services;

namespace LuxoraView.Views;

public sealed class FilmItem : INotifyPropertyChanged
{
    private Bitmap? _thumb;
    public FilmItem(string path, int size) { Path = path; Size = size; }
    public string Path { get; }
    public int Size { get; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Ext => System.IO.Path.GetExtension(Path).TrimStart('.').ToUpperInvariant();
    public bool ExtVisible => Ext is not ("JPG" or "JPEG" or "PNG" or "BMP");
    public bool ThumbRequested { get; set; }
    private bool _marked;
    /// <summary>Für den Vergleich markiert (Strg+Klick auf die Miniatur).</summary>
    public bool IsMarked
    {
        get => _marked;
        set
        {
            if (_marked == value) return;
            _marked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMarked)));
        }
    }
    public Bitmap? Thumb
    {
        get => _thumb;
        set { _thumb = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class ViewerView : UserControl
{
    private static readonly StringComparer PathComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // ---------------------------------------------------------------- Zustand
    private readonly FolderNavigator _nav = new();
    private readonly ObservableCollection<FilmItem> _items = new();
    private readonly Dictionary<string, PreloadEntry> _preload = new(PathComparer);
    private readonly DispatcherTimer _animTimer = new();
    private readonly DispatcherTimer _fadeTimer = new();
    private readonly DispatcherTimer _thumbTrim = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private readonly SemaphoreSlim _decodeGate = new(2);
    private bool _scrollHooked;

    private LoadedImage? _current;
    private string? _quickPath;             // Datei, für die gerade nur das erste Einzelbild gezeigt wird
    private int _version;
    private bool _suppressSel, _syncingZoom;
    private int _animIndex, _animLoops;
    private bool _chromeVisible = true;
    private bool _menuOpen;
    private Point _lastMouse;
    private DispatcherTimer? _toastTimer;

    private sealed class PreloadEntry
    {
        public long Ticks;
        public Task<LoadedImage> Task = null!;
        public CancellationTokenSource Cts = null!;
    }

    public bool IsFullscreenMode { get; private set; }
    private Dialogs.SlideshowWindow? _slideWin;
    public bool IsSlideshowRunning => _slideWin != null;
    public string? CurrentPath => _nav.Current;
    public FolderNavigator Navigator => _nav;
    public ImageCanvas ImageSurface => Surface;

    /// <summary>Titel (Dateiname) hat sich geändert.</summary>
    public event Action<string>? TitleChanged;
    public event Action? FullscreenToggleRequested;
    public event Action? FullscreenExitRequested;

    public ViewerView()
    {
        InitializeComponent();
        Loc.Apply(this);

        Filmstrip.ItemsSource = _items;
        _hiResTimer.Tick += OnHiResTick;
        Backdrop.Background = WindowBackdropBrush();
        Surface.ZoomChanged += OnCanvasZoomChanged;
        TopBar.SizeChanged += (_, _) => UpdateSurfaceInsets();
        BottomBar.SizeChanged += (_, _) => UpdateSurfaceInsets();
        Surface.DoubleClickedContent += () => ShowChrome();

        _animTimer.Tick += OnAnimTick;
        _fadeTimer.Tick += OnFadeTick;
        _thumbTrim.Tick += (_, _) => { _thumbTrim.Stop(); ReleaseFarThumbnails(); };

        AddHandler(PointerMovedEvent, OnPreviewMouseMove, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, _) => ShowChrome(), RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnViewerMouseDown, RoutingStrategies.Tunnel);
        Surface.AddHandler(PointerReleasedEvent, OnSurfaceRightClick, RoutingStrategies.Bubble);
        PointerExited += (_, _) => { if (IsFullscreenMode) RestartFadeTimer(); };

        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Filmstrip.AddHandler(PointerWheelChangedEvent, OnFilmstripWheel, RoutingStrategies.Tunnel);
        Filmstrip.AddHandler(PointerReleasedEvent, OnFilmstripClick, RoutingStrategies.Tunnel);
        Filmstrip.TemplateApplied += (_, _) => HookFilmstripScroll();

        _nav.ListChanged += OnFolderListChanged;
        Loaded += (_, _) =>
        {
            HookFilmstripScroll();
            RefreshEditorButton();
            ApplySettingsToUi();
            RestartFadeTimer();
        };
    }

    // ---------------------------------------------------------------- Öffnen
    public async Task OpenPathAsync(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                var first = Directory.EnumerateFiles(path).FirstOrDefault(FormatCatalog.IsSupported);
                if (first == null) { ShowToast(Loc.T("Keine unterstützten Bilder im Ordner.")); return; }
                path = first;
            }
            if (!File.Exists(path)) { ShowToast(Loc.T("Datei nicht gefunden: ") + path); return; }

            StopSlideshow();
            // Erst das gewünschte Bild zeigen, die Ordnerliste (Sortierung, Vorschauleiste) folgt im Hintergrund
            var listTask = _nav.OpenAsync(path);
            _items.Clear();
            await ShowCurrentAsync();
            await listTask;
            if (!FilmstripMatchesList()) { RebuildFilmstrip(); SyncFilmstripSelection(); }
            UpdateInfo();
            _ = PreloadNeighborsAsync();
        }
        catch (Exception ex)
        {
            ShowError(Loc.T("Öffnen fehlgeschlagen"), ex.Message);
        }
    }

    private void RebuildFilmstrip()
    {
        int size = Math.Clamp(SettingsStore.Current.ThumbnailSize, 48, 200);
        _suppressSel = true;
        _items.Clear();
        foreach (var f in _nav.Files) _items.Add(new FilmItem(f, size));
        Filmstrip.Height = size + 8;
        _suppressSel = false;
    }

    private bool FilmstripMatchesList()
    {
        if (_items.Count != _nav.Files.Count) return false;
        for (int i = 0; i < _items.Count; i++)
            if (!string.Equals(_items[i].Path, _nav.Files[i], PathComparison)) return false;
        return true;
    }

    private async void OnFolderListChanged()
    {
        if (!FilmstripMatchesList()) RebuildFilmstrip();
        if (_nav.Current != null && !string.Equals(_nav.Current, _current?.Path, PathComparison))
            await ShowCurrentAsync();
        else
            SyncFilmstripSelection();
        UpdateInfo();
    }

    public void ApplySettingsToUi()
    {
        RefreshEditorButton();
    }

    public void RefreshEditorButton()
    {
        EditorGroup.IsVisible = EditorLocator.HasEditor;
        if (EditorLocator.HasEditor)
        {
            var name = string.IsNullOrWhiteSpace(SettingsStore.Current.EditorName) ? "Editor" : SettingsStore.Current.EditorName;
            ToolTip.SetTip(BtnEditor, Loc.F("In {0} bearbeiten (Strg+E)", name));
        }
    }

    // ---------------------------------------------------------------- Anzeigen
    private async Task ShowCurrentAsync()
    {
        var path = _nav.Current;
        int version = ++_version;
        StopAnimation();

        if (path == null)
        {
            _current = null;
            Surface.Clear();
            EmptyState.IsVisible = true;
            ErrorPanel.IsVisible = false;
            InfoName.Text = ""; InfoDetails.Text = ""; NoteBadge.IsVisible = false;
            TitleChanged?.Invoke("");
            return;
        }

        EmptyState.IsVisible = false;
        ErrorPanel.IsVisible = false;
        ClearRedactionState();
        SyncFilmstripSelection();

        // Kurze Verzögerung: schnelles Durchblättern (Taste gehalten) überspringt Zwischenbilder
        await Task.Delay(30);
        if (version != _version) return;

        _ = ShowLoadingBadgeAsync(version, path);

        LoadedImage loaded;
        try
        {
            var loadTask = GetLoadTask(path);
            // Animationen: erstes Einzelbild sofort zeigen, solange die komplette Animation noch lädt; RAW: eingebettete Kamera-Vorschau
            if (!loadTask.IsCompleted && (FormatCatalog.Get(path)?.CanBeAnimated == true || FormatCatalog.Get(path)?.Kind == FormatKind.Raw))
            {
                var quickTask = Task.Run(() => ImageLoader.TryQuickFirstFrame(path));
                await Task.WhenAny(loadTask, quickTask);
                if (version != _version) return;
                if (!loadTask.IsCompleted && quickTask.IsCompletedSuccessfully && quickTask.Result is { } first)
                {
                    _quickPath = path;
                    LoadingBadge.IsVisible = false;
                    Surface.AllowUpscaleToFit = IsFullscreenMode || SettingsStore.Current.UpscaleInWindow;
                    Surface.SetImage(first, resetView: true);
                    InfoName.Text = Path.GetFileName(path);
                    TitleChanged?.Invoke(Path.GetFileName(path));
                }
            }
            loaded = await loadTask;
        }
        catch (Exception ex)
        {
            if (version != _version) return;
            LoadingBadge.IsVisible = false;
            _current = null;
            Surface.Clear();
            InfoName.Text = Path.GetFileName(path);
            InfoDetails.Text = $"{_nav.Index + 1} / {_nav.Count}";
            NoteBadge.IsVisible = false;
            TitleChanged?.Invoke(Path.GetFileName(path));
            ShowError(Loc.T("Bild konnte nicht geladen werden"), ex.Message);
            return;
        }
        if (version != _version) return;
        LoadingBadge.IsVisible = false;
        bool fromQuick = string.Equals(_quickPath, path, PathComparison);
        bool keepQuickView = fromQuick && !Surface.IsFit;
        var quickView = keepQuickView ? Surface.GetView() : default;
        _quickPath = null;

        _current = loaded;
        if (loaded.IsVideo)
        {
            Surface.Clear();
            ShowError(Loc.T("Video"),
                Loc.T("Videos werden unter Linux im Standardprogramm oder Browser abgespielt."));
        }
        else if (loaded.First != null)
        {
            Surface.AllowUpscaleToFit = IsFullscreenMode || SettingsStore.Current.UpscaleInWindow;
            _hiResCts?.Cancel();
            _hiResSide = _hiResBase = Math.Max(loaded.First.PixelSize.Width, loaded.First.PixelSize.Height);
            var shown = loaded.First;
            if (loaded.Frames.Count == 1 && !loaded.IsPreviewOnly && SettingsStore.Current.ColorManage)
            {
                shown = await ColorManagement.ForDisplayAsync(loaded.Path, shown, OwnerWindow);
                if (version != _version) return;
            }
            Surface.SetImage(shown, resetView: true);
            if (keepQuickView) Surface.SetView(quickView.ZoomNorm, quickView.Focus);
            if (loaded.Frames.Count > 1) StartAnimation(loaded);
        }

        UpdateInfo();
        TitleChanged?.Invoke(Path.GetFileName(path));
        if (InfoPanelVisible) _ = RefreshInfoPanelAsync();
        _ = PreloadNeighborsAsync();
    }

    private async Task ShowLoadingBadgeAsync(int version, string path)
    {
        await Task.Delay(250);
        if (version == _version && _current?.Path != path && _quickPath != path)
            LoadingBadge.IsVisible = true;
    }

    private Task<LoadedImage> GetLoadTask(string path)
    {
        long ticks = 0;
        try { ticks = File.GetLastWriteTimeUtc(path).Ticks; } catch { }
        if (_preload.TryGetValue(path, out var e) && e.Ticks == ticks && !e.Task.IsFaulted && !e.Task.IsCanceled)
            return e.Task;
        return StartLoad(path, ticks);
    }

    private Task<LoadedImage> StartLoad(string path, long ticks)
    {
        if (_preload.TryGetValue(path, out var old)) { old.Cts.Cancel(); _preload.Remove(path); }
        var cts = new CancellationTokenSource();
        var task = Task.Run(async () =>
        {
            await _decodeGate.WaitAsync(cts.Token).ConfigureAwait(false);
            try { return ImageLoader.Load(path, cts.Token); }
            finally { _decodeGate.Release(); }
        }, cts.Token);
        _preload[path] = new PreloadEntry { Ticks = ticks, Task = task, Cts = cts };
        return task;
    }

    private async Task PreloadNeighborsAsync()
    {
        int version = _version;
        await Task.Delay(150);
        if (version != _version || _nav.Count < 2) return;

        var keep = new HashSet<string>(PathComparer);
        if (_nav.Current != null) keep.Add(_nav.Current);
        int count = Math.Clamp(SettingsStore.Current.PreloadCount, 0, 3);
        foreach (var d in new[] { 1, -1, 2, -2, 3, -3 }.Take(count * 2))
        {
            var p = _nav.PeekNeighbor(d);
            if (p == null || keep.Contains(p)) continue;
            _ = ThumbnailService.GetAsync(p, Math.Clamp(SettingsStore.Current.ThumbnailSize, 48, 200));   // Vorschaubild vorwärmen
            var fmt = FormatCatalog.Get(p);
            if (fmt?.Kind == FormatKind.Video) continue;
            keep.Add(p);
            long ticks = 0; try { ticks = File.GetLastWriteTimeUtc(p).Ticks; } catch { }
            if (!_preload.TryGetValue(p, out var e) || e.Ticks != ticks) _ = StartLoad(p, ticks);
        }
        foreach (var k in _preload.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _preload[k].Cts.Cancel();
            _preload.Remove(k);
        }
    }

    private void ShowError(string title, string message)
    {
        ErrorTitle.Text = title;
        ErrorText.Text = message;
        ErrorPanel.IsVisible = true;
        EmptyState.IsVisible = false;
        LoadingBadge.IsVisible = false;
    }

    // ---------------------------------------------------------------- Info
    private void UpdateInfo()
    {
        var path = _nav.Current;
        if (path == null) return;
        InfoName.Text = Path.GetFileName(path);

        var parts = new List<string>();
        var cur = _current;
        if (cur != null)
        {
            int w = cur.PixelWidth, h = cur.PixelHeight;
            if (w > 0) parts.Add($"{w:N0} × {h:N0} px");
            parts.Add(cur.FormatName);
            if (!string.IsNullOrEmpty(cur.BitDepthText)) parts.Add(cur.BitDepthText);
            if (cur.Frames.Count > 1) parts.Add(Loc.F("{0} Einzelbilder", cur.Frames.Count));
        }
        try { parts.Add(FormatSize(new FileInfo(path).Length)); } catch { }
        parts.Add($"{_nav.Index + 1} / {_nav.Count}");
        InfoDetails.Text = string.Join("  ·  ", parts);

        if (!string.IsNullOrEmpty(cur?.Note))
        {
            NoteText.Text = cur!.Note;
            NoteBadge.IsVisible = true;
            BtnPlayAnim.IsVisible = cur.BrowserRecommended || cur.Note!.Contains("Im Browser öffnen");
        }
        else NoteBadge.IsVisible = false;
    }

    private static string FormatSize(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB" };
        double v = bytes; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.##} {u[i]}";
    }

    // ---------------------------------------------------------------- Animation
    private void StartAnimation(LoadedImage img)
    {
        _animIndex = 0; _animLoops = 0;
        _animTimer.Interval = img.Delays.Count > 0 ? img.Delays[0] : TimeSpan.FromMilliseconds(100);
        _animTimer.Start();
    }

    private void StopAnimation() => _animTimer.Stop();

    private void OnAnimTick(object? sender, EventArgs e)
    {
        var img = _current;
        if (img == null || img.Frames.Count < 2) { _animTimer.Stop(); return; }
        _animIndex++;
        if (_animIndex >= img.Frames.Count)
        {
            _animIndex = 0;
            _animLoops++;
            if (img.LoopCount > 0 && _animLoops >= img.LoopCount) { _animTimer.Stop(); return; }
        }
        Surface.SetFrame(img.Frames[_animIndex]);
        _animTimer.Interval = img.Delays[_animIndex];
    }

    // ---------------------------------------------------------------- Navigation
    public async Task NextAsync()
    {
        if (_nav.Next(wrap: true) == null) return;
        ShowChromeBriefly();
        await ShowCurrentAsync();
    }

    public async Task PreviousAsync()
    {
        if (_nav.Previous(wrap: true) == null) return;
        ShowChromeBriefly();
        await ShowCurrentAsync();
    }

    public async Task GoToAsync(int index)
    {
        if (_nav.GoTo(index) == null) return;
        await ShowCurrentAsync();
    }

    private async void OnNext(object? sender, RoutedEventArgs e) => await NextAsync();
    private async void OnPrev(object? sender, RoutedEventArgs e) => await PreviousAsync();

    private void SyncFilmstripSelection()
    {
        if (_nav.Index < 0 || _nav.Index >= _items.Count) return;
        _suppressSel = true;
        Filmstrip.SelectedIndex = _nav.Index;
        _suppressSel = false;

        Dispatcher.UIThread.Post(() =>
        {
            var sv = Filmstrip.FindDescendantOfType<ScrollViewer>();
            if (sv == null) return;
            int size = Math.Clamp(SettingsStore.Current.ThumbnailSize, 48, 200) + 10;
            double target = Math.Max(0, _nav.Index * size - sv.Viewport.Width / 2.0 + size / 2.0);
            sv.Offset = new Vector(target, sv.Offset.Y);
        }, DispatcherPriority.Loaded);
    }

    private async void OnFilmstripSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressSel || Filmstrip.SelectedIndex < 0) return;
        if (Filmstrip.SelectedIndex == _nav.Index) return;
        await GoToAsync(Filmstrip.SelectedIndex);
    }

    private async void OnFilmstripClick(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (item == null) return;
        int idx = Filmstrip.IndexFromContainer(item);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && idx >= 0 && idx < _items.Count)
        {
            _items[idx].IsMarked = !_items[idx].IsMarked;
            e.Handled = true;
            int marked = _items.Count(i => i.IsMarked);
            ShowToast(marked >= 2
                ? Loc.F("{0} Bilder markiert – C vergleicht sie", marked)
                : Loc.T("Markiert – Strg+Klick auf weitere Bilder, dann C zum Vergleichen"));
            return;
        }
        if (idx < 0 || idx == _nav.Index) return;
        e.Handled = true;
        await GoToAsync(idx);
    }

    private void HookFilmstripScroll()
    {
        if (_scrollHooked) return;
        var sv = Filmstrip.FindDescendantOfType<ScrollViewer>();
        if (sv == null) return;
        _scrollHooked = true;
        sv.ScrollChanged += (_, _) => { _thumbTrim.Stop(); _thumbTrim.Start(); };
    }

    /// <summary>In großen Ordnern die Miniaturen weit außerhalb des sichtbaren Bereichs freigeben (Arbeitsspeicher); beim Zurückscrollen kommen sie aus dem Cache.</summary>
    private void ReleaseFarThumbnails()
    {
        if (_items.Count < 300) return;
        var sv = Filmstrip.FindDescendantOfType<ScrollViewer>();
        if (sv == null) return;
        int step = Math.Clamp(SettingsStore.Current.ThumbnailSize, 48, 200) + 10;
        if (step <= 0) return;
        int first = (int)(sv.Offset.X / step);
        int last = first + (int)(sv.Viewport.Width / step) + 1;
        int from = first - 80, to = last + 80;
        for (int i = 0; i < _items.Count; i++)
        {
            if (i >= from && i <= to) continue;
            var it = _items[i];
            if (it.Thumb == null) continue;
            it.Thumb = null;
            it.ThumbRequested = false;
        }
    }

    private void OnFilmstripWheel(object? sender, PointerWheelEventArgs e)
    {
        var sv = Filmstrip.FindDescendantOfType<ScrollViewer>();
        if (sv != null)
        {
            double step = (Math.Clamp(SettingsStore.Current.ThumbnailSize, 48, 200) + 10) * 1.5;
            sv.Offset = new Vector(Math.Max(0, sv.Offset.X - Math.Sign(e.Delta.Y) * step), sv.Offset.Y);
            e.Handled = true;
        }
    }

    private async void OnThumbAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is not Control fe || fe.DataContext is not FilmItem item || item.ThumbRequested) return;
        item.ThumbRequested = true;
        try
        {
            var bmp = await ThumbnailService.GetAsync(item.Path, item.Size);
            if (bmp != null) item.Thumb = bmp;
        }
        catch { item.ThumbRequested = false; }
    }

    // ---------------------------------------------------------------- Diashow
    /// <summary>Startet die Diashow in einem eigenen Vollbildfenster; mit <paramref name="forceDialog"/> immer mit Einrichtungsdialog.</summary>
    public async void ToggleSlideshow(bool forceDialog = false)
    {
        if (IsSlideshowRunning) { StopSlideshow(); return; }
        if (_nav.Count < 2) { ShowToast(Loc.T("Für eine Diashow werden mindestens zwei Bilder benötigt.")); return; }

        var owner = OwnerWindow;
        if (forceDialog || SettingsStore.Current.SlideshowAsk)
        {
            var dlg = new Dialogs.SlideshowSetupWindow();
            bool? ok = owner != null ? await dlg.ShowDialog<bool?>(owner) : null;
            if (ok != true) return;
        }

        Screen? screen = ResolveSlideshowScreen(owner, SettingsStore.Current.SlideshowMonitor);
        if (screen == null && owner != null) { ShowToast(Loc.T("Kein Bildschirm gefunden.")); return; }

        var win = new Dialogs.SlideshowWindow(_nav.Files.ToList(), Math.Max(0, _nav.Index), screen);
        _slideWin = win;
        UpdateSlideshowButton();
        win.Closed += async (_, _) =>
        {
            _slideWin = null;
            UpdateSlideshowButton();
            int last = win.LastIndex;
            owner?.Activate();
            if (last >= 0 && last < _nav.Count && last != _nav.Index) await GoToAsync(last);
        };
        win.Show();
    }

    private static Screen? ResolveSlideshowScreen(Window? owner, string monitorName)
    {
        if (owner == null) return null;
        if (!string.IsNullOrEmpty(monitorName))
        {
            var match = owner.Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, monitorName, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
        }
        return MonitorHelper.CurrentScreen(owner);
    }

    public void StopSlideshow()
    {
        var w = _slideWin;
        if (w == null) return;
        _slideWin = null;
        w.Close();
        UpdateSlideshowButton();
    }

    private void UpdateSlideshowButton() => IconSlideshow.Symbol = IsSlideshowRunning ? Symbol.Pause : Symbol.Play;

    private void OnSlideshow(object? sender, RoutedEventArgs e) => ToggleSlideshow();

    /// <summary>Bei Monitorwechsel ggf. Farbmanagement und Info-Panel für das neue Monitorprofil aktualisieren.</summary>
    public async Task OnMonitorChangedAsync()
    {
        if (InfoPanelVisible) _ = RefreshInfoPanelAsync();
        var cur = _current;
        if (cur == null || cur.First == null || cur.Frames.Count != 1 || cur.IsPreviewOnly || !SettingsStore.Current.ColorManage) return;
        int version = _version;
        var shown = await ColorManagement.ForDisplayAsync(cur.Path, cur.First, OwnerWindow);
        if (version != _version || _current != cur) return;
        Surface.SetFrame(shown);
    }

    // ---------------------------------------------------------------- Zoom/Drehen
    // ---- Vektorformate (SVG/EPS): beim Hineinzoomen in höherer Auflösung neu rendern
    private readonly DispatcherTimer _hiResTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private CancellationTokenSource? _hiResCts;
    private int _hiResBase;                // Kantenlänge beim ersten Laden (entspricht EPS-Dichte 200)
    private int _hiResSide;                // Kantenlänge des aktuell angezeigten Vektor-Bitmaps
    private const long HiResMaxPixels = 60_000_000;

    private bool IsVectorCurrent => _current != null && !_current.IsVideo && _current.Frames.Count == 1 &&
        FormatCatalog.Get(_current.Path)?.Kind == FormatKind.Vector;

    private void ScheduleHiRes()
    {
        if (!IsVectorCurrent || !Surface.HasContent) return;
        _hiResTimer.Stop();
        _hiResTimer.Start();
    }

    private async void OnHiResTick(object? sender, EventArgs e)
    {
        _hiResTimer.Stop();
        var cur = _current;
        if (cur == null || !IsVectorCurrent || _hiResSide <= 0) return;
        double contentMax = Math.Max(Surface.ContentPixelWidth, Surface.ContentPixelHeight);
        double ratio = Math.Min(Surface.ContentPixelWidth, Surface.ContentPixelHeight) / Math.Max(1, contentMax);
        double needed = contentMax * Surface.Zoom * 1.25;                // Gerätepixel der längeren Kante
        if (needed <= _hiResSide * 1.15) return;                          // reicht noch
        int target = (int)Math.Min(needed, Math.Sqrt(HiResMaxPixels / Math.Max(0.05, ratio)));
        if (target <= _hiResSide * 1.15) return;

        _hiResCts?.Cancel();
        var cts = _hiResCts = new CancellationTokenSource();
        var path = cur.Path;
        var bmp = await ImageLoader.RenderVectorAtAsync(path, target, _hiResBase, cts.Token);
        if (bmp == null || cts.IsCancellationRequested || _current?.Path != path) return;
        Surface.SetFrame(bmp);                                            // Layoutgröße bleibt, nur schärfer
        _hiResSide = Math.Max(bmp.PixelSize.Width, bmp.PixelSize.Height);
    }

    private void OnCanvasZoomChanged()
    {
        ScheduleHiRes();
        _syncingZoom = true;
        double z = Math.Max(0.02, Surface.Zoom);
        double v = 100 * Math.Log(z / 0.02) / Math.Log(1600.0);
        ZoomSlider.Value = Math.Clamp(v, 0, 100);
        BtnZoomText.Content = $"{Surface.Zoom * 100:0} %";
        _syncingZoom = false;
    }

    private void OnZoomSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_syncingZoom || !Surface.HasContent) return;
        double z = 0.02 * Math.Pow(1600.0, e.NewValue / 100.0);
        Surface.SetZoomPercent(z * 100);
    }

    private void OnZoomIn(object? sender, RoutedEventArgs e) => Surface.ZoomBy(1.25);
    private void OnZoomOut(object? sender, RoutedEventArgs e) => Surface.ZoomBy(1 / 1.25);
    private void OnZoomToggle(object? sender, RoutedEventArgs e) => Surface.ToggleFitActual();
    private void OnRotateCw(object? sender, RoutedEventArgs e) => Surface.RotateBy(90);
    private void OnRotateCcw(object? sender, RoutedEventArgs e) => Surface.RotateBy(-90);

    // ---------------------------------------------------------------- Vollbild
    private IBrush WindowBackdropBrush()
    {
        var s = SettingsStore.Current;
        if (!s.WindowTransparency)
            return this.FindResource("BgBrush") as IBrush ?? new SolidColorBrush(Color.Parse("#FF14151A"));
        byte al = (byte)(Math.Clamp(s.WindowBackdropOpacity, 0.3, 1.0) * 255);
        return new SolidColorBrush(Color.FromArgb(al, 0x14, 0x15, 0x1A));
    }

    /// <summary>Im Fenstermodus liegt das Bild zwischen Kopfleiste und Navigations-/Vorschauleiste (nicht darunter verdeckt); im Vollbild füllt es alles.</summary>
    private void UpdateSurfaceInsets()
    {
        var m = IsFullscreenMode
            ? new Thickness(0)
            : new Thickness(0, Math.Ceiling(TopBar.Bounds.Height + 10), 0, Math.Ceiling(BottomBar.Bounds.Height));
        if (Surface.Margin != m) Surface.Margin = m;
    }

    public void SetFullscreenMode(bool on)
    {
        IsFullscreenMode = on;
        double a = Math.Clamp(SettingsStore.Current.FullscreenBackdropOpacity, 0.3, 1.0);
        Backdrop.Background = on
            ? new SolidColorBrush(Color.FromArgb((byte)(a * 255), 0, 0, 0))
            : WindowBackdropBrush();
        BtnCloseFs.IsVisible = on;
        Surface.AllowUpscaleToFit = on || SettingsStore.Current.UpscaleInWindow;
        UpdateSurfaceInsets();
        if (Surface.IsFit) Surface.FitToWindow();
        if (!on) Cursor = Cursor.Default;
        ShowChrome();
    }

    private void OnToggleFullscreen(object? sender, RoutedEventArgs e) => FullscreenToggleRequested?.Invoke();
    private void OnCloseFullscreen(object? sender, RoutedEventArgs e) => FullscreenExitRequested?.Invoke();

    // ---------------------------------------------------------------- Auto-Fade
    private void OnPreviewMouseMove(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        var dx = p.X - _lastMouse.X;
        var dy = p.Y - _lastMouse.Y;
        if (dx * dx + dy * dy < 9) return;
        _lastMouse = p;
        ShowChrome();
    }

    private void ShowChromeBriefly() => ShowChrome();

    private void ShowChrome()
    {
        if (!_chromeVisible)
        {
            _chromeVisible = true;
            ChromeLayer.IsHitTestVisible = true;
            ChromeLayer.Opacity = 1;
            if (IsFullscreenMode) Cursor = Cursor.Default;
        }
        RestartFadeTimer();
    }

    private void RestartFadeTimer()
    {
        _fadeTimer.Stop();
        if (!SettingsStore.Current.FilmstripAutoFade) return;
        _fadeTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(800, SettingsStore.Current.FadeDelayMs));
        _fadeTimer.Start();
    }

    private void OnFadeTick(object? sender, EventArgs e)
    {
        _fadeTimer.Stop();
        if (!SettingsStore.Current.FilmstripAutoFade) return;
        // Nicht ausblenden, solange die Maus über Bedienelementen steht oder ein Menü offen ist
        if (NavBar.IsPointerOver || FilmstripBar.IsPointerOver || TopBar.IsPointerOver || RedactPanel.IsVisible || _menuOpen
            || _infoPanel?.IsPointerOver == true || _devPanel?.IsPointerOver == true)
        {
            RestartFadeTimer();
            return;
        }

        _chromeVisible = false;
        ChromeLayer.IsHitTestVisible = false;
        ChromeLayer.Opacity = 0;
        if (IsFullscreenMode) Cursor = new Cursor(StandardCursorType.None);
    }

    // ---------------------------------------------------------------- Toast
    public void ShowToast(string text)
    {
        ToastText.Text = text;
        Toast.Opacity = 1;
        _toastTimer ??= new DispatcherTimer();
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(2.8);
        _toastTimer.Tick -= OnToastTimer;
        _toastTimer.Tick += OnToastTimer;
        _toastTimer.Start();
    }

    private void OnToastTimer(object? sender, EventArgs e)
    {
        _toastTimer?.Stop();
        Toast.Opacity = 0;
    }

    // ---------------------------------------------------------------- Drag & Drop
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        var first = files?.Select(f => f.TryGetLocalPath()).FirstOrDefault(p => !string.IsNullOrEmpty(p));
        if (!string.IsNullOrEmpty(first))
            await OpenPathAsync(first);
        e.Handled = true;
    }

    // ---------------------------------------------------------------- Tastatur
    public bool HandleKey(KeyEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox) return false;
        var mods = e.KeyModifiers;
        bool ctrl = mods.HasFlag(KeyModifiers.Control), shift = mods.HasFlag(KeyModifiers.Shift);

        switch (e.Key)
        {
            case Key.Right: case Key.PageDown: case Key.Down when !ctrl:
                _ = NextAsync(); return true;
            case Key.Left: case Key.PageUp: case Key.Up when !ctrl:
                _ = PreviousAsync(); return true;
            case Key.Home: _nav.First(); _ = ShowCurrentAsync(); return true;
            case Key.End: _nav.Last(); _ = ShowCurrentAsync(); return true;
            case Key.F1: ShowHelp(); return true;
            case Key.H when !ctrl && !shift: OpenHdrView(); return true;
            case Key.D when !ctrl && !shift: ToggleDevelopPanel(); return true;
            case Key.I when !ctrl && !shift: ToggleInfoPanel(); return true;
            case Key.Space: ToggleSlideshow(); return true;
            case Key.F5: ToggleSlideshow(shift); return true;
            case Key.F11: FullscreenToggleRequested?.Invoke(); return true;
            case Key.Enter when !ctrl: FullscreenToggleRequested?.Invoke(); return true;
            case Key.Escape:
                if (RedactPanel.IsVisible) { CloseRedactPanel(); return true; }
                if (IsSlideshowRunning) { StopSlideshow(); return true; }
                if (IsFullscreenMode) { FullscreenExitRequested?.Invoke(); return true; }
                return false;
            case Key.Add: case Key.OemPlus: Surface.ZoomBy(1.25); return true;
            case Key.Subtract: case Key.OemMinus: Surface.ZoomBy(1 / 1.25); return true;
            case Key.D0: case Key.NumPad0: case Key.F: Surface.FitToWindow(); return true;
            case Key.D1: case Key.NumPad1: Surface.ActualSize(); return true;
            case Key.R: Surface.RotateBy(shift ? -90 : 90); return true;
            case Key.OemOpenBrackets: Surface.RotateBy(-90); return true;
            case Key.OemCloseBrackets: Surface.RotateBy(90); return true;
            case Key.O when ctrl: OpenFileDialogAsync(); return true;
            case Key.P when ctrl: PrintCurrent(); return true;
            case Key.C when ctrl: CopyImageToClipboard(); return true;
            case Key.E when ctrl: OnOpenEditor(this, new RoutedEventArgs()); return true;
            case Key.L when ctrl: ShowInExplorer(); return true;
            case Key.C when !ctrl && !shift: _ = OpenCompareAsync(); return true;
            case Key.Delete when !ctrl && !shift: _ = CullCurrentAsync(); return true;
            case Key.Z when ctrl: _ = UndoCullAsync(); return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- Fehlerpanel-Aktionen
    private void OnOpenExternal(object? sender, RoutedEventArgs e)
    {
        var p = _nav.Current;
        if (p == null) return;
        if (!Proc.Open(p)) ShowToast(Loc.T("Konnte nicht mit dem Standardprogramm geöffnet werden."));
    }

    private void OnOpenInBrowser(object? sender, RoutedEventArgs e) => OpenInBrowser();

    /// <summary>Öffnet die Datei im Browser-Player bzw. Standardbrowser (animiertes AVIF, WebM u. a.).</summary>
    public void OpenInBrowser()
    {
        var p = _nav.Current;
        if (p == null) return;
        try
        {
            if (BrowserPlayerWindow.IsRuntimeAvailable)
            {
                var w = new BrowserPlayerWindow(p);
                if (OwnerWindow != null) w.Show(OwnerWindow); else w.Show();
                return;
            }
        }
        catch { }
        if (!Proc.Open(new Uri(Path.GetFullPath(p)).AbsoluteUri))
            ShowToast(Loc.T("Browser konnte nicht geöffnet werden."));
    }

    // ---------------------------------------------------------------- Hilfsfunktionen
    private Window? OwnerWindow => TopLevel.GetTopLevel(this) as Window;

    private async Task ShowDialogOwnedAsync(Window w)
    {
        var owner = OwnerWindow;
        if (owner != null) await w.ShowDialog(owner);
        else w.Show();
    }

    /// <summary>Aktuell angezeigtes Bild (erstes/aktuelles Frame) als Bitmap, mit Ansichtsdrehung.</summary>
    public Bitmap? GetDisplayedBitmap(bool applyViewRotation = true)
    {
        var cur = _current;
        if (cur == null || cur.Frames.Count == 0) return null;
        var bmp = cur.Frames[Math.Clamp(_animIndex, 0, cur.Frames.Count - 1)];
        return applyViewRotation ? ImageOps.Rotate(bmp, Surface.ViewRotation) : bmp;
    }
}
