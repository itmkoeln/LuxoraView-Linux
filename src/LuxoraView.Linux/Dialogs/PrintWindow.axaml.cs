using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LuxoraView.Platform;
using LuxoraView.Printing;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// Druckdialog im Stil der Fotoanzeige: Vorschau, Drucker (CUPS), Papier, Qualität, Layouts (Ganzseite, Fotoformate …),
/// Anzahl sowie PDF-Export.
/// </summary>
public partial class PrintWindow : Window
{
    private readonly Bitmap _bmp;
    private readonly string _title;
    private readonly bool _imageLandscape;
    private readonly CancellationTokenSource _cts = new();

    private bool _loading = true;
    private bool _busy;
    private bool _closed;
    private Bitmap? _previewBitmap;

    private sealed record LayoutItem(string Name, double WCm, double HCm)
    {
        public bool IsFull => WCm <= 0;
        public override string ToString() => Name;
    }

    public PrintWindow()
    {
        InitializeComponent();
        _bmp = null!;
        _title = "";
    }

    public PrintWindow(Bitmap bmp, string title)
    {
        InitializeComponent();
        Loc.Apply(this);
        _bmp = bmp;
        _title = title;
        _imageLandscape = bmp.PixelSize.Width >= bmp.PixelSize.Height;

        Closed += (_, _) =>
        {
            _closed = true;
            _cts.Cancel();
            _cts.Dispose();
            DisposePreview();
        };

        BtnPrinterOptions.IsVisible = CupsPrinting.CanOpenPrinterSettings;

        LstLayout.Items.Add(new LayoutItem(Loc.T("Ganzseitiges Foto"), 0, 0));
        LstLayout.Items.Add(new LayoutItem(Loc.T("20 × 25 cm"), 20, 25));
        LstLayout.Items.Add(new LayoutItem(Loc.T("13 × 18 cm"), 13, 18));
        LstLayout.Items.Add(new LayoutItem(Loc.T("10 × 15 cm"), 10, 15));
        LstLayout.Items.Add(new LayoutItem(Loc.T("9 × 13 cm"), 9, 13));
        LstLayout.Items.Add(new LayoutItem(Loc.T("Brieftasche (6 × 9 cm)"), 6, 9));
        LstLayout.Items.Add(new LayoutItem(Loc.T("Passbild (3,5 × 4,5 cm)"), 3.5, 4.5));
        LstLayout.SelectedIndex = 0;

        CmbPaper.Items.Add(CupsPrinting.DefaultA4);
        CmbPaper.SelectedIndex = 0;

        _loading = false;
        Refresh();
        _ = LoadPrintersAsync();
    }

    /// <summary>
    /// Druckt je nach Einstellung <see cref="AppSettings.PrintPhotoStyle"/>:
    /// bei <c>true</c> über diesen Dialog, bei <c>false</c> wird unter Linux eine PDF erzeugt und
    /// mit dem Standard-PDF-Programm (<see cref="Proc.Open"/>) zum Drucken geöffnet.
    /// </summary>
    public static async Task<bool?> ShowOrPrintAsync(Window owner, Bitmap bmp, string title)
    {
        if (SettingsStore.Current.PrintPhotoStyle)
            return await new PrintWindow(bmp, title).ShowDialog<bool?>(owner);

        await PrintStandardAsync(bmp, title);
        return true;
    }

    /// <summary>
    /// Ersatz für den Windows-Standard-Druckdialog (<c>PrintPhotoStyle = false</c>):
    /// erzeugt eine PDF-Seite und öffnet sie im Standard-PDF-Programm.
    /// </summary>
    public static async Task PrintStandardAsync(Bitmap bmp, string title)
    {
        var pdfPath = await Task.Run(() => PdfRenderer.CreateStandardTempPdf(bmp, title));
        if (!Proc.Open(pdfPath))
            throw new InvalidOperationException(Loc.T("Das PDF-Programm konnte nicht geöffnet werden."));
    }

    // ---------------------------------------------------------------- Drucker / Optionen (CUPS)
    private CupsPrinting.PrinterInfo? CurrentPrinter => CmbPrinter.SelectedItem as CupsPrinting.PrinterInfo;

