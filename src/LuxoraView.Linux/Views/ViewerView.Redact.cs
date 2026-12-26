using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LuxoraView.Dialogs;
using LuxoraView.Services;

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
            var r = NormalizeRect(_drawStart, p);
            Canvas.SetLeft(_tempRect, r.X);
            Canvas.SetTop(_tempRect, r.Y);
            _tempRect.Width = Math.Max(1, r.Width);
            _tempRect.Height = Math.Max(1, r.Height);
        };
        Surface.OverlayDragEnded += p =>
        {
            if (_tempRect != null) { Surface.Overlay.Children.Remove(_tempRect); _tempRect = null; }
            var r = NormalizeRect(_drawStart, p).Intersect(new Rect(0, 0, Surface.ContentPixelWidth, Surface.ContentPixelHeight));
            if (r.Width < 4 || r.Height < 4) return;
            _redactions.Add(new RedactItem { Kind = RedactKind.Manual, Box = r });
            RefreshOverlay();
        };
    }

    private static Rect NormalizeRect(Point a, Point b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));

    public void OpenRedactPanel()
    {
        if (_current?.First == null) return;
        EnsureRedactEvents();
        RedactPanel.IsVisible = true;
        OcrStatus.Text = _ocr == null
            ? Loc.T("„Text erkennen“ startet die Texterkennung. Gefundene Telefonnummern, E-Mails und Adressen werden rot markiert.")
            : Loc.F("{0} Zeilen erkannt ({1}).", _ocr.Lines.Count, _ocr.LanguageTag);
        RefreshOverlay();
    }

    private void CloseRedactPanel()
    {
        RedactPanel.IsVisible = false;
        SetDrawMode(false);
        Surface.Overlay.Children.Clear();
    }

    private void OnCloseRedact(object? sender, RoutedEventArgs e) => CloseRedactPanel();

    private void ClearRedactionState()
    {
        _redactions.Clear();
        _ocr = null;
        SetDrawMode(false);
        Surface.Overlay.Children.Clear();
        if (RedactPanel.IsVisible)
            OcrStatus.Text = Loc.T("Neues Bild – „Text erkennen“ erneut ausführen.");
    }

    // ------------------------------------------------------------ OCR
    private async void OnRunOcr(object? sender, RoutedEventArgs e)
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
        return NormalizeRect(a, b);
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
            CustomTerms = (CustomTerms.Text ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        };
        foreach (var it in RedactionDetector.Detect(_ocr, opt)) _redactions.Add(it);
        RefreshOverlay();
    }

    private void OnDetectOptionChanged(object? sender, RoutedEventArgs e) => RunDetection();
    private void OnCustomTermsChanged(object? sender, TextChangedEventArgs e) { if (_ocr != null) RunDetection(); }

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
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        if (dashed) rect.StrokeDashArray = new AvaloniaList<double> { 4, 3 };
        Canvas.SetLeft(rect, box.X);
        Canvas.SetTop(rect, box.Y);
        return rect;
    }

    private void RefreshOverlay()
    {
        Surface.Overlay.Children.Clear();
        if (!RedactPanel.IsVisible) return;
        foreach (var item in _redactions)
        {
            var shape = MakeShape(item.Box);
            ToolTip.SetTip(shape, item.Label + Loc.T(" – Klick entfernt die Markierung"));
            shape.Tag = item;
            shape.PointerPressed += (s, e) =>
            {
                if (_drawMode || !e.GetCurrentPoint(shape).Properties.IsLeftButtonPressed) return;
                if (s is Control { Tag: RedactItem ri }) { _redactions.Remove(ri); RefreshOverlay(); }
                e.Handled = true;
            };
            Surface.Overlay.Children.Add(shape);
        }
    }

    private void OnRemoveRedaction(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: RedactItem ri }) { _redactions.Remove(ri); RefreshOverlay(); }
    }

    private void OnClearRedactions(object? sender, RoutedEventArgs e) { _redactions.Clear(); RefreshOverlay(); }

    private void OnToggleDrawMode(object? sender, RoutedEventArgs e) => SetDrawMode(!_drawMode);

    private void SetDrawMode(bool on)
    {
        _drawMode = on;
        Surface.OverlayInteractive = on;
        BtnDrawMode.Content = on ? Loc.T("Zeichnen beenden") : Loc.T("Rechteck zeichnen");
        Surface.Cursor = on ? new Cursor(StandardCursorType.Cross) : Cursor.Default;
    }

    // ------------------------------------------------------------ Speichern / Kopieren
    private async void OnSaveRedacted(object? sender, RoutedEventArgs e)
    {
        var baseBmp = GetDisplayedBitmap(applyViewRotation: false);
        var top = TopLevel.GetTopLevel(this);
        if (baseBmp == null || _nav.Current == null || top == null) return;
        if (_redactions.Count == 0) { ShowToast(Loc.T("Keine Markierungen vorhanden.")); return; }

        var dir = System.IO.Path.GetDirectoryName(_nav.Current)!;
        var name = System.IO.Path.GetFileNameWithoutExtension(_nav.Current) + "_geschwaerzt.png";
        IStorageFolder? startFolder = null;
        try { startFolder = await top.StorageProvider.TryGetFolderFromPathAsync(dir); } catch { }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Geschwärzte Kopie speichern"),
            SuggestedStartLocation = startFolder,
            SuggestedFileName = name,
            DefaultExtension = "png",
            FileTypeChoices = new[]
            {
                new FilePickerFileType(Loc.T("PNG (verlustfrei)")) { Patterns = new[] { "*.png" } },
                new FilePickerFileType("JPEG") { Patterns = new[] { "*.jpg", "*.jpeg" } }
            }
        });
        var outPath = file?.TryGetLocalPath();
        if (string.IsNullOrEmpty(outPath)) return;

        try
        {
            var burned = ImageOps.BurnRectangles(baseBmp, _redactions.Select(r => r.Box));
            burned = ImageOps.Rotate(burned, Surface.ViewRotation);
            ImageOps.Save(burned, outPath, jpegQuality: 95);

            ShowToast(Loc.T("Geschwärzte Kopie gespeichert"));
            await OpenPathAsync(outPath);
        }
        catch (Exception ex)
        {
            await Msg.ShowAsync(OwnerWindow, ex.Message, Loc.T("Speichern fehlgeschlagen"), MsgButtons.Ok, MsgIcon.Warning);
        }
    }

    private async void OnCopyOcrText(object? sender, RoutedEventArgs e)
    {
        if (_ocr == null || string.IsNullOrWhiteSpace(_ocr.FullText)) { ShowToast(Loc.T("Noch kein Text erkannt.")); return; }
        var cb = TopLevel.GetTopLevel(this)?.Clipboard;
        if (cb == null) return;
        try { await cb.SetTextAsync(_ocr.FullText); ShowToast(Loc.T("Erkannter Text kopiert")); } catch { }
    }
}
