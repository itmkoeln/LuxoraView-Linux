using System.IO;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Liest eingebettete Vorschaubilder aus RAW-Dateien (größtes eingebettetes JPEG) und
/// Affinity-Dokumenten (eingebettetes PNG/JPEG).
/// </summary>
internal static class EmbeddedPreview
{
    private static readonly byte[] PngSig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpegSig = { 0xFF, 0xD8, 0xFF };

    // ---------------- Affinity ----------------
    public static bool TryAffinity(string path, LoadedImage r)
    {
        byte[] buf;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int len = (int)Math.Min(fs.Length, 48L * 1024 * 1024);
            buf = new byte[len];
            int read = 0;
            while (read < len) { int n = fs.Read(buf, read, len - read); if (n <= 0) break; read += n; }
        }
        catch { return false; }

        // 1) größtes PNG
        int bestOff = -1, bestLen = 0; long bestArea = 0;
        int pos = 0;
        while (pos < buf.Length - 8)
        {
            int idx = buf.AsSpan(pos).IndexOf(PngSig);
            if (idx < 0) break;
            int o = pos + idx;
            int end = WalkPng(buf, o, out int w, out int h);
            if (end > o && w > 0 && h > 0)
            {
                long area = (long)w * h;
                if (area > bestArea) { bestArea = area; bestOff = o; bestLen = end - o; }
                pos = end;
            }
            else pos = o + 8;
        }

        if (bestOff >= 0)
        {
            try
            {
                var dec = new PngBitmapDecoder(new MemoryStream(buf, bestOff, bestLen), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var f = dec.Frames[0]; f.Freeze();
                Fill(r, f, Loc.T("Eingebettetes Vorschaubild des Affinity-Dokuments (nicht das volle Dokument)."));
                return true;
            }
            catch { }
        }

        // 2) JPEG-Fallback
        return TryBestJpeg(buf, r, Loc.T("Eingebettetes Vorschaubild des Affinity-Dokuments (nicht das volle Dokument)."));
    }

    // ---------------- RAW ----------------
    public static bool TryRaw(string path, LoadedImage r)
    {
        byte[] buf;
        try { buf = File.ReadAllBytes(path); }
        catch { return false; }
        int containerOri = TiffOrientation(buf);
        return TryBestJpeg(buf, r, Loc.T("RAW: eingebettete Vorschau (JPEG) wird angezeigt – kein Windows-RAW-Codec gefunden."), containerOri);
    }