    private async Task LoadPrintersAsync()
    {
        try
        {
            var printers = await CupsPrinting.GetPrintersAsync(_cts.Token);
            if (_closed) return;

            _loading = true;
            CmbPrinter.Items.Clear();
            foreach (var p in printers) CmbPrinter.Items.Add(p);

            if (CmbPrinter.Items.Count == 0)
            {
                BtnPrint.IsEnabled = false;
                LblQuality.IsVisible = CmbQuality.IsVisible = false;
                LblColor.IsVisible = CmbColor.IsVisible = false;
                LblDuplex.IsVisible = CmbDuplex.IsVisible = false;
                _loading = false;
                Refresh();
                return;
            }

            var sel = printers.FirstOrDefault(p => p.IsDefault) ?? printers[0];
            CmbPrinter.SelectedItem = sel;
            _loading = false;
            await LoadPrinterOptionsAsync(sel.Name);
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (_closed) return;
            _loading = false;
            BtnPrint.IsEnabled = false;
            Refresh();
        }
    }

    private async Task LoadPrinterOptionsAsync(string printerName)
    {
        try
        {
            var opts = await CupsPrinting.GetPrinterOptionsAsync(printerName, _cts.Token);
            if (_closed) return;

            _loading = true;

            CmbPaper.Items.Clear();
            foreach (var p in opts.Papers) CmbPaper.Items.Add(p);
            if (CmbPaper.Items.Count == 0) CmbPaper.Items.Add(CupsPrinting.DefaultA4);
            CmbPaper.SelectedItem = opts.Papers.FirstOrDefault(p => p.IsDefault)
                ?? opts.Papers.FirstOrDefault(p => p.Label.StartsWith("A4", StringComparison.OrdinalIgnoreCase))
                ?? CmbPaper.Items[0];

            CmbQuality.Items.Clear();
            foreach (var q in opts.Qualities) CmbQuality.Items.Add(q);
            LblQuality.IsVisible = CmbQuality.IsVisible = CmbQuality.Items.Count > 0;
            if (CmbQuality.Items.Count > 0)
                CmbQuality.SelectedItem = opts.Qualities.FirstOrDefault(q => q.IsDefault) ?? CmbQuality.Items[0];

            CmbColor.Items.Clear();
            foreach (var c in opts.ColorModels) CmbColor.Items.Add(c);
            LblColor.IsVisible = CmbColor.IsVisible = CmbColor.Items.Count > 1;
            if (CmbColor.Items.Count > 0)
                CmbColor.SelectedItem = opts.ColorModels.FirstOrDefault(c => c.IsDefault) ?? CmbColor.Items[0];

            CmbDuplex.Items.Clear();
            foreach (var d in opts.DuplexModes) CmbDuplex.Items.Add(d);
            LblDuplex.IsVisible = CmbDuplex.IsVisible = CmbDuplex.Items.Count > 1;
            if (CmbDuplex.Items.Count > 0)
                CmbDuplex.SelectedItem = opts.DuplexModes.FirstOrDefault(d => d.IsDefault) ?? CmbDuplex.Items[0];

            BtnPrint.IsEnabled = !_busy && CurrentPrinter != null;
            _loading = false;
            Refresh();
        }
        catch (OperationCanceledException) { }
        catch
        {
            _loading = false;
            if (!_closed) Refresh();
        }
    }

