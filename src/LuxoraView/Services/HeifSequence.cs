using System.IO;
using System.Text;

namespace LuxoraView.Services;

/// <summary>
/// Erkennt animierte HEIC/HEIF-Dateien (ISO-BMFF-Bildsequenzen, Marken „msf1“/„hevc“) und liest die
/// Anzeigedauer jedes Bildes aus der Sample-Tabelle (stts) des Bild-Tracks. Die Bilder selbst dekodiert ImageMagick.
/// </summary>
internal static class HeifSequence
{
    private const int MaxMoovBytes = 64 << 20;
    private const int MaxSamples = 20000;

    /// <summary>Gibt die Dauer je Bild zurück, wenn die Datei eine Bildsequenz mit mindestens 2 Bildern ist, sonst null.</summary>
    public static List<TimeSpan>? TryReadDelays(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bool sequenceBrand = false;
            long pos = 0;
            for (int guard = 0; guard < 64 && pos + 8 <= fs.Length; guard++)
            {
                fs.Position = pos;
                var h = new byte[16];
                int n = fs.Read(h, 0, 16);
                if (n < 8) return null;
                long size = U32(h, 0);
                string type = Encoding.ASCII.GetString(h, 4, 4);
                int hdr = 8;
                if (size == 1) { if (n < 16) return null; size = (long)U64(h, 8); hdr = 16; }
                else if (size == 0) size = fs.Length - pos;
                if (size < hdr || pos + size > fs.Length + 1) return null;

                if (type == "ftyp")
                {
                    var body = new byte[Math.Min(size - hdr, 256)];
                    fs.Position = pos + hdr;
                    int r = fs.Read(body, 0, body.Length);
                    for (int i = 0; i + 4 <= r; i += 4)
                    {
                        if (i == 4) continue;                         // Minor-Version überspringen
                        var brand = Encoding.ASCII.GetString(body, i, 4);
                        if (brand is "msf1" or "hevc" or "hevx") sequenceBrand = true;
                    }
                    if (!sequenceBrand) return null;
                }
                else if (type == "moov")
                {
                    if (!sequenceBrand || size - hdr > MaxMoovBytes) return null;
                    var moov = new byte[size - hdr];
                    fs.Position = pos + hdr;
                    int read = 0;
                    while (read < moov.Length) { int k = fs.Read(moov, read, moov.Length - read); if (k <= 0) return null; read += k; }
                    return ParseMoov(moov);
                }
                pos += size;
            }
        }
        catch { }
        return null;
    }

    private static List<TimeSpan>? ParseMoov(byte[] b)
    {
        List<TimeSpan>? fallback = null;
        foreach (var trak in Children(b, 0, b.Length, "trak"))
        {
            var mdia = First(b, trak.start, trak.end, "mdia");
            if (mdia.start < 0) continue;
            var hdlr = First(b, mdia.start, mdia.end, "hdlr");
            var mdhd = First(b, mdia.start, mdia.end, "mdhd");
            var minf = First(b, mdia.start, mdia.end, "minf");
            if (hdlr.start < 0 || mdhd.start < 0 || minf.start < 0) continue;
            var stbl = First(b, minf.start, minf.end, "stbl");
            if (stbl.start < 0) continue;
            var stts = First(b, stbl.start, stbl.end, "stts");
            if (stts.start < 0 || hdlr.start + 12 > b.Length) continue;

            string handler = Encoding.ASCII.GetString(b, hdlr.start + 8, 4);
            if (handler is not ("pict" or "vide")) continue;

            int ver = b[mdhd.start];
            int tsOff = mdhd.start + (ver == 1 ? 20 : 12);
            if (tsOff + 4 > b.Length) continue;
            uint timescale = U32(b, tsOff);
            if (timescale == 0) continue;

            int count = (int)Math.Min(U32(b, stts.start + 4), 1_000_000u);
            var list = new List<TimeSpan>();
            for (int i = 0; i < count && list.Count < MaxSamples; i++)
            {
                int o = stts.start + 8 + i * 8;
                if (o + 8 > stts.end) break;
                uint samples = U32(b, o), delta = U32(b, o + 4);
                for (uint s = 0; s < samples && list.Count < MaxSamples; s++)
                    list.Add(TimeSpan.FromSeconds((double)delta / timescale));
            }
            if (list.Count < 2) continue;
            if (handler == "pict") return list;
            fallback ??= list;
        }
        return fallback;
    }

    private static IEnumerable<(int start, int end)> Children(byte[] b, int start, int end, string type)
    {
        int pos = start;
        while (pos + 8 <= end)
        {
            long size = U32(b, pos);
            int hdr = 8;
            if (size == 1) { if (pos + 16 > end) yield break; size = (long)U64(b, pos + 8); hdr = 16; }
            else if (size == 0) size = end - pos;
            if (size < hdr || pos + size > end) yield break;
            if (Encoding.ASCII.GetString(b, pos + 4, 4) == type) yield return (pos + hdr, (int)(pos + size));
            pos += (int)size;
        }
    }

    private static (int start, int end) First(byte[] b, int start, int end, string type)
    {
        foreach (var c in Children(b, start, end, type)) return c;
        return (-1, -1);
    }

    private static uint U32(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
    private static ulong U64(byte[] b, int o) => (ulong)U32(b, o) << 32 | U32(b, o + 4);
}
