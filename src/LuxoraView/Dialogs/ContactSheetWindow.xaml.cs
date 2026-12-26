using System.ComponentModel;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// „Mehrere Bilder drucken“: verschiedene Bilder des Ordners auf einer Seite (2 bis 35 pro Seite, Kontaktabzug),
/// mit Seitenvorschau, Papier/Qualität/Drucker und optionalen Dateinamen.
/// </summary>
public partial class ContactSheetWindow : Window
{
    private const double Dip = 96.0;
    private const double CmToDip = Dip / 2.54;
    private const double MarginDip = 0.5 * CmToDip;
    private const double GapDip = 0.3 * CmToDip;
    private const double CaptionH = 14;                 // Höhe der Dateinamenzeile
    private const int ThumbSize = 120;

    private readonly List<ImgItem> _items = new();
    private bool _loading = true;
    private bool _busy;
    private bool _closed;
    private int _page;
    private int _version;
    private PrintTicket? _baseTicket;

    public sealed class ImgItem : INotifyPropertyChanged
    {
        private BitmapSource? _thumb;
        private bool _requested;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ImgItem(string path, int index) { FilePath = path; Index = index; }
        public string FilePath { get; }
        public int Index { get; }
        public string Name => System.IO.Path.GetFileName(FilePath);

        /// <summary>Wird beim ersten Lesen (nur sichtbare Einträge) im Hintergrund geladen.</summary>
        public BitmapSource? Thumb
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
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumb)));
            }
            catch { }
        }
    }

    private sealed record PaperItem(string Label, PageMediaSize? Size, double W, double H)
    {
        public override string ToString() => Label;
    }

    private sealed record QualityItem(string Label, PageResolution Res)
    {
        public override string ToString() => Label;
    }

    private sealed record PrinterItem(PrintQueue Queue)
    {
        public override string ToString() => Queue.Name;
    }

    private sealed record CountItem(int N, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record Plan(double PageW, double PageH, bool Landscape, int Cols, int Rows, double CellW, double ImgH, double CapH)
    {
        public double Ox => MarginDip;
        public double Oy => MarginDip;
        public double StepY => ImgH + CapH + GapDip;
    }

    public ContactSheetWindow(IReadOnlyList<string> files, string? current)
    {
        InitializeComponent();
        Loc.Apply(this);
        Closed += (_, _) => _closed = true;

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

        FillPrinters();

        if (currentItem != null)
        {
            LstImages.SelectedItem = currentItem;
            LstImages.ScrollIntoView(currentItem);
        }
        _loading = false;
        Refresh();
    }

    // ---------------------------------------------------------------- Auswahl
    private List<ImgItem> Selected() =>
        LstImages.SelectedItems.Cast<ImgItem>().OrderBy(i => i.Index).ToList();

    private int PerPage => (CmbPerPage.SelectedItem as CountItem)?.N ?? 4;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _busy) return;
        _page = 0;
        Refresh();
    }

    private void OnSelectAll(object sender, RoutedEventArgs e) { LstImages.SelectAll(); }

    private void OnSelectNone(object sender, RoutedEventArgs e) { LstImages.UnselectAll(); }

    private void OnSelectFromCurrent(object sender, RoutedEventArgs e)
    {
        var first = Selected().FirstOrDefault();
        int start = first?.Index ?? 0;
        _loading = true;
        LstImages.SelectedItems.Clear();
        for (int i = start; i < _items.Count; i++) LstImages.SelectedItems.Add(_items[i]);
        _loading = false;
        _page = 0;
        Refresh();
    }

    // ---------------------------------------------------------------- Drucker / Papier / Qualität
    private void FillPrinters()
    {
        var queues = new List<PrintQueue>();
        try
        {
            var server = new LocalPrintServer();
            foreach (var q in server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }))
                queues.Add(q);
        }
        catch { }

        string? defName = null;
        try { defName = LocalPrintServer.GetDefaultPrintQueue().FullName; } catch { }

        foreach (var q in queues) CmbPrinter.Items.Add(new PrinterItem(q));
        if (CmbPrinter.Items.Count == 0)
        {
            BtnPrint.IsEnabled = false;
            LblPages.Text = Loc.T("Kein Drucker gefunden.");
            CmbPaper.Items.Add(new PaperItem("A4 (21,0 × 29,7 cm)", null, 210 / 25.4 * Dip, 297 / 25.4 * Dip));
            CmbPaper.SelectedIndex = 0;
            return;
        }
        var sel = CmbPrinter.Items.Cast<PrinterItem>().FirstOrDefault(p => p.Queue.FullName == defName) ?? (PrinterItem)CmbPrinter.Items[0]!;
        CmbPrinter.SelectedItem = sel;
    }

    private PrintQueue? CurrentQueue => (CmbPrinter.SelectedItem as PrinterItem)?.Queue;

    private void OnPrinterChanged(object sender, SelectionChangedEventArgs e)
    {
        var q = CurrentQueue;
        if (q == null) return;
        _baseTicket = null;
        FillPaperAndQuality(q);
        if (!_loading) Refresh();
    }

    private void FillPaperAndQuality(PrintQueue q)
    {
        bool wasLoading = _loading;
        _loading = true;
        CmbPaper.Items.Clear();
        CmbQuality.Items.Clear();

        PrintCapabilities? caps = null;
        PrintTicket? ticket = null;
        try { caps = q.GetPrintCapabilities(); } catch { }
        try { ticket = q.UserPrintTicket; } catch { }

        if (caps != null)
        {
            foreach (var s in caps.PageMediaSizeCapability)
            {
                if (s?.Width is not double w || s.Height is not double h || w <= 0 || h <= 0) continue;
                CmbPaper.Items.Add(new PaperItem(PaperLabel(s, w, h), s, Math.Min(w, h), Math.Max(w, h)));
            }
            var seenRes = new HashSet<string>();
            foreach (var r in caps.PageResolutionCapability)
            {
                if (r?.X is not int rx || r.Y is not int ry) continue;
                var label = rx == ry ? $"{rx} dpi" : $"{rx} × {ry} dpi";
                if (seenRes.Add(label)) CmbQuality.Items.Add(new QualityItem(label, r));
            }
        }
        if (CmbPaper.Items.Count == 0)
            CmbPaper.Items.Add(new PaperItem("A4 (21,0 × 29,7 cm)", null, 210 / 25.4 * Dip, 297 / 25.4 * Dip));

        SelectPaperFromTicket(ticket);
        SelectQualityFromTicket(ticket);
        _loading = wasLoading;
    }

    private void SelectPaperFromTicket(PrintTicket? ticket)
    {
        PaperItem? pick = null;
        var ts = ticket?.PageMediaSize;
        if (ts?.Width is double tw && ts.Height is double th)
        {
            pick = CmbPaper.Items.Cast<PaperItem>().FirstOrDefault(p =>
                (p.Size?.PageMediaSizeName != null && p.Size.PageMediaSizeName == ts.PageMediaSizeName) ||
                (Math.Abs(p.W - Math.Min(tw, th)) < 2 && Math.Abs(p.H - Math.Max(tw, th)) < 2));
        }
        CmbPaper.SelectedItem = pick ?? CmbPaper.Items.Cast<PaperItem>().FirstOrDefault(p => p.Label.StartsWith("A4")) ?? CmbPaper.Items[0];
    }

    private void SelectQualityFromTicket(PrintTicket? ticket)
    {
        if (CmbQuality.Items.Count == 0) return;
        var tr = ticket?.PageResolution;
        QualityItem? pick = null;
        if (tr?.X != null && tr.Y != null)
            pick = CmbQuality.Items.Cast<QualityItem>().FirstOrDefault(i => i.Res.X == tr.X && i.Res.Y == tr.Y);
        CmbQuality.SelectedItem = pick ?? CmbQuality.Items[0];
    }

    private static string PaperLabel(PageMediaSize s, double w, double h)
    {
        string cm = $"{Math.Min(w, h) / CmToDip:0.0} × {Math.Max(w, h) / CmToDip:0.0} cm";
        string name = s.PageMediaSizeName?.ToString() ?? "";
        name = name.Replace("ISO", "").Replace("NorthAmerica", "").Replace("JIS", "JIS ").Replace("Photo", Loc.T("Foto") + " ").Replace("Japan", "").Replace("Prc", "PRC ").Trim();
        return string.IsNullOrEmpty(name) ? cm : $"{name} ({cm})";
    }

    // ---------------------------------------------------------------- Layout
    /// <summary>Wählt Hoch-/Querformat und Spalten × Zeilen so, dass die Bilder möglichst groß werden.</summary>
    private Plan MakePlan(double aspect, int n)
    {
        var paper = CmbPaper.SelectedItem as PaperItem;
        double pw0 = paper?.W ?? 210 / 25.4 * Dip, ph0 = paper?.H ?? 297 / 25.4 * Dip;   // Hochformat
        double capH = ChkCaption.IsChecked == true ? CaptionH : 0;

        Plan? best = null;
        double bestScore = -1;
        foreach (bool land in new[] { false, true })
        {
            double pw = land ? ph0 : pw0, ph = land ? pw0 : ph0;
            double aw = Math.Max(10, pw - 2 * MarginDip), ah = Math.Max(10, ph - 2 * MarginDip);
            for (int cols = 1; cols <= n; cols++)
            {
                int rows = (int)Math.Ceiling(n / (double)cols);
                double cw = (aw - (cols - 1) * GapDip) / cols;
                double ih = (ah - (rows - 1) * GapDip) / rows - capH;
                if (cw < 8 || ih < 8) continue;
                double w = Math.Min(cw, ih * aspect), h = w / aspect;
                double score = w * h * (1.0 - 0.02 * (rows * cols - n));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new Plan(pw, ph, land, cols, rows, cw, ih, capH);
                }
            }
        }
        return best ?? new Plan(pw0, ph0, false, 1, 1, Math.Max(10, pw0 - 2 * MarginDip), Math.Max(10, ph0 - 2 * MarginDip - capH), capH);
    }

    private FixedPage BuildPage(Plan plan, IReadOnlyList<(BitmapSource? Bmp, string Name)> cells)
    {
        bool fill = ChkFill.IsChecked == true;
        var page = new FixedPage { Width = plan.PageW, Height = plan.PageH, Background = Brushes.White };
        for (int i = 0; i < cells.Count; i++)
        {
            int r = i / plan.Cols, c = i % plan.Cols;
            double x = plan.Ox + c * (plan.CellW + GapDip);
            double y = plan.Oy + r * plan.StepY;

            if (cells[i].Bmp is { } bmp)
            {
                var img = new Image
                {
                    Source = bmp,
                    Width = plan.CellW,
                    Height = plan.ImgH,
                    Stretch = fill ? Stretch.UniformToFill : Stretch.Uniform,
                    ClipToBounds = true
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                FixedPage.SetLeft(img, x);
                FixedPage.SetTop(img, y);
                page.Children.Add(img);
            }
            if (plan.CapH > 0)
            {
                var tb = new TextBlock
                {
                    Text = cells[i].Name,
                    Width = plan.CellW,
                    FontSize = 9,
                    FontFamily = new FontFamily("Segoe UI"),
                    Foreground = Brushes.DimGray,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                FixedPage.SetLeft(tb, x);
                FixedPage.SetTop(tb, y + plan.ImgH + 1);
                page.Children.Add(tb);
            }
        }
        return page;
    }

    private static void Layout(FixedPage page, Plan plan)
    {
        page.Measure(new Size(plan.PageW, plan.PageH));
        page.Arrange(new Rect(0, 0, plan.PageW, plan.PageH));
        page.UpdateLayout();
    }

    /// <summary>Mittleres Seitenverhältnis der ersten Bilder (Miniaturen sind meist schon im Cache) – bestimmt Hoch-/Querformat und Raster.</summary>
    private static async Task<double> PlanAspectAsync(IReadOnlyList<ImgItem> sel)
    {
        double sum = 0; int cnt = 0;
        foreach (var it in sel.Take(12))
        {
            try
            {
                var b = await ThumbnailService.GetAsync(it.FilePath, ThumbSize);
                if (b != null && b.PixelHeight > 0) { sum += (double)b.PixelWidth / b.PixelHeight; cnt++; }
            }
            catch { }
        }
        return cnt == 0 ? 1.5 : Math.Clamp(sum / cnt, 0.4, 3.0);
    }

    // ---------------------------------------------------------------- Vorschau
    private async void Refresh()
    {
        if (_loading || _busy) return;
        int ver = ++_version;
        var sel = Selected();
        int n = PerPage;
        LblSelected.Text = Loc.F("{0} von {1} ausgewählt", sel.Count, _items.Count);

        if (sel.Count == 0)
        {
            PreviewHost.Child = null;
            LblPages.Text = Loc.T("Kein Bild ausgewählt.");
            BtnPrev.IsEnabled = BtnNext.IsEnabled = false;
            BtnPrint.IsEnabled = false;
            return;
        }

        int pages = (int)Math.Ceiling(sel.Count / (double)n);
        _page = Math.Clamp(_page, 0, pages - 1);

        double aspect = await PlanAspectAsync(sel);
        if (ver != _version || _closed) return;
        var plan = MakePlan(aspect, n);

        var cells = new List<(BitmapSource?, string)>();
        foreach (var it in sel.Skip(_page * n).Take(n))
        {
            BitmapSource? b = null;
            try { b = await ThumbnailService.GetAsync(it.FilePath, ThumbSize); } catch { }
            if (ver != _version || _closed) return;
            cells.Add((b, it.Name));
        }

        var page = BuildPage(plan, cells);
        Layout(page, plan);
        PreviewHost.Child = page;
        PreviewHost.Width = plan.PageW;
        PreviewHost.Height = plan.PageH;

        LblPages.Text = Loc.F("Seite {0} von {1} · {2} Bilder", _page + 1, pages, sel.Count);
        BtnPrev.IsEnabled = _page > 0;
        BtnNext.IsEnabled = _page < pages - 1;
        BtnPrint.IsEnabled = CurrentQueue != null;
    }

    private void OnPrevPage(object sender, RoutedEventArgs e) { if (_page > 0) { _page--; Refresh(); } }
    private void OnNextPage(object sender, RoutedEventArgs e) { _page++; Refresh(); }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _page = 0;
        Refresh();
    }

    // ---------------------------------------------------------------- Druckeroptionen / Drucken
    private PrintTicket? BuildTicket(PrintQueue q, Plan plan)
    {
        PrintTicket t;
        try { t = (_baseTicket ?? q.UserPrintTicket).Clone(); }
        catch { return null; }

        t.CopyCount = 1;
        t.PageOrientation = plan.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait;
        if (CmbPaper.SelectedItem is PaperItem pi && pi.Size != null) t.PageMediaSize = pi.Size;
        if (CmbQuality.SelectedItem is QualityItem qi) t.PageResolution = qi.Res;
        try { t = q.MergeAndValidatePrintTicket(q.UserPrintTicket, t).ValidatedPrintTicket; } catch { }
        return t;
    }

    private void OnPrinterOptions(object sender, RoutedEventArgs e)
    {
        var q = CurrentQueue;
        if (q == null) return;
        try
        {
            var dlg = new PrintDialog { PrintQueue = q };
            if (_baseTicket != null) dlg.PrintTicket = _baseTicket;
            if (dlg.ShowDialog() != true) return;
            _baseTicket = dlg.PrintTicket;
            _loading = true;
            SelectPaperFromTicket(_baseTicket);
            SelectQualityFromTicket(_baseTicket);
            _loading = false;
            _page = 0;
            Refresh();
        }
        catch (Exception ex)
        {
            _loading = false;
            MessageBox.Show(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        OptionsPanel.IsEnabled = !busy;
        LstImages.IsEnabled = !busy;
        BtnPrint.IsEnabled = !busy;
        BtnPrev.IsEnabled = BtnNext.IsEnabled = !busy;
    }

    private async void OnPrint(object sender, RoutedEventArgs e)
    {
        var q = CurrentQueue;
        var sel = Selected();
        if (q == null || sel.Count == 0 || _busy) return;
        int n = PerPage;
        SetBusy(true);
        try
        {
            double aspect = await PlanAspectAsync(sel);
            if (_closed) return;
            var plan = MakePlan(aspect, n);

            // Auflösung: höchstens 300 dpi für die Zellgröße (begrenzt den Arbeitsspeicher)
            int dpi = (CmbQuality.SelectedItem as QualityItem)?.Res.X is int rx ? Math.Clamp(rx, 150, 300) : 300;
            int maxPx = (int)Math.Ceiling(Math.Max(plan.CellW, plan.ImgH) / Dip * dpi);

            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = new Size(plan.PageW, plan.PageH);
            int done = 0;
            for (int start = 0; start < sel.Count; start += n)
            {
                var cells = new List<(BitmapSource?, string)>();
                foreach (var it in sel.Skip(start).Take(n))
                {
                    LblPages.Text = Loc.F("Lade Bild {0} von {1} …", ++done, sel.Count);
                    BitmapSource? bmp = null;
                    try
                    {
                        var li = await ImageLoader.LoadAsync(it.FilePath, CancellationToken.None);
                        if (li.First != null) bmp = Materialize(ImageOps.Downscale(li.First, maxPx));
                    }
                    catch { }
                    if (_closed) return;
                    cells.Add((bmp, it.Name));
                }
                var page = BuildPage(plan, cells);
                Layout(page, plan);
                var pc = new PageContent();
                ((IAddChild)pc).AddChild(page);
                doc.Pages.Add(pc);
            }

            var dlg = new PrintDialog { PrintQueue = q };
            var ticket = BuildTicket(q, plan);
            if (ticket != null) dlg.PrintTicket = ticket;
            dlg.PrintDocument(doc.DocumentPaginator, "LuxoraView – " + Loc.F("{0} Bilder", sel.Count));
            if (!_closed) DialogResult = true;
        }
        catch (Exception ex)
        {
            if (_closed) return;
            SetBusy(false);
            MessageBox.Show(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
            Refresh();
        }
    }

    /// <summary>Kopiert die Pixel einer skalierten Ansicht in ein eigenes Bitmap, damit das Originalbild freigegeben werden kann.</summary>
    private static BitmapSource Materialize(BitmapSource src)
    {
        if (src is not TransformedBitmap) return src;
        var wb = new WriteableBitmap(src);
        wb.Freeze();
        return wb;
    }
}
