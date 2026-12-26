using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LuxoraView.Services;
using Microsoft.Win32;

namespace LuxoraView.Views;

/// <summary>OCR und Schwärzen: Texterkennung, automatische Markierung sensibler Daten, manuelle Rechtecke, Speichern einer geschwärzten Kopie.</summary>
public partial class ViewerView
{
    private readonly ObservableCollection<RedactItem> _redactions = new();
    private OcrOutcome? _ocr;
    private bool _redactEventsHooked;
    private bool _drawMode;
    private Rectangle? _tempRect;
    private Point _drawStart;

    private void EnsureRedactEvents()
    {
        if (_redactEventsHooked) return;
        _redactEventsHooked = true;
        RedactList.ItemsSource = _redactions;
        Surface.OverlayDragStarted += p =>
        {
            _drawStart = p;
            _tempRect = MakeShape(new Rect(p, new Size(1, 1)), dashed: true);
            Surface.Overlay.Children.Add(_tempRect);
        };
        Surface.OverlayDragMoved += p =>
        {
            if (_tempRect == null) return;
            var r = new Rect(_drawStart, p);
            System.Windows.Controls.Canvas.SetLeft(_tempRect, r.X);
            System.Windows.Controls.Canvas.SetTop(_tempRect, r.Y);
            _tempRect.Width = Math.Max(1, r.Width);
            _tempRect.Height = Math.Max(1, r.Height);
        };
        Surface.OverlayDragEnded += p =>
        {
            if (_tempRect != null) { Surface.Overlay.Children.Remove(_tempRect); _tempRect = null; }
            var r = new Rect(_drawStart, p);
            r.Intersect(new Rect(0, 0, Surface.ContentPixelWidth, Surface.ContentPixelHeight));
            if (r.IsEmpty || r.Width < 4 || r.Height < 4) return;
            _redactions.Add(new RedactItem { Kind = RedactKind.Manual, Box = r });
            RefreshOverlay();
        };
    }

    public void OpenRedactPanel()
    {
        if (_current?.First == null) return;
        EnsureRedactEvents();
        RedactPanel.Visibility = Visibility.Visible;
        OcrStatus.Text = _ocr == null
            ? Loc.T("„Text erkennen“ startet die Windows-Texterkennung. Gefundene Telefonnummern, E-Mails und Adressen werden rot markiert.")
            : Loc.F("{0} Zeilen erkannt ({1}).", _ocr.Lines.Count, _ocr.LanguageTag);
        RefreshOverlay();
    }

    private void CloseRedactPanel()
    {
        RedactPanel.Visibility = Visibility.Collapsed;
        SetDrawMode(false);
        Surface.Overlay.Children.Clear();
    }

    private void OnCloseRedact(object sender, RoutedEventArgs e) => CloseRedactPanel();

    private void ClearRedactionState()
    {
        _redactions.Clear();
        _ocr = null;
        SetDrawMode(false);
        Surface.Overlay.Children.Clear();
        if (RedactPanel.Visibility == Visibility.Visible)
            OcrStatus.Text = Loc.T("Neues Bild – „Text erkennen“ erneut ausführen.");
    }

    // ------------------------------------------------------------ OCR
    private async void OnRunOcr(object sender, RoutedEventArgs e)
    {
        var rotated = GetDisplayedBitmap(applyViewRotation: true);
        if (rotated == null) return;
        int rot = Surface.ViewRotation;
        OcrStatus.Text = Loc.T("Erkenne Text …");
        try
        {
            var res = await OcrService.RecognizeAsync(rotated, SettingsStore.Current.OcrLanguageTag);

            // Koordinaten zurück in den Bildraum der unrotierten Anzeige rechnen
            double bw = Surface.ContentPixelWidth, bh = Surface.ContentPixelHeight;
            foreach (var line in res.Lines)
                for (int i = 0; i < line.Words.Count; i++)
                    line.Words[i] = line.Words[i] with { Box = RotateBack(line.Words[i].Box, rot, bw, bh) };

            _ocr = res;
            OcrStatus.Text = res.Lines.Count == 0
                ? Loc.T("Kein Text erkannt.")
                : Loc.F("{0} Zeilen erkannt ({1}).", res.Lines.Count, res.LanguageTag);
            RunDetection();
        }
        catch (Exception ex)
        {
            OcrStatus.Text = Loc.T("OCR fehlgeschlagen: ") + ex.Message;
        }
    }

    /// <summary>Rechteck aus dem um <paramref name="rotCw"/>° gedrehten Bild in das Originalbild (bw × bh) zurückrechnen.</summary>
    private static Rect RotateBack(Rect r, int rotCw, double bw, double bh)
    {
        Point Map(Point p) => rotCw switch
        {
            90 => new Point(p.Y, bh - p.X),
            180 => new Point(bw - p.X, bh - p.Y),
            270 => new Point(bw - p.Y, p.X),
            _ => p
        };
        var a = Map(new Point(r.Left, r.Top));
        var b = Map(new Point(r.Right, r.Bottom));
        return new Rect(a, b);
    }

