using System.Globalization;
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

/// <summary>Druckdialog im Stil der Windows-Fotoanzeige: Vorschau, Drucker, Papier, Qualität, Layouts (Ganzseite, Fotoformate …), Anzahl.</summary>
public partial class PrintWindow : Window
{
    private const double Dip = 96.0;                 // WPF-Einheiten pro Zoll
    private const double CmToDip = Dip / 2.54;
    private const double MarginDip = 0.5 * CmToDip;  // Seitenrand 0,5 cm
    private const double GapDip = 0.3 * CmToDip;     // Abstand zwischen Abzügen

    private readonly BitmapSource _bmp;
    private readonly string _title;
    private readonly bool _imageLandscape;
    private bool _loading = true;
    private PrintTicket? _baseTicket;

    private sealed record LayoutItem(string Name, double WCm, double HCm)
    {
        public bool IsFull => WCm <= 0;
        public override string ToString() => Name;
    }

    private sealed record PaperItem(string Label, PageMediaSize? Size, double W, double H)
    {
        public override string ToString() => Label;
    }

    private sealed record QualityItem(string Label, PageResolution Res)
    {
        public override string ToString() => Label;
    }

    private sealed record Plan(double PageW, double PageH, bool Landscape, double Ox, double Oy, double CellW, double CellH, int Cols, int Rows)
    {
        public int PerPage => Math.Max(1, Cols * Rows);
    }

