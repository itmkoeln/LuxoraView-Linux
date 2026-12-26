using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using LuxoraView.Services;
using SkiaSharp;

namespace LuxoraView.Printing;

/// <summary>
/// Rendert Fotodruck- und Kontaktabzug-Seiten über SkiaSharp sowohl in PDF-Dokumente
/// (<see cref="SKDocument.CreatePdf(Stream, SKDocumentPdfMetadata)"/>) als auch als Avalonia-Vorschau-Bitmap.
/// Beide Wege verwenden exakt dieselbe Zeichenlogik auf <see cref="SKCanvas"/>.
/// </summary>
public static class PdfRenderer
{
    public const double PtPerInch = 72.0;
    public const double MmToPt = PtPerInch / 25.4;
    public const double CmToPt = PtPerInch / 2.54;

    public const double MarginPt = 0.5 * CmToPt;   // 0,5 cm Seitenrand
    public const double GapPt = 0.3 * CmToPt;      // 0,3 cm Abstand zwischen Abzügen
    public const double CaptionPt = 10.5;          // ~14 DIP bei 96 DPI

    public sealed record PhotoPlan(
        double PageW,
        double PageH,
        bool Landscape,
        double Ox,
        double Oy,
        double CellW,
        double CellH,
        int Cols,
        int Rows)
    {
        public int PerPage => Math.Max(1, Cols * Rows);
    }

    public sealed record ContactSheetPlan(
        double PageW,
        double PageH,
        bool Landscape,
        int Cols,
        int Rows,
        double CellW,
        double ImgH,
        double CapH)
    {
        public double Ox => MarginPt;
        public double Oy => MarginPt;
        public double StepY => ImgH + CapH + GapPt;
    }

    public sealed record CellEntry(Bitmap? Image, string Name);

    // ---------------------------------------------------------------- Bitmap-Konvertierung
    /// <summary>Konvertiert eine Avalonia-Bitmap über <see cref="ImageOps.ToPixels"/> in ein <see cref="SKBitmap"/>.</summary>
    public static SKBitmap ToSkBitmap(Bitmap src)
    {
        var px = ImageOps.ToPixels(src);
        var info = new SKImageInfo(px.Width, px.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var skb = new SKBitmap(info);
        var dstPtr = skb.GetPixels();
        int rowBytes = px.Width * 4;
        if (skb.RowBytes == rowBytes)
        {
            Marshal.Copy(px.Bgra, 0, dstPtr, px.Bgra.Length);
        }
        else
        {
            for (int y = 0; y < px.Height; y++)
                Marshal.Copy(px.Bgra, y * rowBytes, dstPtr + y * skb.RowBytes, rowBytes);
        }
        return skb;
    }

    // ---------------------------------------------------------------- Layout-Berechnung (Einzelbild / Fotoformate)
    public static PhotoPlan MakePhotoPlan(double paperWidthPt, double paperHeightPt, double layoutWidthCm, double layoutHeightCm, bool imageLandscape)
    {
        double pw0 = Math.Min(paperWidthPt, paperHeightPt);
        double ph0 = Math.Max(paperWidthPt, paperHeightPt);
        bool isFull = layoutWidthCm <= 0 || layoutHeightCm <= 0;

        PhotoPlan Build(bool landscape)
        {
            double pw = landscape ? ph0 : pw0;
            double ph = landscape ? pw0 : ph0;
            double aw = Math.Max(10, pw - 2 * MarginPt);
            double ah = Math.Max(10, ph - 2 * MarginPt);
            if (isFull)
                return new PhotoPlan(pw, ph, landscape, MarginPt, MarginPt, aw, ah, 1, 1);

            double cw = layoutWidthCm * CmToPt;
            double ch = layoutHeightCm * CmToPt;
            if (imageLandscape != (cw > ch)) (cw, ch) = (ch, cw);
            if (cw > aw || ch > ah)
            {
                double k = Math.Min(aw / cw, ah / ch);
                cw *= k;
                ch *= k;
            }
            int cols = Math.Max(1, (int)Math.Floor((aw + GapPt) / (cw + GapPt)));
            int rows = Math.Max(1, (int)Math.Floor((ah + GapPt) / (ch + GapPt)));
            double gw = cols * cw + (cols - 1) * GapPt;
            double gh = rows * ch + (rows - 1) * GapPt;
            return new PhotoPlan(pw, ph, landscape, MarginPt + (aw - gw) / 2, MarginPt + (ah - gh) / 2, cw, ch, cols, rows);
        }

        var portrait = Build(false);
        var land = Build(true);
        if (isFull) return imageLandscape ? land : portrait;
        return land.PerPage > portrait.PerPage ? land : portrait;
    }

    // ---------------------------------------------------------------- Layout-Berechnung (Kontaktabzug 1..35)
    public static ContactSheetPlan MakeContactSheetPlan(double paperWidthPt, double paperHeightPt, double aspect, int perPage, bool showCaption)
    {
        double pw0 = Math.Min(paperWidthPt, paperHeightPt);
        double ph0 = Math.Max(paperWidthPt, paperHeightPt);
        double capH = showCaption ? CaptionPt : 0;
        int n = Math.Clamp(perPage, 1, 35);

        ContactSheetPlan? best = null;
        double bestScore = -1;
        foreach (bool land in new[] { false, true })
        {
            double pw = land ? ph0 : pw0;
            double ph = land ? pw0 : ph0;
            double aw = Math.Max(10, pw - 2 * MarginPt);
            double ah = Math.Max(10, ph - 2 * MarginPt);
            for (int cols = 1; cols <= n; cols++)
            {
                int rows = (int)Math.Ceiling(n / (double)cols);
                double cw = (aw - (cols - 1) * GapPt) / cols;
                double ih = (ah - (rows - 1) * GapPt) / rows - capH;
                if (cw < 8 || ih < 8) continue;
                double w = Math.Min(cw, ih * aspect);
                double h = w / aspect;
                double score = w * h * (1.0 - 0.02 * (rows * cols - n));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = new ContactSheetPlan(pw, ph, land, cols, rows, cw, ih, capH);
                }
            }
        }
        return best ?? new ContactSheetPlan(pw0, ph0, false, 1, 1,
            Math.Max(10, pw0 - 2 * MarginPt),
            Math.Max(10, ph0 - 2 * MarginPt - capH),
            capH);
    }

