using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>Ergebnis eines Ladevorgangs inklusive Info-Daten für die Infoleiste.</summary>
public sealed class LoadedImage
{
    public string Path { get; set; } = "";
    public List<BitmapSource> Frames { get; } = new();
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
    public BitmapSource? First => Frames.Count > 0 ? Frames[0] : null;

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

public static class ImageOps
{
    /// <summary>EXIF-Orientierung (1..8) anwenden.</summary>
    public static BitmapSource ApplyOrientation(BitmapSource src, int orientation)
    {
        if (orientation <= 1 || orientation > 8) return src;
        var g = new TransformGroup();
        switch (orientation)
        {
            case 2: g.Children.Add(new ScaleTransform(-1, 1)); break;
            case 3: g.Children.Add(new RotateTransform(180)); break;
            case 4: g.Children.Add(new ScaleTransform(1, -1)); break;
            case 5: g.Children.Add(new ScaleTransform(-1, 1)); g.Children.Add(new RotateTransform(270)); break;
            case 6: g.Children.Add(new RotateTransform(90)); break;
            case 7: g.Children.Add(new ScaleTransform(-1, 1)); g.Children.Add(new RotateTransform(90)); break;
            case 8: g.Children.Add(new RotateTransform(270)); break;
        }
        var t = new TransformedBitmap(src, g);
        t.Freeze();
        return t;
    }

    /// <summary>Dreht ein Bitmap um ein Vielfaches von 90° im Uhrzeigersinn.</summary>
    public static BitmapSource Rotate(BitmapSource src, int degreesCw)
    {
        degreesCw = ((degreesCw % 360) + 360) % 360;
        if (degreesCw == 0) return src;
        var t = new TransformedBitmap(src, new RotateTransform(degreesCw));
        t.Freeze();
        return t;
    }

    public static BitmapSource Downscale(BitmapSource src, int maxDim)
    {
        var longest = Math.Max(src.PixelWidth, src.PixelHeight);
        if (longest <= maxDim) { if (!src.IsFrozen && src.CanFreeze) src.Freeze(); return src; }
        var s = (double)maxDim / longest;
        var t = new TransformedBitmap(src, new ScaleTransform(s, s));
        t.Freeze();
        return t;
    }

    public static int ChannelBits(PixelFormat f)
    {
        if (f == PixelFormats.BlackWhite || f == PixelFormats.Indexed1) return 1;
        if (f == PixelFormats.Indexed2 || f == PixelFormats.Gray2) return 2;
        if (f == PixelFormats.Indexed4 || f == PixelFormats.Gray4) return 4;
        if (f == PixelFormats.Indexed8 || f == PixelFormats.Gray8) return 8;
        if (f == PixelFormats.Gray16) return 16;
        if (f == PixelFormats.Gray32Float) return 32;
        if (f == PixelFormats.Bgr555) return 5;
        if (f == PixelFormats.Bgr565) return 6;
        if (f == PixelFormats.Bgr101010) return 10;
        if (f == PixelFormats.Rgb48 || f == PixelFormats.Rgba64 || f == PixelFormats.Prgba64) return 16;
        if (f == PixelFormats.Rgba128Float || f == PixelFormats.Prgba128Float || f == PixelFormats.Rgb128Float) return 32;
        return 8;
    }

    public static string ColorModeOf(PixelFormat f)
    {
        if (f == PixelFormats.BlackWhite) return "S/W";
        if (f == PixelFormats.Cmyk32) return "CMYK";
        if (f == PixelFormats.Gray2 || f == PixelFormats.Gray4 || f == PixelFormats.Gray8 ||
            f == PixelFormats.Gray16 || f == PixelFormats.Gray32Float) return Loc.T("Graustufen");
        if (f == PixelFormats.Indexed1 || f == PixelFormats.Indexed2 || f == PixelFormats.Indexed4 ||
            f == PixelFormats.Indexed8) return Loc.T("Palette");
        if (f == PixelFormats.Bgra32 || f == PixelFormats.Pbgra32 || f == PixelFormats.Rgba64 ||
            f == PixelFormats.Prgba64 || f == PixelFormats.Rgba128Float || f == PixelFormats.Prgba128Float) return "RGBA";
        return "RGB";
    }

    /// <summary>Konvertiert ein ImageMagick-Bild über einen schnellen PNG-Umweg (erhält Alpha) in ein WPF-Bitmap.</summary>
    public static BitmapSource FromMagick(IM.IMagickImage<ushort> img)
    {
        img.Depth = 8;
        img.Settings.SetDefine(IM.MagickFormat.Png, "compression-level", "1");
        using var ms = new MemoryStream();
        img.Write(ms, IM.MagickFormat.Png);
        ms.Position = 0;
        var dec = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var f = dec.Frames[0];
        f.Freeze();
        return f;
    }

    /// <summary>Bild exakt mit schwarzen Rechtecken überschreiben (Pixel werden zerstört). Rechtecke in Pixelkoordinaten.</summary>
    public static BitmapSource BurnRectangles(BitmapSource src, IEnumerable<Rect> rects)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawImage(src, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
            foreach (var r in rects)
                dc.DrawRectangle(Brushes.Black, null, r);
        }
        var rtb = new RenderTargetBitmap(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public static BitmapSource EnsureFrozen(BitmapSource b)
    {
        if (!b.IsFrozen && b.CanFreeze) b.Freeze();
        return b;
    }
}
