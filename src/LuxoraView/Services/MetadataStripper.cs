using System.IO;
using IM = ImageMagick;

namespace LuxoraView.Services;

public sealed record MetaEntry(string Group, string Name, string Value, bool Sensitive);

public enum StripMode
{
    /// <summary>Alle Metadaten entfernen (JPEG/PNG verlustfrei, andere Formate werden neu geschrieben).</summary>
    All,
    /// <summary>Nur Standort, Seriennummern, Besitzer/Autor, Kommentare, IPTC und XMP entfernen (Neu-Kodierung).</summary>
    PersonalOnly
}

public sealed class StripOptions
{
    public StripMode Mode { get; set; } = StripMode.All;
    public bool KeepColorProfile { get; set; } = true;
    public bool KeepOrientation { get; set; } = true;
    public bool Overwrite { get; set; }
}

/// <summary>Zeigt in der Datei hinterlegte Metadaten an und entfernt persönliche Informationen (GPS, Kamera-/Besitzerdaten, Autor, Software, Kommentare, Vorschaubilder).</summary>
public static class MetadataStripper
{
    private static readonly string[] SensitiveNames =
    {
        "GPS", "Artist", "Copyright", "CameraOwnerName", "OwnerName", "BodySerialNumber", "LensSerialNumber", "SerialNumber",
        "HostComputer", "ImageUniqueID", "UserComment", "XPAuthor", "XPComment", "XPKeywords", "XPSubject", "XPTitle",
        "ImageDescription", "DocumentName", "Software", "DateTimeOriginal", "DateTimeDigitized", "Make", "Model", "LensModel"
    };

    public static bool IsSupported(string path)
    {
        var e = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        if (e is "heic" or "heif" && HeifSequence.TryReadDelays(path) != null) return false;   // würde die Animation zerstören
        return e is "jpg" or "jpeg" or "jpe" or "jfif" or "png" or "tif" or "tiff" or "webp" or "avif" or "heic" or "heif" or "jxl" or "bmp" or "gif";
    }

    // ---------------------------------------------------------------- Anzeigen
    public static List<MetaEntry> Inspect(string path)
    {
        var list = new List<MetaEntry>();
        try
        {
            using var img = new IM.MagickImage();
            img.Ping(path, MagickSafety.Settings(path));

            var exif = img.GetExifProfile();
            if (exif != null)
            {
                foreach (var v in exif.Values)
                {
                    var name = v.Tag.ToString();
                    string val;
                    try { val = v.GetValue()?.ToString() ?? ""; } catch { val = ""; }
                    if (val.Length > 120) val = val[..120] + " …";
                    bool sens = SensitiveNames.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase));
                    string group = name.StartsWith("GPS", StringComparison.OrdinalIgnoreCase) ? "Standort (GPS)" : "EXIF";
                    list.Add(new MetaEntry(group, name, val, sens));
                }
            }

            var iptc = img.GetIptcProfile();
            if (iptc != null)
                foreach (var v in iptc.Values)
                    list.Add(new MetaEntry("IPTC", v.Tag.ToString(), v.Value ?? "", true));