    // ---------------------------------------------------------------- Vorschau als Avalonia-Bitmap
    public static Bitmap RenderPhotoPreview(Bitmap src, PhotoPlan plan, int count, bool fill, int maxPreviewPx = 860)
    {
        using var skb = ToSkBitmap(src);
        return RenderPreview(plan.PageW, plan.PageH, maxPreviewPx, canvas => DrawPhotoPage(canvas, skb, plan, count, fill));
    }

    public static Bitmap RenderContactSheetPreview(ContactSheetPlan plan, IReadOnlyList<CellEntry> cells, bool fill, int maxPreviewPx = 860)
    {
        var skCells = new List<(SKBitmap? Bmp, string Name)>(cells.Count);
        try
        {
            foreach (var c in cells)
                skCells.Add((c.Image != null ? ToSkBitmap(c.Image) : null, c.Name));
            return RenderPreview(plan.PageW, plan.PageH, maxPreviewPx, canvas => DrawContactSheetPage(canvas, plan, skCells, fill));
        }
        finally
        {
            foreach (var (b, _) in skCells) b?.Dispose();
        }
    }

    private static Bitmap RenderPreview(double pageW, double pageH, int maxPreviewPx, Action<SKCanvas> draw)
    {
        double scale = maxPreviewPx / Math.Max(1.0, Math.Max(pageW, pageH));
        int pw = Math.Max(1, (int)Math.Round(pageW * scale));
        int ph = Math.Max(1, (int)Math.Round(pageH * scale));

        var info = new SKImageInfo(pw, ph, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var surface = new SKBitmap(info);
        using (var canvas = new SKCanvas(surface))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale((float)scale);
            draw(canvas);
        }
        return ImageOps.FromBgra(surface.Bytes, pw, ph, surface.RowBytes);
    }

    // ---------------------------------------------------------------- PDF-Export
    public static void CreatePhotoPdf(Stream output, Bitmap src, PhotoPlan plan, int totalCopies, bool fill, bool isFullPage, string title)
    {
        int perPage = isFullPage ? 1 : plan.PerPage;
        int remaining = Math.Max(1, totalCopies);
        var meta = new SKDocumentPdfMetadata { Title = title, Creator = "LuxoraView" };

        using var skb = ToSkBitmap(src);
        using var doc = SKDocument.CreatePdf(output, meta);
        while (remaining > 0)
        {
            int n = Math.Min(remaining, perPage);
            using (var canvas = doc.BeginPage((float)plan.PageW, (float)plan.PageH))
            {
                canvas.Clear(SKColors.White);
                DrawPhotoPage(canvas, skb, plan, n, fill);
            }
            doc.EndPage();
            remaining -= n;
        }
        doc.Close();
    }

    public static void CreatePhotoPdf(string path, Bitmap src, PhotoPlan plan, int totalCopies, bool fill, bool isFullPage, string title)
    {
        using var fs = File.Create(path);
        CreatePhotoPdf(fs, src, plan, totalCopies, fill, isFullPage, title);
    }

    /// <summary>Erzeugt ein einfaches A4-Ganzseiten-PDF (für PrintPhotoStyle=false / externen PDF-Viewer).</summary>
    public static string CreateStandardTempPdf(Bitmap src, string title)
    {
        var a4 = CupsPrinting.DefaultA4;
        bool landscape = src.PixelSize.Width >= src.PixelSize.Height;
        var plan = MakePhotoPlan(a4.WidthPt, a4.HeightPt, 0, 0, landscape);
        var safeName = SanitizeFileName(Path.GetFileNameWithoutExtension(title));
        var path = Path.Combine(Path.GetTempPath(), $"LuxoraView-{safeName}-{Guid.NewGuid():N}.pdf");
        CreatePhotoPdf(path, src, plan, 1, fill: false, isFullPage: true, title: "LuxoraView – " + title);
        return path;
    }

