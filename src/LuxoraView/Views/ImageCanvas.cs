using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Views;

/// <summary>
/// Bildfläche mit Mausrad-Zoom (um den Mauszeiger), Verschieben per Maus (wie Picasa),
/// Ansichtsdrehung in 90°-Schritten, Overlay-Ebene in Bildpixel-Koordinaten (OCR/Schwärzen)
/// und optionalem Video (WebM).
/// </summary>
public sealed class ImageCanvas : Grid
{
    private readonly Grid _host = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, SnapsToDevicePixels = false };
    private readonly Image _img = new() { Stretch = Stretch.Fill };
    private MediaElement? _video;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly RotateTransform _rotate = new(0);
    private readonly TranslateTransform _centerShift = new();
    private readonly TranslateTransform _pos = new();

    private double _contentW, _contentH;     // Pixelgröße des Inhalts
    private double _s = 1;                   // DIP pro Bildpixel
    private Point _center;                   // Position der Bildmitte in Control-Koordinaten
    private bool _fit = true;
    private int _rotation;                   // 0/90/180/270 (Uhrzeigersinn)
    private bool _dragging;
    private Point _dragStart, _centerStart;

    public Canvas Overlay { get; } = new() { IsHitTestVisible = true, Background = null };

    public bool HasContent => _contentW > 0 && _contentH > 0;
    public bool AllowUpscaleToFit { get; set; }
    public int ViewRotation => _rotation;
    public double ContentPixelWidth => _contentW;
    public double ContentPixelHeight => _contentH;

    /// <summary>Zoomfaktor in Gerätepixeln (1.0 = 100 %).</summary>
    public double Zoom => _s * Dpi;
    public bool IsFit => _fit;

    public event Action? ZoomChanged;
    public event Action? DoubleClickedContent;
    /// <summary>Linksklick auf Overlay-Ebene (Bildpixelkoordinaten) – für manuelles Schwärzen.</summary>
    public bool OverlayInteractive { get; set; }
    public event Action<Point>? OverlayDragStarted;
    public event Action<Point>? OverlayDragMoved;
    public event Action<Point>? OverlayDragEnded;
    private bool _overlayDrag;

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    public ImageCanvas()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;   // damit Mausereignisse auch auf leeren Flächen ankommen
        Focusable = false;

        _host.Children.Add(_img);
        _host.Children.Add(Overlay);
        _host.RenderTransformOrigin = new Point(0, 0);

        var g = new TransformGroup();
        g.Children.Add(_centerShift);   // Mitte nach (0,0)
        g.Children.Add(_rotate);
        g.Children.Add(_scale);
        g.Children.Add(_pos);           // Mitte an Zielposition
        _host.RenderTransform = g;
        // In einem Canvas hosten: ein Grid würde das (pixelgroße) Host-Element sonst auf den Layout-Slot zuschneiden,
        // und zwar VOR der Skalierung – dann wäre bei kleinen Fenstern nur ein Ausschnitt des Bildes sichtbar.
        var layer = new Canvas();
        layer.Children.Add(_host);
        Children.Add(layer);

        SizeChanged += (_, _) => { if (_fit) FitToWindow(); else { Clamp(); Apply(); } };
        MouseWheel += OnWheel;
        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        LostMouseCapture += (_, _) => { _dragging = false; _overlayDrag = false; };
    }

    // ------------------------------------------------------------------ Inhalt
    public void SetImage(BitmapSource? src, bool resetView = true)
    {
        RemoveVideo();
        Overlay.Children.Clear();
        if (src == null)
        {
            _img.Source = null;
            _contentW = _contentH = 0;
            _host.Width = _host.Height = 0;
            return;
        }
        _img.Visibility = Visibility.Visible;
        _img.Source = src;
        bool sizeChanged = Math.Abs(_contentW - src.PixelWidth) > 0.5 || Math.Abs(_contentH - src.PixelHeight) > 0.5;
        _contentW = src.PixelWidth;
        _contentH = src.PixelHeight;
        _host.Width = _contentW;
        _host.Height = _contentH;
        _img.Width = _contentW;
        _img.Height = _contentH;
        Overlay.Width = _contentW;
        Overlay.Height = _contentH;

        if (resetView || sizeChanged)
        {
            _rotation = resetView ? 0 : _rotation;
            _rotate.Angle = _rotation;
            if (resetView) _fit = true;
        }
        if (_fit) FitToWindow(); else { Clamp(); Apply(); }
    }

    /// <summary>Nur das angezeigte Bitmap tauschen (Animation/Einzelbild), Ansicht bleibt.</summary>
    public void SetFrame(BitmapSource src) => _img.Source = src;

    public void SetVideo(Uri uri, MediaElement element)
    {
        RemoveVideo();
        _img.Visibility = Visibility.Collapsed;
        _video = element;
        element.Stretch = Stretch.Fill;
        _host.Children.Insert(0, element);
        element.MediaOpened += (_, _) =>
        {
            _contentW = Math.Max(1, element.NaturalVideoWidth);
            _contentH = Math.Max(1, element.NaturalVideoHeight);
            _host.Width = element.Width = _contentW;
            _host.Height = element.Height = _contentH;
            Overlay.Width = _contentW; Overlay.Height = _contentH;
            _rotation = 0; _rotate.Angle = 0; _fit = true;
            FitToWindow();
            ZoomChanged?.Invoke();
        };
        element.Source = uri;
        element.Play();
    }

    public int VideoPixelWidth => (int)(_video?.NaturalVideoWidth ?? 0);
    public int VideoPixelHeight => (int)(_video?.NaturalVideoHeight ?? 0);

    private void RemoveVideo()
    {
        if (_video == null) return;
        try { _video.Stop(); _video.Close(); } catch { }
        _host.Children.Remove(_video);
        _video = null;
    }

    public void Clear() => SetImage(null);

    // ------------------------------------------------------------------ Ansicht
    private double RW => (_rotation % 180 == 0) ? _contentW : _contentH;
    private double RH => (_rotation % 180 == 0) ? _contentH : _contentW;

    public void FitToWindow()
    {
        if (!HasContent || ActualWidth < 1 || ActualHeight < 1) return;
        _fit = true;
        double fit = Math.Min(ActualWidth / RW, ActualHeight / RH);
        double max = AllowUpscaleToFit ? double.MaxValue : 1.0 / Dpi;
        _s = Math.Min(fit, max);
        _center = new Point(ActualWidth / 2, ActualHeight / 2);
        Apply();
    }

    public void ActualSize()
    {
        if (!HasContent) return;
        _fit = false;
        SetZoomAround(1.0 / Dpi, new Point(ActualWidth / 2, ActualHeight / 2));
    }

    public void ToggleFitActual(Point? anchor = null)
    {
        if (!HasContent) return;
        if (!_fit && Math.Abs(Zoom - 1.0) < 0.01) { FitToWindow(); return; }
        if (_fit && Math.Abs(Zoom - 1.0) < 0.01) { FitToWindow(); return; }
        // auf 100 % am Klickpunkt zoomen
        SetZoomAround(1.0 / Dpi, anchor ?? new Point(ActualWidth / 2, ActualHeight / 2));
    }

    /// <summary>Zoom in Gerätepixel-Faktor (1.0 = 100 %) um den Punkt (Control-Koordinaten).</summary>
    public void SetZoomAround(double newS, Point anchor)
    {
        if (!HasContent) return;
        double minS = 0.02 / Dpi, maxS = 64.0 / Dpi;
        newS = Math.Clamp(newS, minS, maxS);
        double ratio = newS / _s;
        _center = new Point(anchor.X + (_center.X - anchor.X) * ratio, anchor.Y + (_center.Y - anchor.Y) * ratio);
        _s = newS;
        _fit = false;
        Clamp();
        Apply();
    }

    public void ZoomBy(double factor, Point? anchor = null)
    {
        var a = anchor ?? new Point(ActualWidth / 2, ActualHeight / 2);
        SetZoomAround(_s * factor, a);
    }

    public void SetZoomPercent(double percent) =>
        SetZoomAround(percent / 100.0 / Dpi, new Point(ActualWidth / 2, ActualHeight / 2));

    public void RotateBy(int degreesCw)
    {
        if (!HasContent) return;
        _rotation = (((_rotation + degreesCw) % 360) + 360) % 360;
        _rotate.Angle = _rotation;
        if (_fit) FitToWindow(); else { Clamp(); Apply(); }
    }

    /// <summary>Ansicht auflösungsunabhängig: Zoom als „DIP pro Bildbreite“ und der Bildpunkt in der Mitte (Anteile 0..1) – für den Vergleich zweier Bilder.</summary>
    public (double ZoomNorm, Point Focus) GetView()
    {
        if (!HasContent || ActualWidth < 1) return (1, new Point(0.5, 0.5));
        double fx = 0.5 + (ActualWidth / 2 - _center.X) / (RW * _s);
        double fy = 0.5 + (ActualHeight / 2 - _center.Y) / (RH * _s);
        return (_s * RW, new Point(fx, fy));
    }

    public void SetView(double zoomNorm, Point focus)
    {
        if (!HasContent || ActualWidth < 1 || ActualHeight < 1) return;
        _s = Math.Clamp(zoomNorm / RW, 0.02 / Dpi, 64.0 / Dpi);
        _fit = false;
        _center = new Point(ActualWidth / 2 - (focus.X - 0.5) * RW * _s, ActualHeight / 2 - (focus.Y - 0.5) * RH * _s);
        Clamp();
        Apply();
    }

    public void ResetRotation()
    {
        _rotation = 0;
        _rotate.Angle = 0;
        if (_fit) FitToWindow(); else { Clamp(); Apply(); }
    }

    private void Clamp()
    {
        double w = RW * _s, h = RH * _s;
        double cx = _center.X, cy = _center.Y;
        if (w <= ActualWidth) cx = ActualWidth / 2;
        else cx = Math.Clamp(cx, ActualWidth - w / 2, w / 2);
        if (h <= ActualHeight) cy = ActualHeight / 2;
        else cy = Math.Clamp(cy, ActualHeight - h / 2, h / 2);
        _center = new Point(cx, cy);
    }

    private void Apply()
    {
        _centerShift.X = -_contentW / 2;
        _centerShift.Y = -_contentH / 2;
        _scale.ScaleX = _scale.ScaleY = _s;
        _pos.X = _center.X;
        _pos.Y = _center.Y;

        // Bei starker Vergrößerung Pixel zeigen statt zu glätten
        RenderOptions.SetBitmapScalingMode(_img, Zoom >= 2.0 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        Cursor = (RW * _s > ActualWidth + 1 || RH * _s > ActualHeight + 1) ? Cursors.SizeAll : Cursors.Arrow;
        ZoomChanged?.Invoke();
    }

    // ------------------------------------------------------------------ Koordinaten
    /// <summary>Control-Punkt → Bildpixel (unrotierte Quelle).</summary>
    public Point ToImagePoint(Point controlPoint)
    {
        var inv = _host.RenderTransform.Value;
        if (!inv.HasInverse) return new Point();
        inv.Invert();
        return inv.Transform(controlPoint);
    }

    // ------------------------------------------------------------------ Maus
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (!HasContent) return;
        double factor = Math.Pow(1.18, e.Delta / 120.0);
        SetZoomAround(_s * factor, e.GetPosition(this));
        e.Handled = true;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        if (!HasContent) return;
        if (e.ClickCount == 2 && !OverlayInteractive)
        {
            ToggleFitActual(e.GetPosition(this));
            DoubleClickedContent?.Invoke();
            e.Handled = true;
            return;
        }
        if (OverlayInteractive)
        {
            _overlayDrag = true;
            CaptureMouse();
            OverlayDragStarted?.Invoke(ToImagePoint(e.GetPosition(this)));
            e.Handled = true;
            return;
        }
        _dragging = true;
        _dragStart = e.GetPosition(this);
        _centerStart = _center;
        CaptureMouse();
        Cursor = Cursors.SizeAll;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_overlayDrag) { OverlayDragMoved?.Invoke(ToImagePoint(e.GetPosition(this))); return; }
        if (!_dragging) return;
        var p = e.GetPosition(this);
        _center = new Point(_centerStart.X + (p.X - _dragStart.X), _centerStart.Y + (p.Y - _dragStart.Y));
        _fit = false;
        Clamp();
        Apply();
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_overlayDrag)
        {
            _overlayDrag = false;
            ReleaseMouseCapture();
            OverlayDragEnded?.Invoke(ToImagePoint(e.GetPosition(this)));
            return;
        }
        if (_dragging)
        {
            _dragging = false;
            ReleaseMouseCapture();
        }
    }
}
