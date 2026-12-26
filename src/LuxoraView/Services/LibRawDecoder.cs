using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Volle RAW-Entwicklung (Demosaicing) über LibRaw (C-API), wenn <c>libraw.dll</c> (x64) neben LuxoraView.exe
/// oder im Unterordner <c>LibRaw\</c> liegt. Ohne DLL wird still übersprungen (dann: Windows-Codec bzw. eingebettete Vorschau).
/// Unterstützt alles, was LibRaw kann: ORF, RAF, ARW, NEF, CR2, CR3, CRW, DNG, RW2, PEF, X3F …
/// Die EXIF-Drehung wird von LibRaw selbst angewendet.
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

    public static bool TryDecode(string path, LoadedImage r, List<string> errors)
    {
        Probe();
        if (_dllPath == null) return false;

        IntPtr lr = IntPtr.Zero, mem = IntPtr.Zero;
        try
        {
            lr = libraw_init(0);
            if (lr == IntPtr.Zero) throw new InvalidOperationException("LibRaw konnte nicht initialisiert werden.");

            libraw_set_output_bps(lr, 8);
            libraw_set_output_color(lr, 1);      // sRGB
            libraw_set_no_auto_bright(lr, 0);

            int rc = libraw_open_wfile(lr, path);
            if (rc != 0) throw new InvalidDataException("LibRaw open: Fehler " + rc);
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
            if (type != 1 /* LIBRAW_IMAGE_BITMAP */ || bits != 8 || colors != 3 || width <= 0 || height <= 0)
                throw new InvalidDataException("Unerwartetes LibRaw-Bildformat.");

            var data = new byte[size];
            Marshal.Copy(IntPtr.Add(mem, 16), data, 0, size);
            var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Rgb24, null, data, width * 3);
            bmp.Freeze();

            r.Frames.Clear();
            r.Frames.Add(bmp);
            r.PixelWidth = width;
            r.PixelHeight = height;
            r.BitsPerChannel = 8;
            r.BitsPerPixel = 24;
            r.ColorMode = Loc.T("RGB (RAW entwickelt)");
            r.Note = Loc.T("RAW mit LibRaw entwickelt (Standard-Weißabgleich, sRGB).");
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