    private void RunDetection()
    {
        if (_ocr == null) return;
        for (int i = _redactions.Count - 1; i >= 0; i--)
            if (_redactions[i].Kind != RedactKind.Manual) _redactions.RemoveAt(i);

        var opt = new DetectOptions
        {
            Email = ChkEmail.IsChecked == true,
            Phone = ChkPhone.IsChecked == true,
            Address = ChkAddress.IsChecked == true,
            Iban = ChkIban.IsChecked == true,
            Url = ChkUrl.IsChecked == true,
            CustomTerms = CustomTerms.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        };
        foreach (var it in RedactionDetector.Detect(_ocr, opt)) _redactions.Add(it);
        RefreshOverlay();
    }

    private void OnDetectOptionChanged(object sender, RoutedEventArgs e) => RunDetection();
    private void OnCustomTermsChanged(object sender, TextChangedEventArgs e) { if (_ocr != null) RunDetection(); }

    // ------------------------------------------------------------ Overlay
    private Rectangle MakeShape(Rect box, bool dashed = false)
    {
        double thick = Math.Max(1.5, Surface.ContentPixelWidth / 500.0);
        var rect = new Rectangle
        {
            Width = Math.Max(1, box.Width),
            Height = Math.Max(1, box.Height),
            Fill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x3B, 0x30)),
            Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)),
            StrokeThickness = thick,
            Cursor = Cursors.Hand
        };
        if (dashed) rect.StrokeDashArray = new DoubleCollection { 4, 3 };
        System.Windows.Controls.Canvas.SetLeft(rect, box.X);
        System.Windows.Controls.Canvas.SetTop(rect, box.Y);
        return rect;
    }

    private void RefreshOverlay()
    {
        Surface.Overlay.Children.Clear();
        if (RedactPanel.Visibility != Visibility.Visible) return;
        foreach (var item in _redactions)
        {
            var shape = MakeShape(item.Box);
            shape.ToolTip = item.Label + Loc.T(" – Klick entfernt die Markierung");
            shape.Tag = item;
            shape.MouseLeftButtonDown += (s, e) =>
            {
                if (_drawMode) return;
                if (((FrameworkElement)s).Tag is RedactItem ri) { _redactions.Remove(ri); RefreshOverlay(); }
                e.Handled = true;
            };
            item.Shape = shape;
            Surface.Overlay.Children.Add(shape);
        }
    }

    private void OnRemoveRedaction(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is RedactItem ri) { _redactions.Remove(ri); RefreshOverlay(); }
    }

    private void OnClearRedactions(object sender, RoutedEventArgs e) { _redactions.Clear(); RefreshOverlay(); }

    private void OnToggleDrawMode(object sender, RoutedEventArgs e) => SetDrawMode(!_drawMode);

    private void SetDrawMode(bool on)
    {
        _drawMode = on;
        Surface.OverlayInteractive = on;
        BtnDrawMode.Content = on ? Loc.T("Zeichnen beenden") : Loc.T("Rechteck zeichnen");
        Surface.Cursor = on ? Cursors.Cross : Cursors.Arrow;
    }

    // ------------------------------------------------------------ Speichern / Kopieren
    private async void OnSaveRedacted(object sender, RoutedEventArgs e)
    {
        var baseBmp = GetDisplayedBitmap(applyViewRotation: false);
        if (baseBmp == null || _nav.Current == null) return;
        if (_redactions.Count == 0) { ShowToast(Loc.T("Keine Markierungen vorhanden.")); return; }

        var dir = System.IO.Path.GetDirectoryName(_nav.Current)!;
        var name = System.IO.Path.GetFileNameWithoutExtension(_nav.Current) + "_geschwaerzt";
        var dlg = new SaveFileDialog
        {
            Title = Loc.T("Geschwärzte Kopie speichern"),
            InitialDirectory = dir,
            FileName = name,
            DefaultExt = ".png",
            Filter = Loc.T("PNG (verlustfrei)|*.png|JPEG|*.jpg"),
            AddExtension = true
        };
        if (dlg.ShowDialog(OwnerWindow) != true) return;

        try
        {
            var burned = ImageOps.BurnRectangles(baseBmp, _redactions.Select(r => r.Box));
            burned = ImageOps.Rotate(burned, Surface.ViewRotation);

            BitmapEncoder enc = dlg.FilterIndex == 2 || dlg.FileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                ? new JpegBitmapEncoder { QualityLevel = 95 }
                : new PngBitmapEncoder();
            // Flatten für JPEG (kein Alpha)
            BitmapSource toSave = burned;
            if (enc is JpegBitmapEncoder) toSave = new FormatConvertedBitmap(burned, PixelFormats.Bgr24, null, 0);
            enc.Frames.Add(BitmapFrame.Create(toSave));   // keine Metadaten des Originals
            using (var fs = File.Create(dlg.FileName)) enc.Save(fs);

            ShowToast(Loc.T("Geschwärzte Kopie gespeichert"));
            await OpenPathAsync(dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(OwnerWindow, ex.Message, Loc.T("Speichern fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCopyOcrText(object sender, RoutedEventArgs e)
    {
        if (_ocr == null || string.IsNullOrWhiteSpace(_ocr.FullText)) { ShowToast(Loc.T("Noch kein Text erkannt.")); return; }
        try { Clipboard.SetText(_ocr.FullText); ShowToast(Loc.T("Erkannter Text kopiert")); } catch { }
    }
}
