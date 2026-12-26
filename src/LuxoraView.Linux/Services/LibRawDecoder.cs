using System.Runtime.InteropServices;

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
    // Linux: libraw_open_wfile gibt es nur unter Windows – Pfad als UTF-8 übergeben
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern int libraw_open_file(IntPtr lr, [MarshalAs(UnmanagedType.LPUTF8Str)] string file);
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
        // 1) mitgelieferte Bibliothek (Flatpak/Snap/AppImage), 2) Systembibliothek (libraw23/libraw24 …)
        var candidates = new List<string>
        {
            Path.Combine(baseDir, "libraw.so"),
            Path.Combine(baseDir, "LibRaw", "libraw.so"),
        };
        candidates.AddRange(new[] { "libraw.so.24", "libraw.so.23", "libraw.so.22", "libraw.so.20", "libraw.so.19", "libraw.so", "libraw_r.so.23", "libraw_r.so" });
        if (OperatingSystem.IsWindows()) candidates.Insert(0, Path.Combine(baseDir, "libraw.dll"));

        IntPtr handle = IntPtr.Zero;
        foreach (var p in candidates)
        {
            if (Path.IsPathRooted(p) && !File.Exists(p)) continue;
            if (NativeLibrary.TryLoad(p, out handle)) { _dllPath = p; break; }
        }

        if (_dllPath != null && !_resolverSet)
        {
            _resolverSet = true;
            var h0 = handle;
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(LibRawDecoder).Assembly, (name, asm, search) =>
                    name == Lib ? h0 : IntPtr.Zero);
            }
            catch (InvalidOperationException) { /* Resolver bereits gesetzt */ }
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

            int rc = libraw_open_file(lr, path);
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
            var bmp = ImageOps.FromRgb24(data, width, height);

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