            if (img.GetXmpProfile() != null) list.Add(new MetaEntry("XMP", "XMP-Metadaten vorhanden", "", true));
            if (img.GetColorProfile() is { } icc) list.Add(new MetaEntry("Farbprofil", "ICC-Profil", icc.Description ?? "", false));
        }
        catch { }

        // Kommentare/Vorschaubilder in JPEG
        try
        {
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            if (ext is "jpg" or "jpeg" or "jpe" or "jfif")
            {
                foreach (var (marker, len) in ListJpegSegments(path))
                {
                    if (marker == 0xFE) list.Add(new MetaEntry("Kommentar", "JPEG-Kommentar", $"{len} Bytes", true));
                    else if (marker == 0xED) list.Add(new MetaEntry("IPTC", "Photoshop/IPTC-Block", $"{len} Bytes", true));
                }
            }
        }
        catch { }
        return list;
    }

    // ---------------------------------------------------------------- Entfernen
    /// <returns>Pfad der geschriebenen Datei.</returns>
    public static async Task<string> StripAsync(string path, StripOptions opt)
    {
        return await Task.Run(() =>
        {
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            var dir = Path.GetDirectoryName(path)!;
            var tmp = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".lvtmp");   // kein Bildformat: bleibt nach einem Absturz unsichtbar

            try
            {
                bool lossless = opt.Mode == StripMode.All && ext is "jpg" or "jpeg" or "jpe" or "jfif" or "png";
                if (lossless)
                {
                    var bytes = File.ReadAllBytes(path);
                    byte[] result = ext == "png" ? StripPng(bytes, opt.KeepColorProfile) : StripJpeg(bytes, opt.KeepColorProfile, opt.KeepOrientation);
                    File.WriteAllBytes(tmp, result);
                }
                else
                {
                    StripWithMagick(path, tmp, opt, ext);
                }

                string target;
                if (opt.Overwrite)
                {
                    target = path;
                    FileSwap.Replace(tmp, path);
                }
                else
                {
                    target = Path.Combine(dir, Path.GetFileNameWithoutExtension(path) + "_bereinigt" + Path.GetExtension(path));
                    int i = 2;
                    while (File.Exists(target))
                        target = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(path)}_bereinigt ({i++}){Path.GetExtension(path)}");
                    File.Move(tmp, target);
                }
                return target;
            }
            finally
            {
                if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
            }
        });
    }

    // ---------------------------------------------------------------- Magick
    private static void StripWithMagick(string src, string dest, StripOptions opt, string ext)
    {
        var settings = MagickSafety.Settings(src);

        if (ext == "gif" || (ext == "webp" && ImageLoader.IsAnimatedWebp(src)) || ext is "tif" or "tiff")
        {
            // Animationen und mehrseitige TIFFs: jede Seite bzw. jedes Bild bearbeiten
            using var coll = new IM.MagickImageCollection(src, settings);
            if (coll.Count == 0) throw new InvalidDataException(Loc.T("Keine Bilddaten."));
            var cfmt = coll[0].Format;
            foreach (var f in coll)
            {
                if (ext is "tif" or "tiff") StripFrame(f, opt);
                else f.Strip();
            }
            coll.Write(dest, cfmt);
            return;
        }

        using var img = new IM.MagickImage(src, settings);
        var fmt = img.Format;
        StripFrame(img, opt);
        img.Write(dest, fmt);
    }

    private static void StripFrame(IM.IMagickImage<ushort> img, StripOptions opt)
    {
        IM.IColorProfile? icc = opt.KeepColorProfile ? img.GetColorProfile() : null;

        if (opt.Mode == StripMode.All)
        {
            if (opt.KeepOrientation) img.AutoOrient();   // Pixel drehen, damit das Bild ohne EXIF richtig steht
            img.Strip();
            if (icc != null) img.SetProfile(icc);
        }
        else
        {
            var exif = img.GetExifProfile();
            if (exif != null)
            {
                var remove = exif.Values.Select(v => v.Tag).Where(t =>
                {
                    var n = t.ToString();
                    return SensitiveNames.Any(s => n.StartsWith(s, StringComparison.OrdinalIgnoreCase)) && !n.StartsWith("Orientation");
                }).ToList();
                foreach (var tag in remove) exif.RemoveValue(tag);
                if (!opt.KeepOrientation) exif.RemoveValue(IM.ExifTag.Orientation);
                img.SetProfile(exif);
            }
            if (img.GetIptcProfile() != null) img.RemoveProfile("iptc");
            if (img.GetXmpProfile() != null) img.RemoveProfile("xmp");
            img.Comment = null;
        }
    }

    // ---------------------------------------------------------------- JPEG (verlustfrei)
    private static IEnumerable<(int marker, int length)> ListJpegSegments(string path)
    {
        var b = File.ReadAllBytes(path);
        int p = 2;
        while (p + 4 <= b.Length && b[p] == 0xFF)
        {
            int m = b[p + 1];
            if (m == 0xDA || m == 0xD9) yield break;
            int len = (b[p + 2] << 8) | b[p + 3];
            yield return (m, len);
            p += 2 + len;
        }
    }

    public static byte[] StripJpeg(byte[] src, bool keepIcc, bool keepOrientation)
    {
        if (src.Length < 4 || src[0] != 0xFF || src[1] != 0xD8) throw new InvalidDataException("Keine gültige JPEG-Datei.");

        int orientation = 1;
        using var ms = new MemoryStream(src.Length);
        ms.WriteByte(0xFF); ms.WriteByte(0xD8);

        int p = 2;
        bool exifInserted = false;
        void InsertExif()
        {
            if (exifInserted) return;
            exifInserted = true;
            if (keepOrientation && orientation > 1)
            {
                var exif = BuildOrientationExif(orientation);
                ms.WriteByte(0xFF); ms.WriteByte(0xE1);
                int len = exif.Length + 2;
                ms.WriteByte((byte)(len >> 8)); ms.WriteByte((byte)len);
                ms.Write(exif, 0, exif.Length);
            }
        }

        // Orientation zuerst aus dem Original lesen
        int q = 2;
        while (q + 4 <= src.Length && src[q] == 0xFF && src[q + 1] != 0xDA)
        {
            int m = src[q + 1], len = (src[q + 2] << 8) | src[q + 3];
            if (len < 2 || q + 2 + len > src.Length) throw new InvalidDataException("Beschädigte JPEG-Datei.");
            if (m == 0xE1 && len > 14 && src[q + 4] == 'E' && src[q + 5] == 'x' && src[q + 6] == 'i' && src[q + 7] == 'f')
                orientation = ReadExifOrientation(src, q + 10, len - 8);
            q += 2 + len;
        }

        while (p + 4 <= src.Length && src[p] == 0xFF)
        {
            int marker = src[p + 1];
            if (marker == 0xDA) break;   // Scan-Daten beginnen
            int len = (src[p + 2] << 8) | src[p + 3];
            if (len < 2 || p + 2 + len > src.Length) throw new InvalidDataException("Beschädigte JPEG-Datei.");

            bool keep = marker switch
            {
                0xE0 => true,                                           // JFIF
                0xEE => true,                                           // Adobe (Farbtransformation)
                0xE2 => keepIcc && IsIcc(src, p + 4, len - 2),          // ICC-Profil (MPF u. a. verwerfen)
                >= 0xE1 and <= 0xEF => false,                           // EXIF, XMP, IPTC, sonstige APPn
                0xFE => false,                                          // Kommentar
                _ => true                                               // Tabellen, SOFn usw.
            };

            if (marker != 0xE0) InsertExif();   // minimales EXIF direkt nach JFIF
            if (keep) ms.Write(src, p, 2 + len);
            p += 2 + len;
        }
        InsertExif();

        // Scan-Daten bis EOI kopieren – Anhänge nach dem EOI (Vorschaubilder, MPF) werden verworfen
        int end = FindEoi(src, p);
        ms.Write(src, p, end - p);
        return ms.ToArray();
    }

    private static bool IsIcc(byte[] b, int off, int len) =>
        len >= 12 && System.Text.Encoding.ASCII.GetString(b, off, 11) == "ICC_PROFILE";

    private static int FindEoi(byte[] b, int sosPos)
    {
        int p = sosPos;
        while (p + 4 <= b.Length)
        {
            if (b[p] != 0xFF) { p++; continue; }
            int m = b[p + 1];
            if (m == 0x00 || m == 0xFF || (m >= 0xD0 && m <= 0xD7)) { p += 2; continue; }
            if (m == 0xD9) return p + 2;
            if (m == 0xDA || (m >= 0xC0 && m <= 0xFE))
            {
                int len = (b[p + 2] << 8) | b[p + 3];
                p += 2 + len;
                continue;
            }
            p += 2;
        }
        return b.Length;
    }

    private static int ReadExifOrientation(byte[] b, int tiffStart, int length)
    {
        try
        {
            if (tiffStart + 8 > b.Length) return 1;
            bool le = b[tiffStart] == 'I';
            ushort U16(int o) => le ? (ushort)(b[o] | (b[o + 1] << 8)) : (ushort)((b[o] << 8) | b[o + 1]);
            uint U32(int o) => le
                ? (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24))
                : (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
            int ifd = tiffStart + (int)U32(tiffStart + 4);
            int count = U16(ifd);
            for (int i = 0; i < count; i++)
            {
                int e = ifd + 2 + i * 12;
                if (e + 12 > b.Length) break;
                if (U16(e) == 0x0112) { int v = U16(e + 8); return v is >= 1 and <= 8 ? v : 1; }
            }
        }
        catch { }
        return 1;
    }

    /// <summary>Minimaler EXIF-Block (APP1-Inhalt ohne Marker/Länge), der nur das Orientation-Tag enthält.</summary>
    private static byte[] BuildOrientationExif(int orientation)
    {
        var d = new List<byte>();
        d.AddRange(System.Text.Encoding.ASCII.GetBytes("Exif\0\0"));
        d.AddRange(new byte[] { (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08 });   // TIFF-Header, IFD0 bei Offset 8
        d.AddRange(new byte[] { 0x00, 0x01 });                                                // 1 Eintrag
        d.AddRange(new byte[] { 0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00 });
        d.AddRange(new byte[] { 0x00, 0x00, 0x00, 0x00 });                                    // kein weiterer IFD
        return d.ToArray();
    }

    // ---------------------------------------------------------------- PNG (verlustfrei)
    public static byte[] StripPng(byte[] src, bool keepIcc)
    {
        var sig = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (src.Length < 8 || !src.AsSpan(0, 8).SequenceEqual(sig)) throw new InvalidDataException("Keine gültige PNG-Datei.");

        using var ms = new MemoryStream(src.Length);
        ms.Write(src, 0, 8);
        int p = 8;
        while (p + 12 <= src.Length)
        {
            int len = (src[p] << 24) | (src[p + 1] << 16) | (src[p + 2] << 8) | src[p + 3];
            if (len < 0 || p + 12L + len > src.Length) break;
            var type = System.Text.Encoding.ASCII.GetString(src, p + 4, 4);
            bool drop = type is "tEXt" or "zTXt" or "iTXt" or "eXIf" or "tIME" or "dSIG" or "tXMP"
                        || (type == "iCCP" && !keepIcc);
            if (!drop) ms.Write(src, p, 12 + len);
            p += 12 + len;
            if (type == "IEND") break;
        }
        return ms.ToArray();
    }
}