    public PrintWindow(BitmapSource bmp, string title)
    {
        InitializeComponent();
        Loc.Apply(this);
        _bmp = bmp;
        _title = title;
        _imageLandscape = bmp.PixelWidth >= bmp.PixelHeight;

        LstLayout.Items.Add(new LayoutItem(Loc.T("Ganzseitiges Foto"), 0, 0));
        LstLayout.Items.Add(new LayoutItem(Loc.T("20 × 25 cm"), 20, 25));
        LstLayout.Items.Add(new LayoutItem(Loc.T("13 × 18 cm"), 13, 18));
        LstLayout.Items.Add(new LayoutItem(Loc.T("10 × 15 cm"), 10, 15));
        LstLayout.Items.Add(new LayoutItem(Loc.T("9 × 13 cm"), 9, 13));
        LstLayout.Items.Add(new LayoutItem(Loc.T("Brieftasche (6 × 9 cm)"), 6, 9));
        LstLayout.Items.Add(new LayoutItem(Loc.T("Passbild (3,5 × 4,5 cm)"), 3.5, 4.5));
        LstLayout.SelectedIndex = 0;

        FillPrinters();
        _loading = false;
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
            return;
        }
        var sel = CmbPrinter.Items.Cast<PrinterItem>().FirstOrDefault(p => p.Queue.FullName == defName) ?? (PrinterItem)CmbPrinter.Items[0]!;
        CmbPrinter.SelectedItem = sel;     // löst OnPrinterChanged aus
    }

    private sealed record PrinterItem(PrintQueue Queue)
    {
        public override string ToString() => Queue.Name;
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

    // ---------------------------------------------------------------- Layout-Berechnung
    private Plan MakePlan()
    {
        var paper = CmbPaper.SelectedItem as PaperItem;
        double pw0 = paper?.W ?? 210 / 25.4 * Dip, ph0 = paper?.H ?? 297 / 25.4 * Dip;   // Hochformat
        var layout = LstLayout.SelectedItem as LayoutItem ?? new LayoutItem("", 0, 0);

        Plan Build(bool landscape)
        {
            double pw = landscape ? ph0 : pw0, ph = landscape ? pw0 : ph0;
            double aw = Math.Max(10, pw - 2 * MarginDip), ah = Math.Max(10, ph - 2 * MarginDip);
            if (layout.IsFull)
                return new Plan(pw, ph, landscape, MarginDip, MarginDip, aw, ah, 1, 1);

            double cw = layout.WCm * CmToDip, ch = layout.HCm * CmToDip;
            if (_imageLandscape != (cw > ch)) (cw, ch) = (ch, cw);     // Zelle passend zur Bildausrichtung
            if (cw > aw || ch > ah)
            {
                double k = Math.Min(aw / cw, ah / ch);
                cw *= k; ch *= k;
            }
            int cols = Math.Max(1, (int)Math.Floor((aw + GapDip) / (cw + GapDip)));
            int rows = Math.Max(1, (int)Math.Floor((ah + GapDip) / (ch + GapDip)));
            double gw = cols * cw + (cols - 1) * GapDip, gh = rows * ch + (rows - 1) * GapDip;
            return new Plan(pw, ph, landscape, MarginDip + (aw - gw) / 2, MarginDip + (ah - gh) / 2, cw, ch, cols, rows);
        }

        var portrait = Build(false);
        var land = Build(true);
        if (layout.IsFull) return _imageLandscape ? land : portrait;
        return land.PerPage > portrait.PerPage ? land : portrait;
    }

    private FixedPage BuildPage(Plan plan, int count)
    {
        bool fill = ChkFill.IsChecked == true;
        var page = new FixedPage { Width = plan.PageW, Height = plan.PageH, Background = Brushes.White };
        for (int i = 0; i < count; i++)
        {
            int r = i / plan.Cols, c = i % plan.Cols;
            double x = plan.Ox + c * (plan.CellW + GapDip);
            double y = plan.Oy + r * (plan.CellH + GapDip);
            var img = new Image
            {
                Source = _bmp,
                Width = plan.CellW,
                Height = plan.CellH,
                Stretch = fill ? Stretch.UniformToFill : Stretch.Uniform,
                ClipToBounds = true
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            FixedPage.SetLeft(img, x);
            FixedPage.SetTop(img, y);
            page.Children.Add(img);
        }
        return page;
    }

    private int CopyCount()
    {
        if (!int.TryParse(TxtCopies.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) n = 1;
        return Math.Clamp(n, 1, 500);
    }

    private void Refresh()
    {
        if (_loading) return;
        var plan = MakePlan();
        var layout = LstLayout.SelectedItem as LayoutItem;
        int copies = CopyCount();
        int perPage = layout?.IsFull == true ? 1 : plan.PerPage;
        int pages = (int)Math.Ceiling(copies / (double)perPage);

        var page = BuildPage(plan, Math.Min(copies, perPage));
        page.Measure(new Size(plan.PageW, plan.PageH));
        page.Arrange(new Rect(0, 0, plan.PageW, plan.PageH));
        PreviewHost.Child = page;
        PreviewHost.Width = plan.PageW;
        PreviewHost.Height = plan.PageH;

        LblPages.Text = Loc.F("{0} Abzug(e) auf {1} Seite(n) – {2} pro Seite", copies, pages, perPage);
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading) Refresh();
    }

    private void OnCopiesChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading) Refresh();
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
            Refresh();
        }
        catch (Exception ex)
        {
            _loading = false;
            MessageBox.Show(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        var q = CurrentQueue;
        if (q == null) return;
        try
        {
            var plan = MakePlan();
            var layout = LstLayout.SelectedItem as LayoutItem;
            int perPage = layout?.IsFull == true ? 1 : plan.PerPage;
            int remaining = CopyCount();

            var doc = new FixedDocument();
            doc.DocumentPaginator.PageSize = new Size(plan.PageW, plan.PageH);
            while (remaining > 0)
            {
                int n = Math.Min(remaining, perPage);
                var page = BuildPage(plan, n);
                page.Measure(new Size(plan.PageW, plan.PageH));
                page.Arrange(new Rect(0, 0, plan.PageW, plan.PageH));
                page.UpdateLayout();
                var pc = new PageContent();
                ((IAddChild)pc).AddChild(page);
                doc.Pages.Add(pc);
                remaining -= n;
            }

            var dlg = new PrintDialog { PrintQueue = q };
            var ticket = BuildTicket(q, plan);
            if (ticket != null) dlg.PrintTicket = ticket;
            dlg.PrintDocument(doc.DocumentPaginator, "LuxoraView – " + _title);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.T("Drucken fehlgeschlagen"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
