using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Zentrale Ladelogik. Reihenfolge je nach Format: WIC (schnell, Windows-Codecs) ↔ ImageMagick
/// (WebP, AVIF, HEIC, JXL, PSD, EPS, animierte Formate) ↔ eingebettete Vorschau (RAW, Affinity).
/// </summary>
public static class ImageLoader
{
    internal const long MaxAnimatedPixels = 600_000_000;   // Frames × Pixel, schützt den Arbeitsspeicher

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
                break;

            case FormatKind.Affinity:
                if (EmbeddedPreview.TryAffinity(path, r)) return r;
                if (TryMagick(path, r, false, errors, ct)) return r;
                errors.Add(Loc.T("Kein eingebettetes Vorschaubild im Affinity-Dokument gefunden."));
                break;

            case FormatKind.Raw:
                // LibRaw zuerst (16 Bit, einheitliche Entwicklung); Windows-Codec nur als Rückfall
                if (LibRawDecoder.TryDecode(path, r, errors)) return r;
                if (TryWic(path, r, errors)) return r;
                if (TryMagick(path, r, false, errors, ct)) return r;
                if (EmbeddedPreview.TryRaw(path, r)) return r;
                break;

            case FormatKind.Animated when ext == "apng":
                if (ApngDecoder.TryDecode(path, r, ct)) return r;
                if (TryWic(path, r, errors)) return r;
                break;

            default:
                if (ext == "png" && ApngDecoder.HasAnimationControl(path) && ApngDecoder.TryDecode(path, r, ct))
                    return r;

                List<TimeSpan>? heifDelays = (ext is "heic" or "heif" or "hif" or "heics" or "heifs") ? HeifSequence.TryReadDelays(path) : null;
                bool animated = ext == "gif" || (ext == "webp" && IsAnimatedWebp(path)) || (ext == "avif" && IsAvifSequence(path)) || heifDelays != null;
                if (ext == "avif" && animated) r.BrowserRecommended = true;

                bool magickFirst = fi.Kind is FormatKind.Modern or FormatKind.Photoshop or FormatKind.Vector or FormatKind.Other || animated;
                if (magickFirst)
                {
                    if (TryMagick(path, r, animated, errors, ct, heifDelays)) { FinishAnimatedAvif(r, animated, ext); FinishNotes(r, ext, heifDelays != null); return r; }
                    if (TryWic(path, r, errors)) { FinishAnimatedAvif(r, animated, ext); FinishNotes(r, ext, heifDelays != null); return r; }
                }
                else
                {
                    if (TryWic(path, r, errors)) return r;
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
        if (ext is "pdf" or "ai" or "ps") { settings.FrameIndex = 0; settings.FrameCount = 1; }   // nur die erste Seite rendern
    }

    private static void FinishAnimatedAvif(LoadedImage r, bool animated, string ext)
    {
        if (ext == "avif" && animated && r.Frames.Count <= 1)
            r.Note = Loc.T("Animiertes AVIF: Der verfügbare Decoder liefert nur das erste Bild. Mit „Im Browser öffnen“ läuft die Animation.");
        else
            r.BrowserRecommended = false;
    }

    // ---------------------------------------------------------------- WIC
    private static bool TryWic(string path, LoadedImage r, List<string> errors)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (dec.Frames.Count == 0) throw new InvalidDataException(Loc.T("Keine Bilddaten."));
            var frame = dec.Frames[0];
            int orientation = ReadOrientation(frame);
            var fmt = frame.Format;

            BitmapSource bmp = frame;
            bmp = ImageOps.ApplyOrientation(bmp, orientation);
            bmp.Freeze();

