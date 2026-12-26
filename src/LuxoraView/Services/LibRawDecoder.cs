using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Volle RAW-Entwicklung (Demosaicing) über LibRaw (C-API), wenn <c>libraw.dll</c> (x64) neben LuxoraView.exe
/// oder im Unterordner <c>LibRaw\</c> liegt. Ohne DLL wird still übersprungen (dann: Windows-Codec bzw. eingebettete Vorschau).
/// Unterstützt alles, was LibRaw kann: ORF, RAF, ARW, NEF, CR2, CR3, CRW, DNG, RW2, PEF, X3F …
/// Ausgabe mit 16 Bit je Kanal (WPF Rgb48); nur bei extrem großen Bildern 8 Bit. Die EXIF-Drehung wird von LibRaw selbst angewendet.
/// </summary>
internal static class LibRawDecoder
{
    private static bool _resolverSet;
    private static string? _dllPath;
    private static bool _probed;

    private const string Lib = "libraw";

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr libraw_init(uint flags);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] private static extern int libraw_open_wfile(IntPtr lr, string file);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int libraw_unpack(IntPtr lr);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int libraw_dcraw_process(IntPtr lr);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr libraw_dcraw_make_mem_image(IntPtr lr, out int err);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_dcraw_clear_mem(IntPtr img);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_close(IntPtr lr);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_output_bps(IntPtr lr, int value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_output_color(IntPtr lr, int value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_no_auto_bright(IntPtr lr, int value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_gamma(IntPtr lr, int index, float value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_bright(IntPtr lr, float value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_highlight(IntPtr lr, int value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern void libraw_set_user_mul(IntPtr lr, int index, float value);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern float libraw_get_cam_mul(IntPtr lr, int index);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int libraw_get_iwidth(IntPtr lr);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int libraw_get_iheight(IntPtr lr);

    public static bool IsAvailable
    {
        get { Probe(); return _dllPath != null; }
    }

    private static void Probe()
    {
        if (_probed) return;
        _probed = true;
        var baseDir = AppContext.BaseDirectory;
        foreach (var p in new[]
        {
            Path.Combine(baseDir, "libraw.dll"),
            Path.Combine(baseDir, "LibRaw", "libraw.dll"),
            Path.Combine(baseDir, "runtimes", "win-x64", "native", "libraw.dll")
        })
            if (File.Exists(p)) { _dllPath = p; break; }

        if (_dllPath != null && !_resolverSet)
        {
            _resolverSet = true;
            NativeLibrary.SetDllImportResolver(typeof(LibRawDecoder).Assembly, (name, asm, search) =>
                name == Lib && NativeLibrary.TryLoad(_dllPath!, out var h) ? h : IntPtr.Zero);
        }
    }

    /// <param name="linear">Lineare Ausgabe (Gamma 1, ohne automatische Helligkeit) für die HDR-Anzeige.</param>
    public static bool TryDecode(string path, LoadedImage r, List<string> errors, bool linear = false)
    {
        Probe();
        if (_dllPath == null) return false;

        IntPtr lr = IntPtr.Zero, mem = IntPtr.Zero;
        try
        {
            lr = libraw_init(0);
            if (lr == IntPtr.Zero) throw new InvalidOperationException("LibRaw konnte nicht initialisiert werden.");

            libraw_set_output_color(lr, 1);      // sRGB
            var cfg = SettingsStore.Current;
            libraw_set_no_auto_bright(lr, cfg.RawAutoBright ? 0 : 1);
            if (linear) { libraw_set_gamma(lr, 0, 1f); libraw_set_gamma(lr, 1, 1f); libraw_set_no_auto_bright(lr, 1); }
            else if (Math.Abs(cfg.RawBrightEv) > 0.01) libraw_set_bright(lr, (float)Math.Pow(2, Math.Clamp(cfg.RawBrightEv, -3, 3)));
            libraw_set_highlight(lr, cfg.RawHighlight is 0 or 1 or 2 or 5 ? cfg.RawHighlight : 0);

            int rc = libraw_open_wfile(lr, path);
            if (rc != 0) throw new InvalidDataException("LibRaw open: Fehler " + rc);

            // Weißabgleich: „Kamera“ übernimmt die Multiplikatoren der Aufnahme, die Temperatur verschiebt Rot gegen Blau
            bool camWb = cfg.RawWhiteBalance == "camera";
            double temp = Math.Clamp(cfg.RawTemperature, -100, 100);
            if (camWb || Math.Abs(temp) > 0.5)
            {
                var m = new float[4];
                for (int i = 0; i < 4; i++) m[i] = libraw_get_cam_mul(lr, i);
                if (m[0] > 0 && m[1] > 0 && m[2] > 0)
                {
                    if (m[3] <= 0) m[3] = m[1];
                    double f = Math.Pow(2, temp / 100.0 * 0.5);          // ±100 = ±½ Blendenstufe
                    m[0] = (float)(m[0] * f);
                    m[2] = (float)(m[2] / f);
                    for (int i = 0; i < 4; i++) libraw_set_user_mul(lr, i, m[i]);
                }
            }

            // 16 Bit je Kanal (6 Byte/Pixel); nur bei absurd großen Bildern (> ca. 300 MP, Puffer > 2 GB) auf 8 Bit zurückfallen
            long pixels = (long)libraw_get_iwidth(lr) * libraw_get_iheight(lr);
            int bps = pixels > 0 && pixels * 6 < int.MaxValue - 64 ? 16 : 8;
            libraw_set_output_bps(lr, bps);
            rc = libraw_unpack(lr);
            if (rc != 0) throw new InvalidDataException("LibRaw unpack: Fehler " + rc);
            rc = libraw_dcraw_process(lr);
            if (rc != 0) throw new InvalidDataException("LibRaw process: Fehler " + rc);

            mem = libraw_dcraw_make_mem_image(lr, out int err);
            if (mem == IntPtr.Zero || err != 0) throw new InvalidDataException("LibRaw make_mem_image: Fehler " + err);

            // libraw_processed_image_t: int type; ushort height, width, colors, bits; uint data_size; byte data[]
            int type = Marshal.ReadInt32(mem, 0);
            int height = (ushort)Marshal.ReadInt16(mem, 4);
            int width = (ushort)Marshal.ReadInt16(mem, 6);
            int colors = (ushort)Marshal.ReadInt16(mem, 8);
            int bits = (ushort)Marshal.ReadInt16(mem, 10);
            int size = Marshal.ReadInt32(mem, 12);
            int bytesPerPixel = bits == 16 ? 6 : 3;
            if (type != 1 /* LIBRAW_IMAGE_BITMAP */ || (bits != 8 && bits != 16) || colors != 3 || width <= 0 || height <= 0
                || (long)width * height * bytesPerPixel != size)
                throw new InvalidDataException("Unerwartetes LibRaw-Bildformat.");

            // 16 Bit: native Little-Endian-ushort je Kanal = WPF Rgb48
            var data = new byte[size];
            Marshal.Copy(IntPtr.Add(mem, 16), data, 0, size);
            var bmp = BitmapSource.Create(width, height, 96, 96, bits == 16 ? PixelFormats.Rgb48 : PixelFormats.Rgb24,
                null, data, width * bytesPerPixel);
            bmp.Freeze();

            r.Frames.Clear();
            r.IsLinear = linear;
            r.Frames.Add(bmp);
            r.PixelWidth = width;
            r.PixelHeight = height;
            r.BitsPerChannel = bits;
            r.BitsPerPixel = bits * 3;
            r.ColorMode = Loc.T("RGB (RAW entwickelt)");
            r.Note = Loc.F("RAW mit LibRaw entwickelt ({0} Bit, {1}, sRGB).", bits, camWb ? Loc.T("Kamera-Weißabgleich") : Loc.T("Standard-Weißabgleich"));
            return true;
        }
        catch (Exception ex)
        {
            errors.Add("LibRaw: " + ex.Message);
            return false;
        }
        finally
        {
            if (mem != IntPtr.Zero) libraw_dcraw_clear_mem(mem);
            if (lr != IntPtr.Zero) libraw_close(lr);
        }
    }
}
