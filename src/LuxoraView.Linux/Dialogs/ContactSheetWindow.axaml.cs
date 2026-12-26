using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LuxoraView.Printing;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// „Mehrere Bilder drucken“: verschiedene Bilder des Ordners auf einer Seite (1 bis 35 pro Seite, Kontaktabzug),
/// mit Seitenvorschau, Papier/Qualität/Drucker (CUPS), optionalen Dateinamen und PDF-Export.
/// </summary>
public partial class ContactSheetWindow : Window
{
    private const int ThumbSize = 120;

    private readonly List<ImgItem> _items = new();
    private readonly CancellationTokenSource _cts = new();

    private bool _loading = true;
    private bool _busy;
    private bool _closed;
    private int _page;
    private int _version;
    private Bitmap? _previewBitmap;

    public sealed class ImgItem : INotifyPropertyChanged
    {
        private Bitmap? _thumb;
        private bool _requested;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ImgItem(string path, int index) { FilePath = path; Index = index; }
        public string FilePath { get; }
        public int Index { get; }
        public string Name => Path.GetFileName(FilePath);

        /// <summary>Wird beim ersten Lesen (nur sichtbare Einträge) im Hintergrund geladen.</summary>
        public Bitmap? Thumb
        {
            get
            {
                if (!_requested) { _requested = true; _ = LoadAsync(); }
                return _thumb;
            }
        }

