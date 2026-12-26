using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>Ergebnis eines Ladevorgangs inklusive Info-Daten für die Infoleiste.</summary>
public sealed class LoadedImage
{
    public string Path { get; set; } = "";
    /// <summary>Avalonia-Bitmaps sind unveränderlich und dürfen in Hintergrund-Threads erzeugt werden.</summary>
    public List<Bitmap> Frames { get; } = new();
    public List<TimeSpan> Delays { get; } = new();
    /// <summary>0 = endlos.</summary>
    public int LoopCount { get; set; }
    public Uri? VideoUri { get; set; }

    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }
    public string FormatName { get; set; } = "";
    public int BitsPerChannel { get; set; }
    public int BitsPerPixel { get; set; }
    public string ColorMode { get; set; } = "";
    public string? Note { get; set; }
    public bool IsPreviewOnly { get; set; }
    public bool BrowserRecommended { get; set; }
    /// <summary>Pixel sind linear (nicht sRGB-kodiert), z. B. RAW für die HDR-Anzeige.</summary>
    public bool IsLinear { get; set; }

    public bool IsVideo => VideoUri != null;
    public bool IsAnimated => Frames.Count > 1 || IsVideo;
    public Bitmap? First => Frames.Count > 0 ? Frames[0] : null;

    public string BitDepthText
    {
        get
        {
            if (BitsPerChannel <= 0 && BitsPerPixel <= 0) return "";
            var parts = new List<string>();
            if (BitsPerChannel > 0) parts.Add(Loc.F("{0} Bit/Kanal", BitsPerChannel));
            if (BitsPerPixel > 0) parts.Add(Loc.F("{0} Bit/Pixel", BitsPerPixel));
            return string.Join(" · ", parts) + (string.IsNullOrEmpty(ColorMode) ? "" : $" ({Loc.T(ColorMode)})");
        }
    }
}

/// <summary>
/// Bitmap-Hilfen (Ersatz für WPF TransformedBitmap/RenderTargetBitmap). Intern wird mit BGRA8888-Puffern
/// (nicht vormultipliziert) gearbeitet; die Avalonia-Bitmaps werden daraus erzeugt.
/// </summary>
public static class ImageOps
{
    /// <summary>Rohpixel: BGRA, 4 Byte je Pixel, Stride = Width*4, Alpha nicht vormultipliziert.</summary>
    public sealed record Pixels(int Width, int Height, byte[] Bgra);

