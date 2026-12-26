using Avalonia.Media.Imaging;
using SkiaSharp;
using Svg.Skia;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Zentrale Ladelogik (Linux). Reihenfolge je nach Format: Skia (schnell; JPEG/PNG/BMP/GIF/WebP/ICO) ↔ ImageMagick
/// (WebP, AVIF, HEIC, JXL, PSD, EPS, TIFF, animierte Formate) ↔ eingebettete Vorschau (RAW, Affinity).
/// </summary>
public static class ImageLoader
{
    internal const long MaxAnimatedPixels = 600_000_000;   // Frames × Pixel, schützt den Arbeitsspeicher

    /// <summary>Formate, die der in Avalonia eingebaute Skia-Decoder schnell und zuverlässig liest.</summary>
    private static readonly HashSet<string> SkiaExts = new(StringComparer.OrdinalIgnoreCase)
        { "jpg", "jpeg", "jpe", "jfif", "png", "bmp", "dib", "gif", "webp", "ico", "wbmp" };

    public static Task<LoadedImage> LoadAsync(string path, CancellationToken ct) =>
        Task.Run(() => Load(path, ct), ct);

    public static LoadedImage Load(string path, CancellationToken ct)
    {
        var fi = FormatCatalog.Get(path) ?? new FormatInfo("", "Unbekannt", FormatKind.Standard);
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        var r = new LoadedImage { Path = path, FormatName = fi.DisplayName };
        var errors = new List<string>();

        ct.ThrowIfCancellationRequested();

        switch (fi.Kind)
        {
            case FormatKind.Video:
                r.VideoUri = new Uri(path);
                r.BitsPerChannel = 0;
                return r;

            case FormatKind.Vector when ext == "svg":
                if (TrySvg(path, r, errors)) return r;
                if (TryMagick(path, r, false, errors, ct)) return r;
                break;

            case FormatKind.Affinity:
                if (EmbeddedPreview.TryAffinity(path, r)) return r;
                if (TryMagick(path, r, false, errors, ct)) return r;
                errors.Add(Loc.T("Kein eingebettetes Vorschaubild im Affinity-Dokument gefunden."));
                break;

            case FormatKind.Raw:
                if (LibRawDecoder.TryDecode(path, r, errors)) return r;
                if (TryMagick(path, r, false, errors, ct)) return r;
                if (EmbeddedPreview.TryRaw(path, r)) return r;
                break;

            case FormatKind.Animated when ext == "apng":
                if (ApngDecoder.TryDecode(path, r, ct)) return r;
                if (TryFast(path, r, errors)) return r;
                break;

            default:
                if (ext == "png" && ApngDecoder.HasAnimationControl(path) && ApngDecoder.TryDecode(path, r, ct))
                    return r;

                List<TimeSpan>? heifDelays = (ext is "heic" or "heif" or "hif" or "heics" or "heifs") ? HeifSequence.TryReadDelays(path) : null;
                bool animated = ext == "gif" || (ext == "webp" && IsAnimatedWebp(path)) || (ext == "avif" && IsAvifSequence(path)) || heifDelays != null;
                if (ext == "avif" && animated) r.BrowserRecommended = true;

                bool magickFirst = animated || !SkiaExts.Contains(ext);
                if (magickFirst)
                {
                    if (TryMagick(path, r, animated, errors, ct, heifDelays)) { FinishAnimatedAvif(r, animated, ext); FinishNotes(r, ext, heifDelays != null); return r; }
                    if (TryFast(path, r, errors)) { FinishAnimatedAvif(r, animated, ext); FinishNotes(r, ext, heifDelays != null); return r; }
                }
                else
                {
                    if (TryFast(path, r, errors)) return r;
                    if (TryMagick(path, r, false, errors, ct)) return r;
                }
                if (ext == "eps" && EmbeddedPreview.TryEps(path, r)) return r;
                break;
        }

        throw new InvalidDataException(errors.Count > 0
            ? string.Join(Environment.NewLine, errors.Distinct())
            : Loc.T("Das Bild konnte nicht dekodiert werden."));
    }

    private static void FinishNotes(LoadedImage r, string ext, bool heifSequence)
    {
        if (heifSequence && r.Frames.Count <= 1)
            r.Note = Loc.T("Animiertes HEIC/HEIF: Der verfügbare Decoder liefert nur das erste Bild.");
        else if (ext == "pdf")
            r.Note = Loc.T("PDF: Es wird die erste Seite angezeigt.");
    }

    internal static bool IsGhostscriptVector(string ext) => ext is "eps" or "epsi" or "ps" or "pdf" or "ai";

    private static void ApplyVectorSettings(IM.MagickReadSettings settings, string ext, double density)
    {
        if (ext == "svg") { settings.Density = new IM.Density(density); return; }
        if (!IsGhostscriptVector(ext)) return;
        settings.Density = new IM.Density(density);
        if (ext is "pdf" or "ai" or "ps") { settings.FrameIndex = 0; settings.FrameCount = 1; }
    }