        private async Task LoadAsync()
        {
            try
            {
                var b = await ThumbnailService.GetAsync(FilePath, ThumbSize);
                if (b == null) return;
                _thumb = b;
                Dispatcher.UIThread.Post(() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb))));
            }
            catch { }
        }
    }

    private sealed record CountItem(int N, string Label)
    {
        public override string ToString() => Label;
    }

    public ContactSheetWindow() : this(Array.Empty<string>(), null) { }

    public ContactSheetWindow(IReadOnlyList<string> files, string? current)
    {
        InitializeComponent();
        Loc.Apply(this);

        Closed += (_, _) =>
        {
            _closed = true;
            _cts.Cancel();
            _cts.Dispose();
            DisposePreview();
        };

        BtnPrinterOptions.IsVisible = CupsPrinting.CanOpenPrinterSettings;

        int idx = 0;
        ImgItem? currentItem = null;
        foreach (var f in files)
        {
            if (FormatCatalog.Get(f)?.Kind == FormatKind.Video) continue;
            var it = new ImgItem(f, idx++);
            _items.Add(it);
            if (currentItem == null && string.Equals(f, current, StringComparison.OrdinalIgnoreCase)) currentItem = it;
        }
        LstImages.ItemsSource = _items;

        foreach (var n in new[] { 1, 2, 4, 6, 9, 12, 20, 35 })
        {
            string label = n == 1 ? Loc.T("Ganzseitig (1 pro Seite)")
                         : n == 35 ? Loc.T("35 pro Seite (Kontaktabzug)")
                         : Loc.F("{0} pro Seite", n);
            CmbPerPage.Items.Add(new CountItem(n, label));
        }
        CmbPerPage.SelectedIndex = 2;

        CmbPaper.Items.Add(CupsPrinting.DefaultA4);
        CmbPaper.SelectedIndex = 0;

        if (currentItem != null)
        {
            LstImages.SelectedItem = currentItem;
            LstImages.ScrollIntoView(currentItem);
        }

        _loading = false;
        Refresh();
        _ = LoadPrintersAsync();
    }

    // ---------------------------------------------------------------- Auswahl
    private List<ImgItem> Selected() =>
        LstImages.SelectedItems?.OfType<ImgItem>().OrderBy(i => i.Index).ToList() ?? new List<ImgItem>();

    private int PerPage => (CmbPerPage.SelectedItem as CountItem)?.N ?? 4;

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading || _busy) return;
        _page = 0;
        Refresh();
    }

    private void OnSelectAll(object? sender, RoutedEventArgs e) => LstImages.SelectAll();

    private void OnSelectNone(object? sender, RoutedEventArgs e) => LstImages.UnselectAll();

    private void OnSelectFromCurrent(object? sender, RoutedEventArgs e)
    {
        var first = Selected().FirstOrDefault();
        int start = first?.Index ?? 0;
        _loading = true;
        LstImages.UnselectAll();
        if (LstImages.SelectedItems != null)
        {
            for (int i = start; i < _items.Count; i++)
                LstImages.SelectedItems.Add(_items[i]);
        }
        _loading = false;
        _page = 0;
        Refresh();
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
    private PdfRenderer.ContactSheetPlan MakePlan(double aspect, int n)
    {
        var paper = CmbPaper.SelectedItem as CupsPrinting.PaperOption ?? CupsPrinting.DefaultA4;
        bool showCaption = ChkCaption.IsChecked == true;
        return PdfRenderer.MakeContactSheetPlan(paper.WidthPt, paper.HeightPt, aspect, n, showCaption);
    }

    private static async Task<double> PlanAspectAsync(IReadOnlyList<ImgItem> sel, CancellationToken ct)
    {
        double sum = 0;
        int cnt = 0;
        foreach (var it in sel.Take(12))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var b = await ThumbnailService.GetAsync(it.FilePath, ThumbSize, ct);
                if (b != null && b.PixelSize.Height > 0)
                {
                    sum += (double)b.PixelSize.Width / b.PixelSize.Height;
                    cnt++;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }
        return cnt == 0 ? 1.5 : Math.Clamp(sum / cnt, 0.4, 3.0);
    }

    private async void Refresh()
    {
        if (_loading || _busy || _closed) return;
        int ver = ++_version;
        var sel = Selected();
        int n = PerPage;
        LblSelected.Text = Loc.F("{0} von {1} ausgewählt", sel.Count, _items.Count);

        if (sel.Count == 0)
        {
            DisposePreview();
            PreviewFrame.IsVisible = false;
            LblPages.Text = Loc.T("Kein Bild ausgewählt.");
            BtnPrev.IsEnabled = BtnNext.IsEnabled = false;
            BtnPrint.IsEnabled = false;
            BtnSavePdf.IsEnabled = false;
            return;
        }

        int pages = (int)Math.Ceiling(sel.Count / (double)n);
        _page = Math.Clamp(_page, 0, pages - 1);

        double aspect;
        try { aspect = await PlanAspectAsync(sel, _cts.Token); }
        catch (OperationCanceledException) { return; }
        if (ver != _version || _closed) return;

        var plan = MakePlan(aspect, n);
        var cells = new List<PdfRenderer.CellEntry>();
        foreach (var it in sel.Skip(_page * n).Take(n))
        {
            Bitmap? b = null;
            try { b = await ThumbnailService.GetAsync(it.FilePath, ThumbSize, _cts.Token); }
            catch (OperationCanceledException) { return; }
            catch { }
            if (ver != _version || _closed) return;
            cells.Add(new PdfRenderer.CellEntry(b, it.Name));
        }

        bool fill = ChkFill.IsChecked == true;
        var preview = await Task.Run(() => PdfRenderer.RenderContactSheetPreview(plan, cells, fill));
        if (ver != _version || _closed)
        {
            preview.Dispose();
            return;
        }

        DisposePreview();
        _previewBitmap = preview;
        PreviewImage.Source = preview;
        PreviewFrame.IsVisible = true;

        var pageText = Loc.F("Seite {0} von {1} · {2} Bilder", _page + 1, pages, sel.Count);
        if (CurrentPrinter == null)
        {
            var hint = CupsPrinting.IsAvailable
                ? Loc.T("Kein Drucker gefunden.")
                : Loc.T("Kein CUPS-Druckdienst gefunden – als PDF speichern.");
            LblPages.Text = $"{pageText} · {hint}";
        }
        else
        {
            LblPages.Text = pageText;
        }

        BtnPrev.IsEnabled = _page > 0;
        BtnNext.IsEnabled = _page < pages - 1;
        BtnSavePdf.IsEnabled = !_busy && sel.Count > 0;
        BtnPrint.IsEnabled = !_busy && CurrentPrinter != null && sel.Count > 0;
    }

    private void DisposePreview()
    {
        if (_previewBitmap == null) return;
        PreviewImage.Source = null;
        _previewBitmap.Dispose();
        _previewBitmap = null;
    }

    private void OnPrevPage(object? sender, RoutedEventArgs e) { if (_page > 0) { _page--; Refresh(); } }
    private void OnNextPage(object? sender, RoutedEventArgs e) { _page++; Refresh(); }

    private void OnOptionChanged(object? sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _page = 0;
        Refresh();
    }

    // ---------------------------------------------------------------- Aktionen
    private void SetBusy(bool busy)
    {
        _busy = busy;
        OptionsPanel.IsEnabled = !busy;
        LstImages.IsEnabled = !busy;
        BtnPrinterOptions.IsEnabled = !busy;
        BtnSavePdf.IsEnabled = !busy && Selected().Count > 0;
        BtnPrint.IsEnabled = !busy && CurrentPrinter != null && Selected().Count > 0;
        BtnPrev.IsEnabled = BtnNext.IsEnabled = !busy;
    }

    private void OnPrinterOptions(object? sender, RoutedEventArgs e)
    {
        CupsPrinting.OpenPrinterSettings(CurrentPrinter?.Name);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private async Task<(PdfRenderer.ContactSheetPlan Plan, List<IReadOnlyList<PdfRenderer.CellEntry>> Pages)> BuildPagesAsync(
        IReadOnlyList<ImgItem> sel,
        int perPage,
        CancellationToken ct)
    {
        double aspect = await PlanAspectAsync(sel, ct);
        var plan = MakePlan(aspect, perPage);

        // Auflösung: höchstens 300 dpi für die Zellgröße (begrenzt den Arbeitsspeicher)
        int dpi = (CmbQuality.SelectedItem as CupsPrinting.QualityOption)?.Dpi is int d ? Math.Clamp(d, 150, 300) : 300;
        int maxPx = Math.Max(64, (int)Math.Ceiling(Math.Max(plan.CellW, plan.ImgH) / PdfRenderer.PtPerInch * dpi));

        var pages = new List<IReadOnlyList<PdfRenderer.CellEntry>>();
        int done = 0;
        for (int start = 0; start < sel.Count; start += perPage)
        {
            var cells = new List<PdfRenderer.CellEntry>();
            foreach (var it in sel.Skip(start).Take(perPage))
            {
                ct.ThrowIfCancellationRequested();
                LblPages.Text = Loc.F("Lade Bild {0} von {1} …", ++done, sel.Count);
                Bitmap? bmp = null;
                try
                {
                    var li = await ImageLoader.LoadAsync(it.FilePath, ct);
                    if (li.First != null) bmp = ImageOps.Downscale(li.First, maxPx);
                }
                catch (OperationCanceledException) { throw; }
                catch { }
                cells.Add(new PdfRenderer.CellEntry(bmp, it.Name));
            }
            pages.Add(cells);
        }
        return (plan, pages);
    }

    private async void OnSavePdf(object? sender, RoutedEventArgs e)
    {
        var sel = Selected();
        if (sel.Count == 0 || _busy) return;
        var top = TopLevel.GetTopLevel(this);
        if (top?.StorageProvider == null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Als PDF speichern"),
            SuggestedFileName = "Kontaktabzug.pdf",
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

        int n = PerPage;
        bool fill = ChkFill.IsChecked == true;
        SetBusy(true);
        try
        {
            var (plan, pages) = await BuildPagesAsync(sel, n, _cts.Token);
            if (_closed) return;

            var title = "LuxoraView – " + Loc.F("{0} Bilder", sel.Count);
            await using var stream = await file.OpenWriteAsync();
            await Task.Run(() => PdfRenderer.CreateContactSheetPdf(stream, plan, pages, fill, title), _cts.Token);
            if (!_closed) Close(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (_closed) return;
            SetBusy(false);
            await Msg.ShowAsync(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MsgButtons.Ok, MsgIcon.Warning);
            Refresh();
        }
    }

    private async void OnPrint(object? sender, RoutedEventArgs e)
    {
        var printer = CurrentPrinter;
        var sel = Selected();
        if (printer == null || sel.Count == 0 || _busy) return;

        int n = PerPage;
        bool fill = ChkFill.IsChecked == true;
        var paper = CmbPaper.SelectedItem as CupsPrinting.PaperOption;
        var quality = CmbQuality.SelectedItem as CupsPrinting.QualityOption;
        var color = CmbColor.IsVisible ? CmbColor.SelectedItem as CupsPrinting.ChoiceOption : null;
        var duplex = CmbDuplex.IsVisible ? CmbDuplex.SelectedItem as CupsPrinting.ChoiceOption : null;

        SetBusy(true);
        string? tempPdf = null;
        try
        {
            var (plan, pages) = await BuildPagesAsync(sel, n, _cts.Token);
            if (_closed) return;

            var title = "LuxoraView – " + Loc.F("{0} Bilder", sel.Count);
            tempPdf = Path.Combine(Path.GetTempPath(), $"luxoraview-contact-{Guid.NewGuid():N}.pdf");
            await Task.Run(() =>
            {
                using var fs = File.Create(tempPdf);
                PdfRenderer.CreateContactSheetPdf(fs, plan, pages, fill, title);
            }, _cts.Token);

            var job = new CupsPrinting.PrintJobOptions
            {
                PrinterName = printer.Name,
                JobTitle = title,
                Copies = 1,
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
            Refresh();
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
