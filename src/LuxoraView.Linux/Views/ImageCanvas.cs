using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace LuxoraView.Views;

/// <summary>
/// Bildfläche mit Mausrad-Zoom (um den Mauszeiger), Verschieben per Maus (wie Picasa),
/// Doppelklick Einpassen ↔ 100 %, Ansichtsdrehung in 90°-Schritten und Overlay-Ebene
/// in Bildpixel-Koordinaten (OCR/Schwärzen).
/// </summary>
public sealed class ImageCanvas : Grid
{
    private readonly Grid _host = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top
    };
    private readonly Image _img = new() { Stretch = Stretch.Fill };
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
    private bool _overlayDrag;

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

    private double Dpi => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;

    public ImageCanvas()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;   // damit Mausereignisse auch auf leeren Flächen ankommen
        Focusable = false;

        RenderOptions.SetBitmapInterpolationMode(_img, BitmapInterpolationMode.HighQuality);

        _host.Children.Add(_img);
        _host.Children.Add(Overlay);
        _host.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);

        var g = new TransformGroup();
        g.Children.Add(_centerShift);   // Mitte nach (0,0)
        g.Children.Add(_rotate);
        g.Children.Add(_scale);
        g.Children.Add(_pos);           // Mitte an Zielposition
        _host.RenderTransform = g;

        // In einem Canvas hosten, damit das pixelgroße Host-Element nicht vor der Skalierung beschnitten wird.
        var layer = new Canvas();
        layer.Children.Add(_host);
        Children.Add(layer);

        SizeChanged += (_, _) => { if (_fit) FitToWindow(); else { Clamp(); Apply(); } };
        PointerWheelChanged += OnWheel;
        PointerPressed += OnDown;
        PointerMoved += OnMove;
        PointerReleased += OnUp;
        PointerCaptureLost += (_, _) => { _dragging = false; _overlayDrag = false; };
    }

    // ------------------------------------------------------------------ Inhalt
    public void SetImage(Bitmap? src, bool resetView = true)
    {
        Overlay.Children.Clear();
        if (src == null)
        {
            _img.Source = null;
            _contentW = _contentH = 0;
            _host.Width = _host.Height = 0;
            return;
        }
        _img.IsVisible = true;
        _img.Source = src;
        double pw = src.PixelSize.Width, ph = src.PixelSize.Height;
        bool sizeChanged = Math.Abs(_contentW - pw) > 0.5 || Math.Abs(_contentH - ph) > 0.5;
        _contentW = pw;
        _contentH = ph;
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
    public void SetFrame(Bitmap src) => _img.Source = src;

    public void Clear() => SetImage(null);

    // ------------------------------------------------------------------ Ansicht
    private double RW => (_rotation % 180 == 0) ? _contentW : _contentH;
    private double RH => (_rotation % 180 == 0) ? _contentH : _contentW;

    public void FitToWindow()
    {
        double aw = Bounds.Width, ah = Bounds.Height;
        if (!HasContent || aw < 1 || ah < 1) return;
        _fit = true;
        double fit = Math.Min(aw / RW, ah / RH);
        double max = AllowUpscaleToFit ? double.MaxValue : 1.0 / Dpi;
        _s = Math.Min(fit, max);
        _center = new Point(aw / 2, ah / 2);
        Apply();
    }

    public void ActualSize()
    {
        if (!HasContent) return;
        _fit = false;
        SetZoomAround(1.0 / Dpi, new Point(Bounds.Width / 2, Bounds.Height / 2));
    }

    public void ToggleFitActual(Point? anchor = null)
    {
        if (!HasContent) return;
        if (!_fit && Math.Abs(Zoom - 1.0) < 0.01) { FitToWindow(); return; }
        if (_fit && Math.Abs(Zoom - 1.0) < 0.01) { FitToWindow(); return; }
        // auf 100 % am Klickpunkt zoomen
        SetZoomAround(1.0 / Dpi, anchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2));
    }

    /// <summary>Zoom in DIP-pro-Pixel um den Punkt (Control-Koordinaten).</summary>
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
        var a = anchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        SetZoomAround(_s * factor, a);
    }

    public void SetZoomPercent(double percent) =>
        SetZoomAround(percent / 100.0 / Dpi, new Point(Bounds.Width / 2, Bounds.Height / 2));

    public void RotateBy(int degreesCw)
    {
        if (!HasContent) return;
        _rotation = (((_rotation + degreesCw) % 360) + 360) % 360;
        _rotate.Angle = _rotation;
        if (_fit) FitToWindow(); else { Clamp(); Apply(); }
    }

    /// <summary>Ansicht auflösungsunabhängig: Zoom als „DIP pro Bildbreite“ und der Bildpunkt in der Mitte (Anteile 0..1) – für den Vergleich zweier Bilder und RAW-Neuentwicklung.</summary>
    public (double ZoomNorm, Point Focus) GetView()
    {
        double aw = Bounds.Width, ah = Bounds.Height;
        if (!HasContent || aw < 1 || ah < 1) return (1, new Point(0.5, 0.5));
        double fx = 0.5 + (aw / 2 - _center.X) / (RW * _s);
        double fy = 0.5 + (ah / 2 - _center.Y) / (RH * _s);
        return (_s * RW, new Point(fx, fy));
    }

    public void SetView(double zoomNorm, Point focus)
    {
        double aw = Bounds.Width, ah = Bounds.Height;
        if (!HasContent || aw < 1 || ah < 1) return;
        _s = Math.Clamp(zoomNorm / RW, 0.02 / Dpi, 64.0 / Dpi);
        _fit = false;
        _center = new Point(aw / 2 - (focus.X - 0.5) * RW * _s, ah / 2 - (focus.Y - 0.5) * RH * _s);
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
        double aw = Bounds.Width, ah = Bounds.Height;
        double w = RW * _s, h = RH * _s;
        double cx = _center.X, cy = _center.Y;
        if (w <= aw) cx = aw / 2;
        else cx = Math.Clamp(cx, aw - w / 2, w / 2);
        if (h <= ah) cy = ah / 2;
        else cy = Math.Clamp(cy, ah - h / 2, h / 2);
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
        RenderOptions.SetBitmapInterpolationMode(_img, Zoom >= 2.0 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality);
        if (!OverlayInteractive)
        {
            Cursor = (RW * _s > Bounds.Width + 1 || RH * _s > Bounds.Height + 1)
                ? new Cursor(StandardCursorType.SizeAll)
                : Cursor.Default;
        }
        ZoomChanged?.Invoke();
    }

    // ------------------------------------------------------------------ Koordinaten
    /// <summary>Control-Punkt → Bildpixel (unrotierte Quelle).</summary>
    public Point ToImagePoint(Point controlPoint)
    {
        var m = Matrix.CreateTranslation(-_contentW / 2, -_contentH / 2)
              * Matrix.CreateRotation(_rotation * Math.PI / 180.0)
              * Matrix.CreateScale(_s, _s)
              * Matrix.CreateTranslation(_center.X, _center.Y);
        if (!m.TryInvert(out var inv)) return new Point();
        return inv.Transform(controlPoint);
    }

    // ------------------------------------------------------------------ Maus
    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!HasContent) return;
        double factor = Math.Pow(1.18, e.Delta.Y);
        SetZoomAround(_s * factor, e.GetPosition(this));
        e.Handled = true;
    }

    private void OnDown(object? sender, PointerPressedEventArgs e)
    {
        if (!HasContent) return;
        var pt = e.GetCurrentPoint(this);
        if (!pt.Properties.IsLeftButtonPressed) return;

        if (e.ClickCount == 2 && !OverlayInteractive)
        {
            ToggleFitActual(pt.Position);
            DoubleClickedContent?.Invoke();
            e.Handled = true;
            return;
        }
        if (OverlayInteractive)
        {
            _overlayDrag = true;
            e.Pointer.Capture(this);
            OverlayDragStarted?.Invoke(ToImagePoint(pt.Position));
            e.Handled = true;
            return;
        }
        _dragging = true;
        _dragStart = pt.Position;
        _centerStart = _center;
        e.Pointer.Capture(this);
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    private void OnMove(object? sender, PointerEventArgs e)
    {
        if (_overlayDrag) { OverlayDragMoved?.Invoke(ToImagePoint(e.GetPosition(this))); return; }
        if (!_dragging) return;
        var p = e.GetPosition(this);
        _center = new Point(_centerStart.X + (p.X - _dragStart.X), _centerStart.Y + (p.Y - _dragStart.Y));
        _fit = false;
        Clamp();
        Apply();
    }

    private void OnUp(object? sender, PointerReleasedEventArgs e)
    {
        if (_overlayDrag)
        {
            _overlayDrag = false;
            e.Pointer.Capture(null);
            OverlayDragEnded?.Invoke(ToImagePoint(e.GetPosition(this)));
            return;
        }
        if (_dragging)
        {
            _dragging = false;
            e.Pointer.Capture(null);
        }
    }
}
