using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Thumbs;

[ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IThumbnailProvider
{
    [PreserveSig] int GetThumbnail(uint cx, out IntPtr phbmp, out uint pdwAlpha);
}

[ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IInitializeWithStream
{
    [PreserveSig] int Initialize(IStream pstream, uint grfMode);
}

/// <summary>Explorer-Miniaturen für PSD, Affinity, EPS und RAW (läuft im Shell-Host, nur lesend).</summary>
[ComVisible(true)]
[Guid(ClsidString)]
[ProgId("LuxoraView.ThumbnailProvider")]
[ClassInterface(ClassInterfaceType.None)]
public sealed class ThumbnailProvider : IInitializeWithStream, IThumbnailProvider
{
    public const string ClsidString = "7B1D4B2E-3C5A-4E0F-9A66-5D2F0E8C1A31";
    private Stream? _stream;

    public int Initialize(IStream pstream, uint grfMode)
    {
        _stream = new ComStream(pstream);
        return 0;
    }

    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

    public int GetThumbnail(uint cx, out IntPtr phbmp, out uint pdwAlpha)
    {
        phbmp = IntPtr.Zero; pdwAlpha = 2;   // WTSAT_ARGB
        try
        {
            if (_stream == null) return unchecked((int)0x80004005);
            // Dateityp ist über den Stream nicht bekannt → an den Magic Bytes erkennen
            var src = Sniff(_stream, (int)cx);
            if (src == null) return unchecked((int)0x80004005);
            var thumb = Fit(src, (int)cx);
            phbmp = ToHBitmap(thumb);
            return phbmp == IntPtr.Zero ? unchecked((int)0x80004005) : 0;
        }
        catch { return unchecked((int)0x80004005); }
    }

    private static BitmapSource? Sniff(Stream s, int size)
    {
        var h = new byte[8];
        s.Position = 0; int n = s.Read(h, 0, 8);
        string ext;
        if (n >= 4 && h[0] == '8' && h[1] == 'B' && h[2] == 'P' && h[3] == 'S') ext = "psd";
        else if (n >= 4 && h[0] == 0xC5 && h[1] == 0xD0 && h[2] == 0xD3 && h[3] == 0xC6) ext = "eps";
        else if (n >= 4 && h[0] == '%' && h[1] == '!' ) ext = "eps";
        else if (n >= 4 && ((h[0] == 'I' && h[1] == 'I') || (h[0] == 'M' && h[1] == 'M'))) ext = "raw";
        else if (n >= 3 && h[0] == 0xFF && h[1] == 0xD8) ext = "raw";
        else if (n >= 4 && h[0] == 'F' && h[1] == 'U' && h[2] == 'J' && h[3] == 'I') ext = "raf";
        else if (n >= 4 && h[0] == 'I' && h[1] == 'I' && h[2] == 'R' && h[3] == 'O') ext = "orf";
        else ext = "af";      // Affinity: Container mit eingebettetem PNG
        var r = Extractors.Extract(s, ext, size);
        // Fallback: falls Affinity-Annahme keine Treffer liefert, JPEG-Suche versuchen
        return r ?? Extractors.Extract(s, "raw", size);
    }

    private static BitmapSource Fit(BitmapSource src, int max)
    {
        double scale = Math.Min((double)max / src.PixelWidth, (double)max / src.PixelHeight);
        if (scale >= 1) return src;
        var t = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        t.Freeze();
        return t;
    }

    private static IntPtr ToHBitmap(BitmapSource src)
    {
        var fmt = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = fmt.PixelWidth, h = fmt.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        fmt.CopyPixels(px, stride, 0);
        // vormultiplizieren (Explorer erwartet bei ARGB premultiplied)
        for (int i = 0; i < px.Length; i += 4)
        {
            int a = px[i + 3];
            if (a == 255) continue;
            px[i] = (byte)(px[i] * a / 255); px[i + 1] = (byte)(px[i + 1] * a / 255); px[i + 2] = (byte)(px[i + 2] * a / 255);
        }
        var bi = new BITMAPINFO { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
        IntPtr bits;
        var hbm = CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
        if (hbm == IntPtr.Zero) return IntPtr.Zero;
        Marshal.Copy(px, 0, bits, px.Length);
        return hbm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