    public static void CreateContactSheetPdf(
        Stream output,
        ContactSheetPlan plan,
        IEnumerable<IReadOnlyList<CellEntry>> pages,
        bool fill,
        string title)
    {
        var meta = new SKDocumentPdfMetadata { Title = title, Creator = "LuxoraView" };
        using var doc = SKDocument.CreatePdf(output, meta);

        foreach (var pageCells in pages)
        {
            var skCells = new List<(SKBitmap? Bmp, string Name)>(pageCells.Count);
            try
            {
                foreach (var c in pageCells)
                    skCells.Add((c.Image != null ? ToSkBitmap(c.Image) : null, c.Name));

                using (var canvas = doc.BeginPage((float)plan.PageW, (float)plan.PageH))
                {
                    canvas.Clear(SKColors.White);
                    DrawContactSheetPage(canvas, plan, skCells, fill);
                }
                doc.EndPage();
            }
            finally
            {
                foreach (var (b, _) in skCells) b?.Dispose();
            }
        }

        doc.Close();
    }

    // ---------------------------------------------------------------- Gemeinsame SKCanvas-Zeichenlogik
    private static void DrawPhotoPage(SKCanvas canvas, SKBitmap skb, PhotoPlan plan, int count, bool fill)
    {
        for (int i = 0; i < count; i++)
        {
            int r = i / plan.Cols;
            int c = i % plan.Cols;
            float x = (float)(plan.Ox + c * (plan.CellW + GapPt));
            float y = (float)(plan.Oy + r * (plan.CellH + GapPt));
            var cell = SKRect.Create(x, y, (float)plan.CellW, (float)plan.CellH);
            DrawImageInCell(canvas, skb, cell, fill);
        }
    }

    private static void DrawContactSheetPage(SKCanvas canvas, ContactSheetPlan plan, IReadOnlyList<(SKBitmap? Bmp, string Name)> cells, bool fill)
    {
        using var textPaint = new SKPaint
        {
            Color = new SKColor(105, 105, 105),
            IsAntialias = true,
            TextSize = 6.75f,   // entspricht 9 DIP bei 96 DPI
            TextAlign = SKTextAlign.Center,
            Typeface = SKTypeface.Default
        };
        var fm = textPaint.FontMetrics;

        for (int i = 0; i < cells.Count; i++)
        {
            int r = i / plan.Cols;
            int c = i % plan.Cols;
            float x = (float)(plan.Ox + c * (plan.CellW + GapPt));
            float y = (float)(plan.Oy + r * plan.StepY);

            if (cells[i].Bmp is { } bmp)
            {
                var imgRect = SKRect.Create(x, y, (float)plan.CellW, (float)plan.ImgH);
                DrawImageInCell(canvas, bmp, imgRect, fill);
            }

            if (plan.CapH > 0 && !string.IsNullOrEmpty(cells[i].Name))
            {
                var text = Ellipsize(cells[i].Name, textPaint, (float)plan.CellW);
                float cx = x + (float)plan.CellW / 2f;
                float baseline = y + (float)plan.ImgH + 1f - fm.Ascent;
                canvas.DrawText(text, cx, baseline, textPaint);
            }
        }
    }

    private static void DrawImageInCell(SKCanvas canvas, SKBitmap bmp, SKRect cell, bool fill)
    {
        if (bmp.Width <= 0 || bmp.Height <= 0 || cell.Width <= 0 || cell.Height <= 0) return;

        float sx = cell.Width / bmp.Width;
        float sy = cell.Height / bmp.Height;
        float scale = fill ? Math.Max(sx, sy) : Math.Min(sx, sy);

        float dw = bmp.Width * scale;
        float dh = bmp.Height * scale;
        float dx = cell.Left + (cell.Width - dw) / 2f;
        float dy = cell.Top + (cell.Height - dh) / 2f;
        var dest = SKRect.Create(dx, dy, dw, dh);

        using var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.High
        };

        if (fill)
        {
            canvas.Save();
            canvas.ClipRect(cell);
            canvas.DrawBitmap(bmp, dest, paint);
            canvas.Restore();
        }
        else
        {
            canvas.DrawBitmap(bmp, dest, paint);
        }
    }

    private static string Ellipsize(string text, SKPaint paint, float maxWidth)
    {
        if (maxWidth <= 4 || paint.MeasureText(text) <= maxWidth) return text;
        const string ellipsis = "…";
        float ellW = paint.MeasureText(ellipsis);
        if (ellW >= maxWidth) return ellipsis;

        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (paint.MeasureText(text.AsSpan(0, mid)) + ellW <= maxWidth) lo = mid;
            else hi = mid - 1;
        }
        return lo <= 0 ? ellipsis : text[..lo] + ellipsis;
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Bild";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars).Trim();
    }
}