            r.Frames.Clear(); r.Delays.Clear();
            r.Frames.Add(bmp);
            r.PixelWidth = bmp.PixelWidth;
            r.PixelHeight = bmp.PixelHeight;
            r.BitsPerChannel = ImageOps.ChannelBits(fmt);
            r.BitsPerPixel = fmt.BitsPerPixel;
            r.ColorMode = ImageOps.ColorModeOf(fmt);
            return true;
        }
        catch (Exception ex)
        {
            errors.Add("WIC: " + ex.Message);
            return false;
        }
    }

    /// <summary>EXIF/TIFF-Orientierung (1..8) eines WIC-Frames, 1 wenn nicht vorhanden.</summary>
    public static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata md)
            {
                foreach (var q in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/xmp/tiff:Orientation" })
                {
                    if (!md.ContainsQuery(q)) continue;
                    var v = md.GetQuery(q);
                    int o = v switch { ushort u => u, short s => s, int i => i, uint ui => (int)ui, byte b => b, string str when int.TryParse(str, out var n) => n, _ => 1 };
                    if (o is >= 1 and <= 8) return o;
                }
            }
        }
        catch { }
        return 1;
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

                    long px = (long)Convert.ToInt64(coll[0].Width) * Convert.ToInt64(coll[0].Height);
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
                    r.PixelWidth = r.Frames[0].PixelWidth;
                    r.PixelHeight = r.Frames[0].PixelHeight;
                    return true;
                }
            }

            using var one = new IM.MagickImage();
            one.Read(path, settings);
            FillInfo(r, one);
            one.AutoOrient();
            r.Frames.Clear(); r.Delays.Clear();
            r.Frames.Add(ImageOps.FromMagick(one));
            r.PixelWidth = r.Frames[0].PixelWidth;
            r.PixelHeight = r.Frames[0].PixelHeight;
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
        r.ColorMode = img.ColorSpace switch
        {
            IM.ColorSpace.CMYK => "CMYK",
            IM.ColorSpace.Gray or IM.ColorSpace.LinearGray => Loc.T("Graustufen"),
            _ => img.HasAlpha ? "RGBA" : "RGB"
        };
    }

    // ---------------------------------------------------------------- Schnelle Vorschau (erstes Einzelbild) für Animationen
    /// <summary>Dekodiert nur das erste Bild von GIF/APNG/animiertem WebP über WIC – erscheint sofort, während die komplette Animation noch lädt.</summary>
    public static BitmapSource? TryQuickFirstFrame(string path)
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
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var f = dec.Frames[0];
            f.Freeze();
            return f;
        }
        catch { return null; }
    }

    // ---------------------------------------------------------------- Vektor in höherer Auflösung (beim Hineinzoomen)
    /// <summary>
    /// Rendert SVG/EPS/PDF/AI/PS neu mit größerer Kantenlänge (<paramref name="targetMaxSide"/> Pixel), damit beim Hineinzoomen Vektorinhalt scharf bleibt.
    /// <paramref name="currentMaxSide"/> ist die Kantenlänge des bisherigen Bitmaps (für die EPS-Dichte).
    /// </summary>
    public static async Task<BitmapSource?> RenderVectorAtAsync(string path, int targetMaxSide, int currentMaxSide, CancellationToken ct)
    {
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        try
        {
            if (ext == "svg")
            {
                var disp = Application.Current.Dispatcher;
                return await disp.InvokeAsync(() => RenderSvg(path, targetMaxSide, 4096));
            }
            if (IsGhostscriptVector(ext))
            {
                return await Task.Run<BitmapSource?>(() =>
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

    // ---------------------------------------------------------------- SVG
    private static bool TrySvg(string path, LoadedImage r, List<string> errors)
    {
        try
        {
            BitmapSource? bmp = null;
            var disp = Application.Current.Dispatcher;
            disp.Invoke(() => bmp = RenderSvg(path));
            if (bmp == null) return false;
            r.Frames.Add(bmp);
            r.PixelWidth = bmp.PixelWidth;
            r.PixelHeight = bmp.PixelHeight;
            r.ColorMode = Loc.T("Vektor");
            r.Note = Loc.T("SVG (Vektor) – dargestellt in ") + bmp.PixelWidth + "×" + bmp.PixelHeight + " px.";
            return true;
        }
        catch (Exception ex)
        {
            errors.Add("SVG: " + ex.Message);
            return false;
        }
    }

    private static BitmapSource? RenderSvg(string path, double target = 2048, double maxScale = 16)
    {
        var settings = new WpfDrawingSettings
        {
            IncludeRuntime = false,
            TextAsGeometry = false,
            OptimizePath = true,
            CultureInfo = CultureInfo.InvariantCulture
        };
        using var reader = new FileSvgReader(settings);
        var dg = reader.Read(path);
        if (dg == null) return null;

        var b = dg.Bounds;
        if (b.IsEmpty || b.Width < 1 || b.Height < 1) b = new Rect(0, 0, 512, 512);

        double scale = target / Math.Max(b.Width, b.Height);
        scale = Math.Min(scale, maxScale);
        int pw = Math.Max(1, (int)Math.Ceiling(b.Width * scale));
        int ph = Math.Max(1, (int)Math.Ceiling(b.Height * scale));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-b.X, -b.Y));
            dc.DrawDrawing(dg);
            dc.Pop();
            dc.Pop();
        }
        var rtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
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