    // ---------------------------------------------------------------- Erzeugen / Auslesen
    public static Bitmap FromBgra(byte[] bgra, int width, int height, int stride = 0, bool premultiplied = false)
    {
        if (stride <= 0) stride = width * 4;
        var wb = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888,
            premultiplied ? AlphaFormat.Premul : AlphaFormat.Unpremul);
        using (var fb = wb.Lock())
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(bgra, y * stride, fb.Address + y * fb.RowBytes, width * 4);
        }
        return wb;
    }

    public static Bitmap FromPixels(Pixels p) => FromBgra(p.Bgra, p.Width, p.Height);

    /// <summary>RGB24 (z. B. von LibRaw) → Bitmap.</summary>
    public static Bitmap FromRgb24(byte[] rgb, int width, int height, int stride = 0)
    {
        if (stride <= 0) stride = width * 3;
        var bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int s = y * stride, d = y * width * 4;
            for (int x = 0; x < width; x++, s += 3, d += 4)
            {
                bgra[d] = rgb[s + 2]; bgra[d + 1] = rgb[s + 1]; bgra[d + 2] = rgb[s]; bgra[d + 3] = 255;
            }
        }
        return FromBgra(bgra, width, height);
    }

    /// <summary>RGB48 (16 Bit Little-Endian je Kanal, z. B. von LibRaw) → 8-Bit-BGRA-Bitmap.</summary>
    public static Bitmap FromRgb48(byte[] rgb48, int width, int height, int stride = 0)
    {
        if (stride <= 0) stride = width * 6;
        var bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int s = y * stride, d = y * width * 4;
            for (int x = 0; x < width; x++, s += 6, d += 4)
            {
                // High-Byte jedes Little-Endian-ushort (entspricht >> 8)
                bgra[d]     = rgb48[s + 5];
                bgra[d + 1] = rgb48[s + 3];
                bgra[d + 2] = rgb48[s + 1];
                bgra[d + 3] = 255;
            }
        }
        return FromBgra(bgra, width, height);
    }

    /// <summary>Graustufen 8 Bit → Bitmap.</summary>
    public static Bitmap FromGray8(byte[] gray, int width, int height)
    {
        var bgra = new byte[width * height * 4];
        for (int i = 0, d = 0; i < width * height; i++, d += 4)
        {
            bgra[d] = bgra[d + 1] = bgra[d + 2] = gray[i]; bgra[d + 3] = 255;
        }
        return FromBgra(bgra, width, height);
    }

    /// <summary>Liest die Pixel einer Bitmap als BGRA (nicht vormultipliziert).</summary>
    public static Pixels ToPixels(Bitmap src)
    {
        int w = src.PixelSize.Width, h = src.PixelSize.Height;
        var buf = new byte[w * h * 4];
        var handle = GCHandle.Alloc(buf, GCHandleType.Pinned);
        try
        {
            src.CopyPixels(new PixelRect(0, 0, w, h), handle.AddrOfPinnedObject(), buf.Length, w * 4);
        }
        finally { handle.Free(); }

        bool premul = src is WriteableBitmap { AlphaFormat: AlphaFormat.Premul } || src.AlphaFormat == AlphaFormat.Premul;
        bool rgba = src.Format is { } f && f == PixelFormat.Rgba8888;
        if (rgba || premul)
        {
            for (int i = 0; i < buf.Length; i += 4)
            {
                if (rgba) (buf[i], buf[i + 2]) = (buf[i + 2], buf[i]);
                if (premul)
                {
                    int a = buf[i + 3];
                    if (a is > 0 and < 255)
                    {
                        buf[i] = (byte)Math.Min(255, buf[i] * 255 / a);
                        buf[i + 1] = (byte)Math.Min(255, buf[i + 1] * 255 / a);
                        buf[i + 2] = (byte)Math.Min(255, buf[i + 2] * 255 / a);
                    }
                }
            }
        }
        return new Pixels(w, h, buf);
    }

    // ---------------------------------------------------------------- Geometrie
    /// <summary>EXIF-Orientierung (1..8) anwenden.</summary>
    public static Bitmap ApplyOrientation(Bitmap src, int orientation)
    {
        if (orientation <= 1 || orientation > 8) return src;
        var p = ToPixels(src);
        p = orientation switch
        {
            2 => FlipH(p),
            3 => Rot(p, 180),
            4 => FlipV(p),
            5 => Rot(FlipH(p), 270),
            6 => Rot(p, 90),
            7 => Rot(FlipH(p), 90),
            8 => Rot(p, 270),
            _ => p
        };
        return FromPixels(p);
    }

    /// <summary>Dreht ein Bitmap um ein Vielfaches von 90° im Uhrzeigersinn.</summary>
    public static Bitmap Rotate(Bitmap src, int degreesCw)
    {
        degreesCw = ((degreesCw % 360) + 360) % 360;
        if (degreesCw == 0) return src;
        return FromPixels(Rot(ToPixels(src), degreesCw));
    }

    public static Bitmap Downscale(Bitmap src, int maxDim)
    {
        var longest = Math.Max(src.PixelSize.Width, src.PixelSize.Height);
        if (longest <= maxDim) return src;
        var s = (double)maxDim / longest;
        var size = new PixelSize(Math.Max(1, (int)Math.Round(src.PixelSize.Width * s)), Math.Max(1, (int)Math.Round(src.PixelSize.Height * s)));
        return src.CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality);
    }

    public static Pixels Rot(Pixels p, int deg)
    {
        deg = ((deg % 360) + 360) % 360;
        if (deg == 0) return p;
        int w = p.Width, h = p.Height;
        var s = MemoryMarshal.Cast<byte, uint>(p.Bgra.AsSpan());
        int nw = deg == 180 ? w : h, nh = deg == 180 ? h : w;
        var o = new byte[p.Bgra.Length];
        var d = MemoryMarshal.Cast<byte, uint>(o.AsSpan());
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int nx, ny;
                switch (deg)
                {
                    case 90: nx = h - 1 - y; ny = x; break;
                    case 180: nx = w - 1 - x; ny = h - 1 - y; break;
                    default: nx = y; ny = w - 1 - x; break;   // 270
                }
                d[ny * nw + nx] = s[y * w + x];
            }
        return new Pixels(nw, nh, o);
    }

    public static Pixels FlipH(Pixels p)
    {
        var o = new byte[p.Bgra.Length];
        var s = MemoryMarshal.Cast<byte, uint>(p.Bgra.AsSpan());
        var d = MemoryMarshal.Cast<byte, uint>(o.AsSpan());
        for (int y = 0; y < p.Height; y++)
            for (int x = 0; x < p.Width; x++)
                d[y * p.Width + (p.Width - 1 - x)] = s[y * p.Width + x];
        return p with { Bgra = o };
    }

    public static Pixels FlipV(Pixels p)
    {
        var o = new byte[p.Bgra.Length];
        int row = p.Width * 4;
        for (int y = 0; y < p.Height; y++)
            Buffer.BlockCopy(p.Bgra, y * row, o, (p.Height - 1 - y) * row, row);
        return p with { Bgra = o };
    }

    // ---------------------------------------------------------------- ImageMagick
    /// <summary>Konvertiert ein ImageMagick-Bild (Alpha bleibt erhalten) in eine Avalonia-Bitmap.</summary>
    public static Bitmap FromMagick(IM.IMagickImage<ushort> img)
    {
        int w = (int)img.Width, h = (int)img.Height;
        if (img.ColorSpace == IM.ColorSpace.CMYK) img.TransformColorSpace(IM.ColorProfiles.SRGB);
        else if (img.ColorSpace != IM.ColorSpace.sRGB && img.ColorSpace != IM.ColorSpace.Gray) img.ColorSpace = IM.ColorSpace.sRGB;
        using var px = img.GetPixelsUnsafe();
        var bgra = px.ToByteArray(0, 0, (uint)w, (uint)h, "BGRA") ?? throw new InvalidDataException("Magick: keine Pixel");
        return FromBgra(bgra, w, h);
    }

    /// <summary>Bitmap → ImageMagick (für Speichern als JPEG/TIFF/WebP …).</summary>
    public static IM.MagickImage ToMagick(Bitmap src)
    {
        var p = ToPixels(src);
        var settings = new IM.PixelReadSettings((uint)p.Width, (uint)p.Height, IM.StorageType.Char, IM.PixelMapping.BGRA);
        var img = new IM.MagickImage();
        img.ReadPixels(p.Bgra, settings);
        return img;
    }

    /// <summary>Dekodiert Bilddaten (PNG/JPEG/TIFF/…) aus einem Puffer, wendet optional die EXIF-Orientierung an.</summary>
    public static Bitmap DecodeBytes(byte[] buf, int offset, int count, bool autoOrient, out int depth, out string colorMode, out int fallbackOrientation)
    {
        using var img = new IM.MagickImage(new ReadOnlySpan<byte>(buf, offset, count));
        depth = (int)img.Depth;
        colorMode = ColorModeOf(img);
        fallbackOrientation = (int)img.Orientation;
        if (autoOrient) img.AutoOrient();
        return FromMagick(img);
    }

    public static string ColorModeOf(IM.IMagickImage<ushort> img) => img.ColorSpace switch
    {
        IM.ColorSpace.CMYK => "CMYK",
        IM.ColorSpace.Gray or IM.ColorSpace.LinearGray => Loc.T("Graustufen"),
        _ when img.ClassType == IM.ClassType.Pseudo && img.ColorType is IM.ColorType.Palette or IM.ColorType.PaletteAlpha => Loc.T("Palette"),
        _ => img.HasAlpha ? "RGBA" : "RGB"
    };

    // ---------------------------------------------------------------- Bearbeitung
    /// <summary>Bild exakt mit schwarzen Rechtecken überschreiben (Pixel werden zerstört). Rechtecke in Pixelkoordinaten.</summary>
    public static Bitmap BurnRectangles(Bitmap src, IEnumerable<Rect> rects)
    {
        var p = ToPixels(src);
        var d = MemoryMarshal.Cast<byte, uint>(p.Bgra.AsSpan());
        foreach (var r in rects)
        {
            int x0 = Math.Clamp((int)Math.Floor(r.X), 0, p.Width), y0 = Math.Clamp((int)Math.Floor(r.Y), 0, p.Height);
            int x1 = Math.Clamp((int)Math.Ceiling(r.Right), 0, p.Width), y1 = Math.Clamp((int)Math.Ceiling(r.Bottom), 0, p.Height);
            for (int y = y0; y < y1; y++)
                d.Slice(y * p.Width + x0, Math.Max(0, x1 - x0)).Fill(0xFF000000);
        }
        return FromPixels(p);
    }

    /// <summary>Speichert eine Bitmap als PNG oder JPEG (Endung entscheidet), ohne Metadaten.</summary>
    public static void Save(Bitmap bmp, string path, int jpegQuality = 92)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".png") { bmp.Save(path); return; }
        using var img = ToMagick(bmp);
        img.Strip();
        img.Quality = (uint)jpegQuality;
        img.Write(path);
    }
}