    private static bool TryBestJpeg(byte[] buf, LoadedImage r, string note, int containerOrientation = 1)
    {
        int bestOff = -1; long bestArea = 0;
        int pos = 0;
        while (pos < buf.Length - 4)
        {
            int idx = buf.AsSpan(pos).IndexOf(JpegSig);
            if (idx < 0) break;
            int o = pos + idx;
            if (JpegSize(buf, o, out int w, out int h))
            {
                long area = (long)w * h;
                if (area > bestArea) { bestArea = area; bestOff = o; }
            }
            pos = o + 3;
        }
        if (bestOff < 0 || bestArea < 64 * 64) return false;

        try
        {
            var dec = BitmapDecoder.Create(new MemoryStream(buf, bestOff, buf.Length - bestOff, false),
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource f = dec.Frames[0];
            int ori = ImageLoader.ReadOrientation(dec.Frames[0]);
            if (ori <= 1) ori = containerOrientation;
            f = ImageOps.ApplyOrientation(f, ori);
            f.Freeze();
            Fill(r, f, note);
            return true;
        }
        catch { return false; }
    }

    internal static void Fill(LoadedImage r, BitmapSource f, string note)
    {
        r.Frames.Clear();
        r.Frames.Add(f);
        r.PixelWidth = f.PixelWidth;
        r.PixelHeight = f.PixelHeight;
        r.BitsPerChannel = ImageOps.ChannelBits(f.Format);
        r.BitsPerPixel = f.Format.BitsPerPixel;
        r.ColorMode = ImageOps.ColorModeOf(f.Format);
        r.IsPreviewOnly = true;
        r.Note = note;
    }


    // ---------------- EPS ----------------
    /// <summary>EPS ohne Ghostscript: TIFF-Vorschau (DOS-EPS-Binärheader) oder EPSI-Vorschau (%%BeginPreview) auslesen.</summary>
    public static bool TryEps(string path, LoadedImage r)
    {
        const string note = "EPS: eingebettetes Vorschaubild (Ghostscript nicht gefunden – für die volle Auflösung Ghostscript installieren).";
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[30];
            int n = fs.Read(head, 0, 30);
            if (n >= 30 && head[0] == 0xC5 && head[1] == 0xD0 && head[2] == 0xD3 && head[3] == 0xC6)
            {
                uint tiffOff = BitConverter.ToUInt32(head, 20), tiffLen = BitConverter.ToUInt32(head, 24);
                if (tiffOff > 0 && tiffLen > 0 && tiffOff + (long)tiffLen <= fs.Length)
                {
                    var buf = new byte[tiffLen];
                    fs.Position = tiffOff;
                    int read = 0;
                    while (read < buf.Length) { int k = fs.Read(buf, read, buf.Length - read); if (k <= 0) break; read += k; }
                    var dec = new TiffBitmapDecoder(new MemoryStream(buf), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    BitmapSource f = dec.Frames[0];
                    f.Freeze();
                    Fill(r, f, note);
                    return true;
                }
            }

            // EPSI: ASCII-Vorschau in den ersten MB
            fs.Position = 0;
            var text = new byte[(int)Math.Min(fs.Length, 6L * 1024 * 1024)];
            int got = 0;
            while (got < text.Length) { int k = fs.Read(text, got, text.Length - got); if (k <= 0) break; got += k; }
            var str = System.Text.Encoding.Latin1.GetString(text, 0, got);
            int bp = str.IndexOf("%%BeginPreview:", StringComparison.Ordinal);
            if (bp < 0) return false;
            int eol = str.IndexOfAny(new[] { '\r', '\n' }, bp);
            var parts = str.Substring(bp + 15, eol - bp - 15).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;
            int w = int.Parse(parts[0]), h = int.Parse(parts[1]), depth = int.Parse(parts[2]);
            int ep = str.IndexOf("%%EndPreview", eol, StringComparison.Ordinal);
            if (ep < 0 || w <= 0 || h <= 0 || depth is not (1 or 2 or 4 or 8)) return false;

            var hex = new System.Text.StringBuilder();
            foreach (var line in str.Substring(eol, ep - eol).Split('\n', '\r'))
            {
                var t = line.TrimStart();
                if (!t.StartsWith('%')) continue;
                foreach (char c in t.AsSpan(1)) if (Uri.IsHexDigit(c)) hex.Append(c);
            }
            int rowBytes = (w * depth + 7) / 8;
            if (hex.Length < rowBytes * h * 2) return false;
            var raw = new byte[rowBytes * h];
            for (int i = 0; i < raw.Length; i++) raw[i] = Convert.ToByte(hex.ToString(i * 2, 2), 16);

            var gray = new byte[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int bit = x * depth;
                    int v = (raw[y * rowBytes + bit / 8] >> (8 - depth - (bit % 8))) & ((1 << depth) - 1);
                    gray[y * w + x] = (byte)(v * 255 / ((1 << depth) - 1));
                }
            var bmp = BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, gray, w);
            bmp.Freeze();
            Fill(r, bmp, note);
            return true;
        }
        catch { return false; }
    }

    // ---------------- Hilfen ----------------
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
            int marker = b[p + 1];
            if (marker == 0xFF) { p++; continue; }
            if (marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7) || marker == 0x01) { p += 2; continue; }
            int len = (b[p + 2] << 8) | b[p + 3];
            if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
            {
                if (p + 9 >= b.Length) return false;
                h = (b[p + 5] << 8) | b[p + 6];
                w = (b[p + 7] << 8) | b[p + 8];
                return w > 0 && h > 0;
            }
            if (marker == 0xDA) return false;
            p += 2 + len;
        }
        return false;
    }

    /// <summary>Liest das Orientation-Tag (0x112) aus IFD0 eines TIFF-basierten Containers (die meisten RAW-Formate).</summary>
    public static int TiffOrientation(byte[] b)
    {
        try
        {
            if (b.Length < 16) return 1;
            bool le;
            if (b[0] == 'I' && b[1] == 'I') le = true;
            else if (b[0] == 'M' && b[1] == 'M') le = false;
            else return 1;

            ushort U16(int o) => le ? (ushort)(b[o] | (b[o + 1] << 8)) : (ushort)((b[o] << 8) | b[o + 1]);
            uint U32(int o) => le
                ? (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24))
                : (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);

            long ifd = U32(4);
            if (ifd < 8 || ifd + 2 > b.Length) return 1;
            int count = U16((int)ifd);
            for (int i = 0; i < count; i++)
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
        catch { }
        return 1;
    }
}