    private async void OnPrinterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var p = CurrentPrinter;
        if (p == null) return;
        await LoadPrinterOptionsAsync(p.Name);
    }

    // ---------------------------------------------------------------- Layout / Vorschau
    private PdfRenderer.PhotoPlan MakePlan()
    {
        var paper = CmbPaper.SelectedItem as CupsPrinting.PaperOption ?? CupsPrinting.DefaultA4;
        var layout = LstLayout.SelectedItem as LayoutItem ?? new LayoutItem("", 0, 0);
        return PdfRenderer.MakePhotoPlan(paper.WidthPt, paper.HeightPt, layout.WCm, layout.HCm, _imageLandscape);
    }

    private int CopyCount()
    {
        var text = TxtCopies.Text?.Trim() ?? "";
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) n = 1;
        return Math.Clamp(n, 1, 500);
    }

    private void Refresh()
    {
        if (_loading || _closed) return;
        var plan = MakePlan();
        var layout = LstLayout.SelectedItem as LayoutItem;
        int copies = CopyCount();
        int perPage = layout?.IsFull == true ? 1 : plan.PerPage;
        int pages = (int)Math.Ceiling(copies / (double)perPage);
        bool fill = ChkFill.IsChecked == true;

        var preview = PdfRenderer.RenderPhotoPreview(_bmp, plan, Math.Min(copies, perPage), fill);
        DisposePreview();
        _previewBitmap = preview;
        PreviewImage.Source = preview;
        PreviewFrame.IsVisible = true;

        var summary = Loc.F("{0} Abzug(e) auf {1} Seite(n) – {2} pro Seite", copies, pages, perPage);
        if (CurrentPrinter == null)
        {
            var hint = CupsPrinting.IsAvailable
                ? Loc.T("Kein Drucker gefunden.")
                : Loc.T("Kein CUPS-Druckdienst gefunden – als PDF speichern.");
            LblPages.Text = $"{summary} · {hint}";
        }
        else
        {
            LblPages.Text = summary;
        }
    }

    private void DisposePreview()
    {
        if (_previewBitmap == null) return;
        PreviewImage.Source = null;
        _previewBitmap.Dispose();
        _previewBitmap = null;
    }

    private void OnOptionChanged(object? sender, RoutedEventArgs e)
    {
        if (!_loading) Refresh();
    }

    private void OnCopiesChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_loading) Refresh();
    }

    // ---------------------------------------------------------------- Aktionen
    private void SetBusy(bool busy)
    {
        _busy = busy;
        OptionsPanel.IsEnabled = !busy;
        BtnSavePdf.IsEnabled = !busy;
        BtnPrinterOptions.IsEnabled = !busy;
        BtnPrint.IsEnabled = !busy && CurrentPrinter != null;
    }

    private void OnPrinterOptions(object? sender, RoutedEventArgs e)
    {
        CupsPrinting.OpenPrinterSettings(CurrentPrinter?.Name);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private async void OnSavePdf(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var baseName = Path.GetFileNameWithoutExtension(_title);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Bild";

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Als PDF speichern"),
            SuggestedFileName = baseName + ".pdf",
            DefaultExtension = "pdf",
            FileTypeChoices = new[]
            {
                new FilePickerFileType(Loc.T("PDF-Dokument"))
                {
                    Patterns = new[] { "*.pdf" },
                    MimeTypes = new[] { "application/pdf" }
                }
            }
        });
        if (file == null || _closed) return;

        SetBusy(true);
        try
        {
            var plan = MakePlan();
            var layout = LstLayout.SelectedItem as LayoutItem;
            bool isFull = layout?.IsFull == true;
            int copies = CopyCount();
            bool fill = ChkFill.IsChecked == true;

            await using var stream = await file.OpenWriteAsync();
            await Task.Run(() => PdfRenderer.CreatePhotoPdf(stream, _bmp, plan, copies, fill, isFull, "LuxoraView – " + _title));
            if (!_closed) Close(true);
        }
        catch (Exception ex)
        {
            if (_closed) return;
            SetBusy(false);
            await Msg.ShowAsync(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MsgButtons.Ok, MsgIcon.Warning);
        }
    }

    private async void OnPrint(object? sender, RoutedEventArgs e)
    {
        var printer = CurrentPrinter;
        if (printer == null || _busy) return;

        SetBusy(true);
        string? tempPdf = null;
        try
        {
            var plan = MakePlan();
            var layout = LstLayout.SelectedItem as LayoutItem;
            bool isFull = layout?.IsFull == true;
            int copies = CopyCount();
            bool fill = ChkFill.IsChecked == true;
            var paper = CmbPaper.SelectedItem as CupsPrinting.PaperOption;
            var quality = CmbQuality.SelectedItem as CupsPrinting.QualityOption;
            var color = CmbColor.IsVisible ? CmbColor.SelectedItem as CupsPrinting.ChoiceOption : null;
            var duplex = CmbDuplex.IsVisible ? CmbDuplex.SelectedItem as CupsPrinting.ChoiceOption : null;

            tempPdf = Path.Combine(Path.GetTempPath(), $"luxoraview-print-{Guid.NewGuid():N}.pdf");
            await Task.Run(() => PdfRenderer.CreatePhotoPdf(tempPdf, _bmp, plan, copies, fill, isFull, "LuxoraView – " + _title), _cts.Token);

            var job = new CupsPrinting.PrintJobOptions
            {
                PrinterName = printer.Name,
                JobTitle = "LuxoraView – " + _title,
                Copies = 1, // Abzüge sind bereits im Seitenlayout enthalten
                Media = paper?.CupsName,
                Landscape = plan.Landscape,
                FitToPage = true,
                Quality = quality,
                ColorModel = color,
                Duplex = duplex
            };

            await CupsPrinting.PrintPdfAsync(tempPdf, job, _cts.Token);
            if (!_closed) Close(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_closed) return;
            SetBusy(false);
            await Msg.ShowAsync(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MsgButtons.Ok, MsgIcon.Warning);
        }
        finally
        {
            if (tempPdf != null)
            {
                try { File.Delete(tempPdf); } catch { }
            }
        }
    }
}