    private static void FinishAnimatedAvif(LoadedImage r, bool animated, string ext)
    {
        if (ext == "avif" && animated && r.Frames.Count <= 1)
            r.Note = Loc.T("Animiertes AVIF: Der verfügbare Decoder liefert nur das erste Bild. Mit „Im Browser öffnen“ läuft die Animation.");
        else
            r.BrowserRecommended = false;
    }

    // ---------------------------------------------------------------- Skia (schneller Weg, ersetzt WIC)
    private static bool TryFast(string path, LoadedImage r, List<string> errors)
    {
        try
        {
            Bitmap bmp;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                bmp = new Bitmap(fs);

            int orientation = 1, depth = 8;
            string mode = "RGB";
            try
            {
                using var ping = new IM.MagickImage();
                ping.Ping(path, MagickSafety.Settings(path));
                orientation = (int)ping.Orientation;
                depth = (int)ping.Depth;
                mode = ImageOps.ColorModeOf(ping);
            }
            catch { /* Info ist nur Beiwerk */ }

            bmp = ImageOps.ApplyOrientation(bmp, orientation);
            r.Frames.Clear(); r.Delays.Clear();
            r.Frames.Add(bmp);
            r.PixelWidth = bmp.PixelSize.Width;
            r.PixelHeight = bmp.PixelSize.Height;
            r.BitsPerChannel = depth;
            r.BitsPerPixel = depth * (mode is "RGBA" ? 4 : mode == "RGB" ? 3 : 1);
            r.ColorMode = mode;
            return true;
        }
        catch (Exception ex)
        {
            errors.Add("Skia: " + ex.Message);
            return false;
        }
    }

    /// <summary>EXIF/TIFF-Orientierung (1..8) einer Datei, 1 wenn nicht vorhanden.</summary>
    public static int ReadOrientation(string path)
    {
        try
        {
            using var ping = new IM.MagickImage();
            ping.Ping(path, MagickSafety.Settings(path));
            int o = (int)ping.Orientation;
            return o is >= 1 and <= 8 ? o : 1;
        }
        catch { return 1; }
    }

    // ---------------------------------------------------------------- ImageMagick
    private static bool TryMagick(string path, LoadedImage r, bool animated, List<string> errors, CancellationToken ct, IReadOnlyList<TimeSpan>? heifDelays = null)
    {
        try
        {
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            var settings = MagickSafety.Settings(path);
            ApplyVectorSettings(settings, ext, 200);

            if (animated)
            {
                using var coll = new IM.MagickImageCollection();
                coll.Read(path, settings);
                if (coll.Count > 1)
                {
                    if (ext == "gif" || ext == "webp" || ext == "avif" || ext == "png")
                        coll.Coalesce();

                    long px = Convert.ToInt64(coll[0].Width) * Convert.ToInt64(coll[0].Height);
                    int maxFrames = (int)Math.Max(2, Math.Min(coll.Count, MaxAnimatedPixels / Math.Max(1, px)));

                    r.Frames.Clear(); r.Delays.Clear();
                    for (int i = 0; i < maxFrames; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var img = (IM.IMagickImage<ushort>)coll[i];
                        double tps = Math.Max(1, Convert.ToDouble(img.AnimationTicksPerSecond));
                        double sec = Convert.ToDouble(img.AnimationDelay) / tps;
                        if (heifDelays != null) sec = heifDelays[Math.Min(i, heifDelays.Count - 1)].TotalSeconds;
                        if (sec < 0.02) sec = 0.1;
                        if (i == 0) FillInfo(r, img);
                        r.Frames.Add(ImageOps.FromMagick(img));
                        r.Delays.Add(TimeSpan.FromSeconds(sec));
                    }
                    r.LoopCount = Convert.ToInt32(coll[0].AnimationIterations);
                    r.PixelWidth = r.Frames[0].PixelSize.Width;
                    r.PixelHeight = r.Frames[0].PixelSize.Height;
                    return true;
                }
            }

            using var one = new IM.MagickImage();
            one.Read(path, settings);
            FillInfo(r, one);
            one.AutoOrient();
            r.Frames.Clear(); r.Delays.Clear();
            r.Frames.Add(ImageOps.FromMagick(one));
            r.PixelWidth = r.Frames[0].PixelSize.Width;
            r.PixelHeight = r.Frames[0].PixelSize.Height;
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            var msg = ex.Message;
            var errExt = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            if (IsGhostscriptVector(errExt) && msg.Contains("gs", StringComparison.OrdinalIgnoreCase))
                msg += errExt == "eps"
                    ? Loc.T(" (EPS benötigt Ghostscript – Menü → „Ghostscript installieren“)")
                    : Loc.T(" (PDF, AI und PS benötigen Ghostscript – Menü → „Ghostscript installieren“)");
            errors.Add("ImageMagick: " + msg);
            return false;
        }
    }

