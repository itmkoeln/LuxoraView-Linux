using Avalonia.Media.Imaging;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Lineare oder sRGB-kodierte Gleitkomma-Bilddaten (3 Floats pro Pixel: R, G, B) für die plattformneutrale HDR-Ansicht.
/// </summary>
public sealed class HdrImage
{
    public int Width { get; }
    public int Height { get; }
    public bool IsLinear { get; }
    public int BitsPerChannel { get; }
    public float[] Rgb { get; }

    public HdrImage(int width, int height, bool isLinear, int bitsPerChannel, float[] rgb)
    {
        Width = width;
        Height = height;
        IsLinear = isLinear;
        BitsPerChannel = bitsPerChannel;
        Rgb = rgb;
    }

    /// <summary>
    /// Rendert die HDR-Daten mit Belichtungskorrektur (EV) und Tonemapping (Reinhard-weiche Lichter) in eine Avalonia-Bitmap.
    /// </summary>
    public Bitmap RenderToBitmap(double exposureEv = 0, double gain = 1.0, double sdrWhiteNits = 203.0)
    {
        float scale = (float)(gain * Math.Pow(2.0, exposureEv) * (203.0 / Math.Clamp(sdrWhiteNits, 80.0, 1000.0)));
        int count = Width * Height;
        var bgra = new byte[count * 4];

        for (int i = 0; i < count; i++)
        {
            int si = i * 3;
            int di = i * 4;
            float r = Rgb[si];
            float g = Rgb[si + 1];
            float b = Rgb[si + 2];

            if (!IsLinear)
            {
                r = SrgbToLinear(r);
                g = SrgbToLinear(g);
                b = SrgbToLinear(b);
            }

            r = MathF.Max(0f, r * scale);
            g = MathF.Max(0f, g * scale);
            b = MathF.Max(0f, b * scale);

            // Sanftes Lichter-Komprimieren nur oberhalb von 1.0, damit SDR-Werte neutral bleiben
            r = SoftClip(r);
            g = SoftClip(g);
            b = SoftClip(b);

            bgra[di]     = (byte)Math.Clamp((int)MathF.Round(LinearToSrgb(b) * 255f), 0, 255);
            bgra[di + 1] = (byte)Math.Clamp((int)MathF.Round(LinearToSrgb(g) * 255f), 0, 255);
            bgra[di + 2] = (byte)Math.Clamp((int)MathF.Round(LinearToSrgb(r) * 255f), 0, 255);
            bgra[di + 3] = 255;
        }

        return ImageOps.FromBgra(bgra, Width, Height);
    }

    private static float SoftClip(float v) => v <= 1f ? v : 1f - 1f / (1f + (v - 1f));

    private static float SrgbToLinear(float c)
    {
        c = Math.Clamp(c, 0f, 1f);
        return c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static float LinearToSrgb(float c)
    {
        c = Math.Clamp(c, 0f, 1f);
        return c <= 0.0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1f / 2.4f) - 0.055f;
    }
}

/// <summary>
/// Lädt ein Bild für die HDR-Ansicht: RAW linear über LibRaw, HDR/EXR/16-Bit-Bilder über ImageMagick,
/// alles andere über den normalen Lader (sRGB-kodiert).
/// </summary>
public static class HdrDecoder
{
    /// <summary>Verstärkung für lineare RAW-Daten: 1,0 = Sensorweiß; ein mittleres Grau (ca. 0,2) soll etwa SDR-Weiß erreichen.</summary>
    public const double RawGain = 4.0;

    /// <summary>Standard-Einstieg (kompatibel zur Windows-Fassung): liefert Bitmap + Flag ob linear.</summary>
    public static (Bitmap Bitmap, bool Linear) Decode(string path, CancellationToken ct)
    {
        var kind = FormatCatalog.Get(path)?.Kind;
        if (kind == FormatKind.Raw && LibRawDecoder.IsAvailable)
        {
            var r = new LoadedImage { Path = path };
            var errors = new List<string>();
            if (LibRawDecoder.TryDecode(path, r, errors, linear: true) && r.First != null)
                return (r.First, true);
        }
        var img = ImageLoader.Load(path, ct);
        if (img.First == null) throw new InvalidOperationException(Loc.T("Dieses Format kann nicht angezeigt werden."));
        return (img.First, false);
    }

    /// <summary>Lädt volle lineare Gleitkomma-Pixel (16-Bit-RAW über LibRaw, EXR/HDR über ImageMagick oder normaler Lader als Rückfall).</summary>
    public static HdrImage DecodeLinear(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fi = FormatCatalog.Get(path);
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));

        if (fi?.Kind == FormatKind.Raw && LibRawDecoder.IsAvailable)
        {
            var errors = new List<string>();
            if (LibRawDecoder.TryDecodeLinear(path, out var rawHdr, errors) && rawHdr != null)
                return rawHdr;
        }

        if (ext is "exr" or "hdr")
        {
            try
            {
                using var img = new IM.MagickImage();
                img.Read(path, MagickSafety.Settings(path));
                ct.ThrowIfCancellationRequested();
                img.AutoOrient();
                int w = (int)img.Width, h = (int)img.Height;
                using var px = img.GetPixelsUnsafe();
                var raw = px.ToArray() ?? throw new InvalidDataException("Magick: keine Pixel");
                int ch = (int)img.ChannelCount;
                var rgb = new float[w * h * 3];
                const float inv = 1f / 65535f;
                for (int i = 0; i < w * h; i++)
                {
                    int s = i * ch;
                    int d = i * 3;
                    rgb[d]     = raw[s] * inv;
                    rgb[d + 1] = (ch > 1 ? raw[s + 1] : raw[s]) * inv;
                    rgb[d + 2] = (ch > 2 ? raw[s + 2] : raw[s]) * inv;
                }
                return new HdrImage(w, h, isLinear: true, (int)img.Depth, rgb);
            }
            catch (OperationCanceledException) { throw; }
            catch { /* Fallback auf normalen Lader */ }
        }

        var loaded = ImageLoader.Load(path, ct);
        if (loaded.First == null) throw new InvalidOperationException(Loc.T("Dieses Format kann nicht angezeigt werden."));
        var p = ImageOps.ToPixels(loaded.First);
        var srgb = new float[p.Width * p.Height * 3];
        const float inv8 = 1f / 255f;
        for (int i = 0; i < p.Width * p.Height; i++)
        {
            int s = i * 4;
            int d = i * 3;
            srgb[d]     = p.Bgra[s + 2] * inv8;
            srgb[d + 1] = p.Bgra[s + 1] * inv8;
            srgb[d + 2] = p.Bgra[s] * inv8;
        }
        return new HdrImage(p.Width, p.Height, isLinear: false, loaded.BitsPerChannel > 0 ? loaded.BitsPerChannel : 8, srgb);
    }
}
