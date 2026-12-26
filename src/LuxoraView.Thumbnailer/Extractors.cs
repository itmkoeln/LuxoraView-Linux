using System.Globalization;
using System.Text;
using ImageMagick;

namespace LuxoraView.Thumbnailer;

/// <summary>
/// Eingebettete Vorschauen für PSD/PSB, Affinity (PNG/JPEG), Kamera-RAW (größtes JPEG) und EPS (TIFF/EPSI).
/// Plattformunabhängiger Port aus LuxoraView.Thumbs ohne Windows-COM/WPF.
/// </summary>
internal static class Extractors
{
    private static readonly byte[] PngSig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSig = [0xFF, 0xD8, 0xFF];

    public static MagickImage? Extract(Stream s, string ext, int size)
    {
        ext = ext.TrimStart('.').ToLowerInvariant();
        try
        {
            return ext switch
            {
                "psd" or "psb" => PsdReader.Decode(s, size),
                "afphoto" or "af" or "afdesign" or "afpub" or "ao" => Affinity(ReadAll(s, 48 << 20)),
                "eps" or "epsi" => Eps(s),
                _ => BestJpeg(ReadAll(s, 256 << 20))   // Kamera-RAW
            };
        }
        catch
        {
            return null;
        }
    }

    private static byte[] ReadAll(Stream s, int max)
    {
        s.Position = 0;
        int len = (int)Math.Min(s.Length, max);
        var b = new byte[len];
        int r = 0;
        while (r < len)
        {
            int n = s.Read(b, r, len - r);
            if (n <= 0) break;
            r += n;
        }
        return b;
    }

    private static MagickImage? Affinity(byte[] buf)
    {
        int bestOff = -1, bestLen = 0;
        long bestArea = 0, pos = 0;
        while (pos < buf.Length - 8)
        {
            int idx = buf.AsSpan((int)pos).IndexOf(PngSig);
            if (idx < 0) break;
            int o = (int)pos + idx;
            int end = WalkPng(buf, o, out int w, out int h);
            if (end > o && w > 0 && h > 0)
            {
                if ((long)w * h > bestArea)
                {
                    bestArea = (long)w * h;
                    bestOff = o;
                    bestLen = end - o;
                }
                pos = end;
            }
            else
            {
                pos = o + 8;
            }
        }
        if (bestOff >= 0)
        {
            using var ms = new MemoryStream(buf, bestOff, bestLen, writable: false);
            return new MagickImage(ms, MagickFormat.Png);
        }
        return BestJpeg(buf);
    }

    private static MagickImage? BestJpeg(byte[] buf)
    {
        int bestOff = -1;
        long bestArea = 0, pos = 0;
        while (pos < buf.Length - 4)
        {
            int idx = buf.AsSpan((int)pos).IndexOf(JpegSig);
            if (idx < 0) break;
            int o = (int)pos + idx;
            if (JpegSize(buf, o, out int w, out int h) && (long)w * h > bestArea)
            {
                bestArea = (long)w * h;
                bestOff = o;
            }
            pos = o + 3;
        }
        if (bestOff < 0 || bestArea < 64 * 64) return null;

        using var ms = new MemoryStream(buf, bestOff, buf.Length - bestOff, writable: false);
        var img = new MagickImage(ms, MagickFormat.Jpeg);

        // Falls das eingebettete JPEG selbst keine EXIF-Orientierung trägt, aus dem RAW-TIFF-Header übernehmen
        if (img.Orientation is OrientationType.Undefined or OrientationType.TopLeft)
        {
            int ori = Orientation(buf);
            if (ori is >= 2 and <= 8)
                img.Orientation = (OrientationType)ori;
        }

        return img;
    }