    private static void FillInfo(LoadedImage r, IM.IMagickImage<ushort> img)
    {
        int depth = Convert.ToInt32(img.Depth);
        int channels = Convert.ToInt32(img.ChannelCount);
        r.BitsPerChannel = depth;
        r.BitsPerPixel = depth * Math.Max(1, channels);
        r.ColorMode = ImageOps.ColorModeOf(img);
    }

    // ---------------------------------------------------------------- Schnelle Vorschau (erstes Einzelbild) für Animationen
    /// <summary>Dekodiert nur das erste Bild von GIF/APNG/animiertem WebP bzw. die eingebettete RAW-Vorschau – erscheint sofort, während die volle Entwicklung/Animation noch lädt.</summary>
    public static Bitmap? TryQuickFirstFrame(string path)
    {
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        if (FormatCatalog.Get(path)?.Kind == FormatKind.Raw)
        {
            // RAW: die eingebettete Kamera-Vorschau sofort zeigen, während LibRaw entwickelt
            try
            {
                var tmp = new LoadedImage { Path = path };
                return EmbeddedPreview.TryRaw(path, tmp) ? tmp.First : null;
            }
            catch { return null; }
        }
        if (ext is not ("gif" or "apng" or "webp")) return null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return new Bitmap(fs);
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- Vektor in höherer Auflösung (beim Hineinzoomen)
    public static async Task<Bitmap?> RenderVectorAtAsync(string path, int targetMaxSide, int currentMaxSide, CancellationToken ct)
    {
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        try
        {
            if (ext == "svg")
                return await Task.Run(() => RenderSvg(path, targetMaxSide, 4096), ct);
            if (IsGhostscriptVector(ext))
            {
                return await Task.Run<Bitmap?>(() =>
                {
                    ct.ThrowIfCancellationRequested();
                    var settings = MagickSafety.Settings(path);
                    ApplyVectorSettings(settings, ext, Math.Clamp(200.0 * targetMaxSide / Math.Max(1, currentMaxSide), 72, 1200));
                    using var img = new IM.MagickImage(path, settings);
                    ct.ThrowIfCancellationRequested();
                    return ImageOps.FromMagick(img);
                }, ct);
            }
        }
        catch { }
        return null;
    }

    // ---------------------------------------------------------------- SVG (Svg.Skia statt SharpVectors)
    private static bool TrySvg(string path, LoadedImage r, List<string> errors)
    {
        try
        {
            var bmp = RenderSvg(path);
            if (bmp == null) return false;
            r.Frames.Add(bmp);
            r.PixelWidth = bmp.PixelSize.Width;
            r.PixelHeight = bmp.PixelSize.Height;
            r.ColorMode = Loc.T("Vektor");
            r.Note = Loc.T("SVG (Vektor) – dargestellt in ") + bmp.PixelSize.Width + "×" + bmp.PixelSize.Height + " px.";
            return true;
        }
        catch (Exception ex)
        {
            errors.Add("SVG: " + ex.Message);
            return false;
        }
    }

    private static Bitmap? RenderSvg(string path, double target = 2048, double maxScale = 16)
    {
        using var svg = new SKSvg();
        var pic = svg.Load(path);
        if (pic == null) return null;

        var b = pic.CullRect;
        if (b.IsEmpty || b.Width < 1 || b.Height < 1) b = new SKRect(0, 0, 512, 512);

        double scale = Math.Min(target / Math.Max(b.Width, b.Height), maxScale);
        int pw = Math.Max(1, (int)Math.Ceiling(b.Width * scale));
        int ph = Math.Max(1, (int)Math.Ceiling(b.Height * scale));

        var info = new SKImageInfo(pw, ph, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var skb = new SKBitmap(info);
        using (var canvas = new SKCanvas(skb))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)scale);
            canvas.Translate(-b.Left, -b.Top);
            canvas.DrawPicture(pic);
        }
        return ImageOps.FromBgra(skb.Bytes, pw, ph, skb.RowBytes);
    }

    // ---------------------------------------------------------------- Erkennung
    public static bool IsAnimatedWebp(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var b = new byte[32];
            if (fs.Read(b, 0, 32) < 21) return false;
            if (b[0] != 'R' || b[1] != 'I' || b[2] != 'F' || b[3] != 'F' || b[8] != 'W' || b[9] != 'E') return false;
            if (b[12] == 'V' && b[13] == 'P' && b[14] == '8' && b[15] == 'X') return (b[20] & 0x02) != 0;
        }
        catch { }
        return false;
    }

    public static bool IsAvifSequence(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            var b = new byte[64];
            int n = fs.Read(b, 0, 64);
            var s = System.Text.Encoding.ASCII.GetString(b, 0, n);
            return s.Contains("avis");
        }
        catch { return false; }
    }
}
