using System.IO;

namespace LuxoraView.Services;

public enum FormatKind
{
    Standard,   // jpg, png, bmp, tiff ...
    Modern,     // webp, avif, heic, jxl
    Raw,        // Kamera-RAW
    Affinity,   // Affinity-Dokumente (eingebettetes Vorschaubild)
    Photoshop,
    Vector,     // svg, eps
    Animated,   // gif, apng
    Video,      // webm
    Other       // weitere Pixel-/Dokumentformate, die ImageMagick liest (tga, dds, exr, pnm, xcf …)
}

/// <param name="InAssociations">false = wird nicht in der Dateizuordnung angeboten (z. B. PDF – soll nie versehentlich übernommen werden).</param>
public sealed record FormatInfo(string Ext, string DisplayName, FormatKind Kind, bool CanBeAnimated = false, bool InAssociations = true);

/// <summary>Alle vom Viewer unterstützten Dateiendungen.</summary>
public static class FormatCatalog
{
    private static readonly FormatInfo[] All =
    {
        // Standard
        new("jpg",  "JPEG", FormatKind.Standard),
        new("jpeg", "JPEG", FormatKind.Standard),
        new("jpe",  "JPEG", FormatKind.Standard),
        new("jfif", "JPEG", FormatKind.Standard),
        new("png",  "PNG",  FormatKind.Standard, true),
        new("apng", "APNG", FormatKind.Animated, true),
        new("gif",  "GIF",  FormatKind.Animated, true),
        new("bmp",  "BMP",  FormatKind.Standard),
        new("tif",  "TIFF", FormatKind.Standard),
        new("tiff", "TIFF", FormatKind.Standard),
        new("ico",  "Icon", FormatKind.Standard),
        new("cur",  "Cursor", FormatKind.Standard),
        new("dib",  "Bitmap (DIB)", FormatKind.Standard),
        new("rle",  "Bitmap (RLE)", FormatKind.Standard),
        new("jxr",  "JPEG XR", FormatKind.Standard),
        new("wdp",  "JPEG XR (WDP)", FormatKind.Standard),
        new("hdp",  "JPEG XR (HDP)", FormatKind.Standard),
        // Modern
        new("webp", "WebP", FormatKind.Modern, true),
        new("avif", "AVIF", FormatKind.Modern, true),
        new("heic", "HEIC", FormatKind.Modern),
        new("heif", "HEIF", FormatKind.Modern),
        new("hif",  "HEIF", FormatKind.Modern),
        new("heics", "HEIC (Animation)", FormatKind.Modern),
        new("heifs", "HEIF (Animation)", FormatKind.Modern),
        new("jxl",  "JPEG XL", FormatKind.Modern),
        // Vektor
        new("svg",  "SVG",  FormatKind.Vector),
        new("eps",  "EPS",  FormatKind.Vector),
        new("epsi", "EPS (Vorschau)", FormatKind.Vector),
        new("ai",   "Adobe Illustrator", FormatKind.Vector, false, false),
        new("ps",   "PostScript", FormatKind.Vector, false, false),
        new("pdf",  "PDF (erste Seite)", FormatKind.Vector, false, false),
        new("emf",  "EMF", FormatKind.Vector),
        new("wmf",  "WMF", FormatKind.Vector),
        // Photoshop
        new("psd",  "Photoshop (PSD)", FormatKind.Photoshop),
        new("psb",  "Photoshop (PSB)", FormatKind.Photoshop),
        // Affinity
        new("afphoto",  "Affinity Photo", FormatKind.Affinity),
        new("afdesign", "Affinity Designer", FormatKind.Affinity),
        new("afpub",    "Affinity Publisher", FormatKind.Affinity),
        new("af",       "Affinity (v3)", FormatKind.Affinity),
        new("ao",       "AO", FormatKind.Affinity),
        // RAW
        new("orf", "RAW (Olympus ORF)", FormatKind.Raw),
        new("raf", "RAW (Fujifilm RAF)", FormatKind.Raw),
        new("arw", "RAW (Sony ARW)", FormatKind.Raw),
        new("nef", "RAW (Nikon NEF)", FormatKind.Raw),
        new("cr2", "RAW (Canon CR2)", FormatKind.Raw),
        new("cr3", "RAW (Canon CR3)", FormatKind.Raw),
        new("crw", "RAW (Canon CRW)", FormatKind.Raw),
        new("dng", "RAW (Adobe DNG)", FormatKind.Raw),
        new("rw2", "RAW (Panasonic RW2)", FormatKind.Raw),
        new("pef", "RAW (Pentax PEF)", FormatKind.Raw),
        new("x3f", "RAW (Sigma X3F)", FormatKind.Raw),
        new("raw", "RAW", FormatKind.Raw),
        new("3fr", "RAW (Hasselblad 3FR)", FormatKind.Raw),
        new("ari", "RAW (ARRI ARI)", FormatKind.Raw),
        new("bay", "RAW (Casio BAY)", FormatKind.Raw),
        new("cs1", "RAW (Sinar CS1)", FormatKind.Raw),
        new("dcr", "RAW (Kodak DCR)", FormatKind.Raw),
        new("dcs", "RAW (Kodak DCS)", FormatKind.Raw),
        new("drf", "RAW (Kodak DRF)", FormatKind.Raw),
        new("erf", "RAW (Epson ERF)", FormatKind.Raw),
        new("fff", "RAW (Hasselblad FFF)", FormatKind.Raw),
        new("gpr", "RAW (GoPro GPR)", FormatKind.Raw),
        new("iiq", "RAW (Phase One IIQ)", FormatKind.Raw),
        new("k25", "RAW (Kodak K25)", FormatKind.Raw),
        new("kdc", "RAW (Kodak KDC)", FormatKind.Raw),
        new("mdc", "RAW (Minolta MDC)", FormatKind.Raw),
        new("mef", "RAW (Mamiya MEF)", FormatKind.Raw),
        new("mos", "RAW (Leaf MOS)", FormatKind.Raw),
        new("mrw", "RAW (Minolta MRW)", FormatKind.Raw),
        new("nrw", "RAW (Nikon NRW)", FormatKind.Raw),
        new("pxn", "RAW (Logitech PXN)", FormatKind.Raw),
        new("rwl", "RAW (Leica RWL)", FormatKind.Raw),
        new("sr2", "RAW (Sony SR2)", FormatKind.Raw),
        new("srf", "RAW (Sony SRF)", FormatKind.Raw),
        new("srw", "RAW (Samsung SRW)", FormatKind.Raw),
        // Weitere Formate über ImageMagick
        new("tga", "Targa (TGA)", FormatKind.Other),
        new("vda", "Targa (VDA)", FormatKind.Other),
        new("icb", "Targa (ICB)", FormatKind.Other),
        new("vst", "Targa (VST)", FormatKind.Other),
        new("dds", "DirectDraw Surface (DDS)", FormatKind.Other),
        new("exr", "OpenEXR", FormatKind.Other),
        new("hdr", "Radiance HDR", FormatKind.Other),
        new("pfm", "Portable Float Map", FormatKind.Other),
        new("jp2", "JPEG 2000", FormatKind.Other),
        new("j2k", "JPEG 2000 (J2K)", FormatKind.Other),
        new("j2c", "JPEG 2000 (J2C)", FormatKind.Other),
        new("jpc", "JPEG 2000 (JPC)", FormatKind.Other),
        new("pbm", "Portable Bitmap (PBM)", FormatKind.Other),
        new("pgm", "Portable Graymap (PGM)", FormatKind.Other),
        new("ppm", "Portable Pixmap (PPM)", FormatKind.Other),
        new("pnm", "Portable Anymap (PNM)", FormatKind.Other),
        new("pam", "Portable Arbitrary Map (PAM)", FormatKind.Other),
        new("wbmp", "Wireless Bitmap", FormatKind.Other),
        new("xbm", "X11 Bitmap", FormatKind.Other),
        new("xpm", "X11 Pixmap", FormatKind.Other),
        new("xwd", "X11 Window Dump", FormatKind.Other),
        new("pcx", "PCX", FormatKind.Other),
        new("dcx", "DCX", FormatKind.Other),
        new("sgi", "SGI", FormatKind.Other),
        new("sun", "Sun Raster", FormatKind.Other),
        new("ras", "Sun Raster", FormatKind.Other),
        new("pict", "Macintosh PICT", FormatKind.Other),
        new("pct", "Macintosh PICT", FormatKind.Other),
        new("qoi", "QOI", FormatKind.Other),
        new("fits", "FITS", FormatKind.Other),
        new("fts", "FITS", FormatKind.Other),
        new("dcm", "DICOM", FormatKind.Other),
        new("xcf", "GIMP (XCF)", FormatKind.Other),
        new("dpx", "DPX", FormatKind.Other),
        new("cin", "Cineon", FormatKind.Other),
        new("miff", "MIFF", FormatKind.Other),
        new("mtv", "MTV", FormatKind.Other),
        new("otb", "OTB", FormatKind.Other),
        new("palm", "Palm Bitmap", FormatKind.Other),
        new("pgx", "PGX", FormatKind.Other),
        // Video / animiert
        new("webm", "WebM (Video)", FormatKind.Video, true),
    };

    private static readonly Dictionary<string, FormatInfo> ByExt =
        All.ToDictionary(f => f.Ext, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<FormatInfo> Formats => All;

    public static string NormalizeExt(string pathOrExt)
    {
        var e = pathOrExt.StartsWith('.') || !pathOrExt.Contains('.') ? pathOrExt : Path.GetExtension(pathOrExt);
        return e.TrimStart('.').ToLowerInvariant();
    }

    public static bool IsSupported(string path) => ByExt.ContainsKey(NormalizeExt(Path.GetExtension(path)));

    public static FormatInfo? Get(string path) =>
        ByExt.TryGetValue(NormalizeExt(Path.GetExtension(path)), out var f) ? f : null;

    public static string OpenFileDialogFilter()
    {
        var all = string.Join(";", All.Select(f => "*." + f.Ext).Distinct());
        return $"Alle Bilder und Animationen|{all}|Alle Dateien|*.*";
    }
}