    private static MagickImage? Eps(Stream s)
    {
        s.Position = 0;
        var head = new byte[30];
        int n = s.Read(head, 0, 30);
        // Binärer DOS-EPS-Header mit eingebetteter TIFF-Vorschau
        if (n >= 30 && head[0] == 0xC5 && head[1] == 0xD0 && head[2] == 0xD3 && head[3] == 0xC6)
        {
            uint off = BitConverter.ToUInt32(head, 20);
            uint len = BitConverter.ToUInt32(head, 24);
            if (off > 0 && len > 0 && off + (long)len <= s.Length)
            {
                var b = new byte[len];
                s.Position = off;
                int r = 0;
                while (r < b.Length)
                {
                    int k = s.Read(b, r, b.Length - r);
                    if (k <= 0) break;
                    r += k;
                }
                return new MagickImage(b, MagickFormat.Tiff);
            }
        }

        // ASCII-EPSI-Vorschau (%%BeginPreview: <w> <h> <depth> <lines>)
        var text = ReadAll(s, 6 << 20);
        var str = Encoding.Latin1.GetString(text);
        int bp = str.IndexOf("%%BeginPreview:", StringComparison.Ordinal);
        if (bp < 0) return null;
        int eol = str.IndexOfAny(['\r', '\n'], bp);
        if (eol < 0) return null;

        var p = str.Substring(bp + 15, eol - bp - 15).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 3) return null;
        if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) ||
            !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) ||
            !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int depth))
            return null;

        int ep = str.IndexOf("%%EndPreview", eol, StringComparison.Ordinal);
        if (ep < 0 || w <= 0 || h <= 0 || depth is not (1 or 2 or 4 or 8)) return null;

        var hex = new StringBuilder();
        foreach (var line in str.Substring(eol, ep - eol).Split(['\n', '\r']))
        {
            var t = line.TrimStart();
            if (!t.StartsWith('%')) continue;
            foreach (char c in t.AsSpan(1))
                if (Uri.IsHexDigit(c)) hex.Append(c);
        }

        int rb = (w * depth + 7) / 8;
        if (hex.Length < rb * h * 2) return null;

        var hs = hex.ToString();
        var raw = new byte[rb * h];
        for (int i = 0; i < raw.Length; i++)
            raw[i] = Convert.ToByte(hs.Substring(i * 2, 2), 16);

        var rgb = new byte[w * h * 3];
        int maxVal = (1 << depth) - 1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int bit = x * depth;
                int v = (raw[y * rb + bit / 8] >> (8 - depth - (bit % 8))) & maxVal;
                byte g = (byte)(v * 255 / maxVal);
                int dst = (y * w + x) * 3;
                rgb[dst] = g;
                rgb[dst + 1] = g;
                rgb[dst + 2] = g;
            }
        }

        var settings = new PixelReadSettings((uint)w, (uint)h, StorageType.Char, PixelMapping.RGB);
        return new MagickImage(rgb, settings);
    }

    private static int WalkPng(byte[] b, int start, out int w, out int h)
    {
        w = h = 0;
        int p = start + 8;
        bool first = true;
        while (p + 12 <= b.Length)
        {
            int len = (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
            if (len < 0 || p + 12L + len > b.Length) return -1;
            if (first)
            {
                if (!(b[p + 4] == 'I' && b[p + 5] == 'H' && b[p + 6] == 'D' && b[p + 7] == 'R')) return -1;
                w = (b[p + 8] << 24) | (b[p + 9] << 16) | (b[p + 10] << 8) | b[p + 11];
                h = (b[p + 12] << 24) | (b[p + 13] << 16) | (b[p + 14] << 8) | b[p + 15];
                first = false;
            }
            bool iend = b[p + 4] == 'I' && b[p + 5] == 'E' && b[p + 6] == 'N' && b[p + 7] == 'D';
            p += 12 + len;
            if (iend) return p;
        }
        return -1;
    }

    private static bool JpegSize(byte[] b, int start, out int w, out int h)
    {
        w = h = 0;
        int p = start + 2;
        while (p + 4 < b.Length)
        {
            if (b[p] != 0xFF) return false;
            int m = b[p + 1];
            if (m == 0xFF) { p++; continue; }
            if (m == 0xD8 || (m >= 0xD0 && m <= 0xD7) || m == 0x01) { p += 2; continue; }
            int len = (b[p + 2] << 8) | b[p + 3];
            if (m >= 0xC0 && m <= 0xCF && m != 0xC4 && m != 0xC8 && m != 0xCC)
            {
                if (p + 9 >= b.Length) return false;
                h = (b[p + 5] << 8) | b[p + 6];
                w = (b[p + 7] << 8) | b[p + 8];
                return w > 0 && h > 0;
            }
            if (m == 0xDA) return false;
            p += 2 + len;
        }
        return false;
    }

    private static int Orientation(byte[] b)
    {
        try
        {
            if (b.Length < 16) return 1;
            bool le = b[0] == 'I' && b[1] == 'I';
            if (!le && !(b[0] == 'M' && b[1] == 'M')) return 1;
            ushort U16(int o) => le ? (ushort)(b[o] | (b[o + 1] << 8)) : (ushort)((b[o] << 8) | b[o + 1]);
            uint U32(int o) => le
                ? (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24))
                : (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);

            long ifd = U32(4);
            if (ifd < 8 || ifd + 2 > b.Length) return 1;
            int c = U16((int)ifd);
            for (int i = 0; i < c; i++)
            {
                int e = (int)ifd + 2 + i * 12;
                if (e + 12 > b.Length) break;
                if (U16(e) == 0x0112)
                {
                    int v = U16(e + 8);
                    return v is >= 1 and <= 8 ? v : 1;
                }
            }
        }
        catch
        {
        }
        return 1;
    }
}
