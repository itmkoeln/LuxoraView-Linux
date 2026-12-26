using System;
using System.IO;
using System.Linq;
using System.Windows.Media.Imaging;

namespace LuxoraView.Thumbs;

/// <summary>Eingebettete Vorschauen für Affinity (PNG), RAW (größtes JPEG), EPS (TIFF/EPSI) und PSD.</summary>
internal static class Extractors
{
    private static readonly byte[] PngSig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpegSig = { 0xFF, 0xD8, 0xFF };

    public static BitmapSource? Extract(Stream s, string ext, int size)
    {
        ext = ext.TrimStart('.').ToLowerInvariant();
        try
        {
            switch (ext)
            {
                case "psd": case "psb": return PsdReader.Decode(s, size);
                case "afphoto": case "af": case "afdesign": case "afpub": case "ao": return Affinity(ReadAll(s, 48 << 20));
                case "eps": return Eps(s);
                default: return BestJpeg(ReadAll(s, 256 << 20));   // RAW
            }
        }
        catch { return null; }
    }

    private static byte[] ReadAll(Stream s, int max)
    {
        s.Position = 0;
        int len = (int)Math.Min(s.Length, max);
        var b = new byte[len]; int r = 0;
        while (r < len) { int n = s.Read(b, r, len - r); if (n <= 0) break; r += n; }
        return b;
    }

    private static BitmapSource? Affinity(byte[] buf)
    {
        int bestOff = -1, bestLen = 0; long bestArea = 0, pos = 0;
        while (pos < buf.Length - 8)
        {
            int idx = buf.AsSpan((int)pos).IndexOf(PngSig);
            if (idx < 0) break;
            int o = (int)pos + idx;
            int end = WalkPng(buf, o, out int w, out int h);
            if (end > o && w > 0 && h > 0)
            {
                if ((long)w * h > bestArea) { bestArea = (long)w * h; bestOff = o; bestLen = end - o; }
                pos = end;
            }
            else pos = o + 8;
        }
        if (bestOff >= 0)
        {
            var d = new PngBitmapDecoder(new MemoryStream(buf, bestOff, bestLen), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return d.Frames[0];
        }
        return BestJpeg(buf);
    }

    private static BitmapSource? BestJpeg(byte[] buf)
    {
        int bestOff = -1; long bestArea = 0, pos = 0;
        while (pos < buf.Length - 4)
        {
            int idx = buf.AsSpan((int)pos).IndexOf(JpegSig);
            if (idx < 0) break;
            int o = (int)pos + idx;
            if (JpegSize(buf, o, out int w, out int h) && (long)w * h > bestArea) { bestArea = (long)w * h; bestOff = o; }
            pos = o + 3;
        }
        if (bestOff < 0 || bestArea < 64 * 64) return null;
        var dec = BitmapDecoder.Create(new MemoryStream(buf, bestOff, buf.Length - bestOff, false), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource f = dec.Frames[0];
        int ori = Orientation(buf);
        if (ori > 1) f = Rotate(f, ori);
        return f;
    }

    private static BitmapSource Rotate(BitmapSource f, int ori)
    {
        // 3=180°, 6=90° cw, 8=270° cw; Spiegelungen (2,4,5,7) werden für Thumbnails vereinfacht über Skalierung behandelt
        double angle = ori switch { 3 or 4 => 180, 6 or 5 => 90, 8 or 7 => 270, _ => 0 };
        var t = new TransformedBitmap();
        t.BeginInit(); t.Source = f;
        var g = new System.Windows.Media.TransformGroup();
        g.Children.Add(new System.Windows.Media.RotateTransform(angle));
        if (ori is 2 or 4 or 5 or 7) g.Children.Add(new System.Windows.Media.ScaleTransform(-1, 1));
        t.Transform = g; t.EndInit(); t.Freeze();
        return t;
    }

    private static BitmapSource? Eps(Stream s)
    {
        s.Position = 0;
        var head = new byte[30];
        int n = s.Read(head, 0, 30);
        if (n >= 30 && head[0] == 0xC5 && head[1] == 0xD0 && head[2] == 0xD3 && head[3] == 0xC6)
        {
            uint off = BitConverter.ToUInt32(head, 20), len = BitConverter.ToUInt32(head, 24);
            if (off > 0 && len > 0 && off + (long)len <= s.Length)
            {
                var b = new byte[len]; s.Position = off; int r = 0;
                while (r < b.Length) { int k = s.Read(b, r, b.Length - r); if (k <= 0) break; r += k; }
                return new TiffBitmapDecoder(new MemoryStream(b), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            }
        }
        var text = ReadAll(s, 6 << 20);
        var str = System.Text.Encoding.Latin1.GetString(text);
        int bp = str.IndexOf("%%BeginPreview:", StringComparison.Ordinal);
        if (bp < 0) return null;
        int eol = str.IndexOfAny(new[] { '\r', '\n' }, bp);
        var p = str.Substring(bp + 15, eol - bp - 15).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 3) return null;
        int w = int.Parse(p[0]), h = int.Parse(p[1]), depth = int.Parse(p[2]);
        int ep = str.IndexOf("%%EndPreview", eol, StringComparison.Ordinal);
        if (ep < 0 || w <= 0 || h <= 0 || depth is not (1 or 2 or 4 or 8)) return null;
        var hex = new System.Text.StringBuilder();
        foreach (var line in str.Substring(eol, ep - eol).Split('\n', '\r'))
        {
            var t = line.TrimStart();
            if (!t.StartsWith('%')) continue;
            foreach (char c in t.AsSpan(1)) if (Uri.IsHexDigit(c)) hex.Append(c);
        }
        int rb = (w * depth + 7) / 8;
        if (hex.Length < rb * h * 2) return null;
        var hs = hex.ToString();
        var raw = new byte[rb * h];
        for (int i = 0; i < raw.Length; i++) raw[i] = Convert.ToByte(hs.Substring(i * 2, 2), 16);
        var gray = new byte[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int bit = x * depth;
                int v = (raw[y * rb + bit / 8] >> (8 - depth - (bit % 8))) & ((1 << depth) - 1);
                gray[y * w + x] = (byte)(v * 255 / ((1 << depth) - 1));
            }
        return BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, gray, w);
    }

    private static int WalkPng(byte[] b, int start, out int w, out int h)
    {
        w = h = 0; int p = start + 8; bool first = true;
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
        w = h = 0; int p = start + 2;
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
                h = (b[p + 5] << 8) | b[p + 6]; w = (b[p + 7] << 8) | b[p + 8];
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
            uint U32(int o) => le ? (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)) : (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
            long ifd = U32(4);
            if (ifd < 8 || ifd + 2 > b.Length) return 1;
            int c = U16((int)ifd);
            for (int i = 0; i < c; i++)
            {
                int e = (int)ifd + 2 + i * 12;
                if (e + 12 > b.Length) break;
                if (U16(e) == 0x0112) { int v = U16(e + 8); return v is >= 1 and <= 8 ? v : 1; }
            }
        }
        catch { }
        return 1;
    }
}
