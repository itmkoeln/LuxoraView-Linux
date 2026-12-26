using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Farbmanagement nur für die Anzeige: Pixel aus dem eingebetteten Profil des Bildes (ohne Profil: sRGB)
/// in das ICC-Profil des Monitors umrechnen. Dateien und Werkzeuge (Kopieren, Drucken, Bearbeiten) bleiben unverändert.
/// </summary>
internal static class ColorManagement
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDC(string? driver, string device, string? port, IntPtr devMode);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetICMProfileW(IntPtr hdc, ref int size, StringBuilder? name);

    private static readonly HashSet<string> TaggedExt = new(StringComparer.OrdinalIgnoreCase)
        { "jpg", "jpeg", "jpe", "jfif", "png", "tif", "tiff", "webp", "avif", "heic", "heif", "jxl", "psd", "jp2" };

    private const long MaxPixels = 120_000_000;

    /// <summary>Profildatei des Monitors, auf dem das Fenster liegt (oder des Hauptmonitors); null, wenn keiner eingerichtet ist.</summary>
    public static string? MonitorProfilePath(IntPtr hwnd)
    {
        try
        {
            var mon = MonitorHelper.Resolve("", hwnd);
            IntPtr dc = IntPtr.Zero;
            bool own = false;
            if (mon != null) { dc = CreateDC(null, mon.Device, null, IntPtr.Zero); own = dc != IntPtr.Zero; }
            if (dc == IntPtr.Zero) dc = GetDC(IntPtr.Zero);
            try
            {
                int size = 0;
                GetICMProfileW(dc, ref size, null);
                if (size <= 0) return null;
                var sb = new StringBuilder(size + 1);
                if (!GetICMProfileW(dc, ref size, sb)) return null;
                var p = sb.ToString();
                return File.Exists(p) ? p : null;
            }
            finally { if (own) DeleteDC(dc); else ReleaseDC(IntPtr.Zero, dc); }
        }
        catch { return null; }
    }

    /// <summary>Gibt das für den Monitor umgerechnete Bild zurück – oder das Original, wenn nichts zu tun ist oder etwas schiefgeht.</summary>
    public static Task<BitmapSource> ForDisplayAsync(string path, BitmapSource src, IntPtr hwnd)
    {
        if (!SettingsStore.Current.ColorManage) return Task.FromResult(src);
        var monitor = MonitorProfilePath(hwnd);
        if (monitor == null) return Task.FromResult(src);
        return Task.Run(() => Convert(path, src, monitor));
    }

    private static BitmapSource Convert(string path, BitmapSource src, string monitorProfile)
    {
        try
        {
            if ((long)src.PixelWidth * src.PixelHeight > MaxPixels) return src;
            var fmt = src.Format;
            if (fmt == PixelFormats.Gray8 || fmt == PixelFormats.Gray16 || fmt == PixelFormats.BlackWhite || fmt == PixelFormats.Indexed8) return src;

            string? srcFile = null;
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            if (TaggedExt.Contains(ext)) srcFile = EmbeddedProfileFile(path);

            bool monitorIsSrgb = Path.GetFileName(monitorProfile).Contains("sRGB", StringComparison.OrdinalIgnoreCase);
            if (srcFile == null && monitorIsSrgb) return src;              // sRGB → sRGB: nichts zu tun
            if (srcFile != null && SameFile(srcFile, monitorProfile)) return src;

            var srcCtx = srcFile != null ? new ColorContext(new Uri(srcFile)) : new ColorContext(PixelFormats.Bgra32);
            var dstCtx = new ColorContext(new Uri(monitorProfile));

            BitmapSource input = src;
            if (fmt != PixelFormats.Bgra32 && fmt != PixelFormats.Bgr24 && fmt != PixelFormats.Bgr32)
                input = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var cc = new ColorConvertedBitmap(input, srcCtx, dstCtx, PixelFormats.Bgra32);
            // In einen festen Puffer rechnen, damit die Anzeige nicht bei jedem Zeichnen neu umrechnet
            int stride = cc.PixelWidth * 4;
            var buf = new byte[(long)stride * cc.PixelHeight];
            cc.CopyPixels(buf, stride, 0);
            var bmp = BitmapSource.Create(cc.PixelWidth, cc.PixelHeight, src.DpiX, src.DpiY, PixelFormats.Bgra32, null, buf, stride);
            bmp.Freeze();
            return bmp;
        }
        catch { return src; }
    }

    /// <summary>Schreibt das eingebettete RGB-Profil in eine Zwischendatei (Name = Hash) und gibt den Pfad zurück; null, wenn keins da ist.</summary>
    private static string? EmbeddedProfileFile(string path)
    {
        try
        {
            using var img = new IM.MagickImage();
            img.Ping(path, MagickSafety.Settings(path));
            var icc = img.GetColorProfile();
            if (icc == null) return null;
            var cs = icc.ColorSpace.ToString();
            if (cs.Contains("CMYK", StringComparison.OrdinalIgnoreCase) || cs.Contains("Gray", StringComparison.OrdinalIgnoreCase)) return null;
            var data = icc.ToByteArray();
            if (data == null || data.Length < 128) return null;
            var name = Convert2Hex(SHA256.HashData(data)) + ".icc";
            var dir = Path.Combine(SettingsStore.Dir, "icc");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name);
            if (!File.Exists(file))
            {
                var tmp = file + "." + Environment.ProcessId + ".tmp";
                File.WriteAllBytes(tmp, data);
                try { File.Move(tmp, file, true); } catch { try { File.Delete(tmp); } catch { } }
            }
            return file;
        }
        catch { return null; }
    }

    private static string Convert2Hex(byte[] b) => System.Convert.ToHexString(b, 0, 16);

    private static bool SameFile(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
        }
        catch { return false; }
    }
}
