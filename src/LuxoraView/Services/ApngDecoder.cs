using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Eigener APNG-Decoder (Animated PNG). WPF kennt nur das erste Bild; hier werden die Einzelbilder
/// gemäß fcTL (Dispose-/Blend-Operationen) auf eine Leinwand komponiert.
/// </summary>
internal static class ApngDecoder
{
    private static readonly byte[] Sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private sealed class Chunk
    {
        public string Type = "";
        public int DataOffset;
        public int Length;
    }

    private sealed class FrameInfo
    {
        public int W, H, X, Y;
        public int DelayNum, DelayDen;
        public int Dispose, Blend;
        public MemoryStream Data = new();
    }

    public static bool HasAnimationControl(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var sig = new byte[8];
            if (fs.Read(sig, 0, 8) != 8 || !sig.AsSpan().SequenceEqual(Sig)) return false;
            var hdr = new byte[8];
            while (fs.Read(hdr, 0, 8) == 8)
            {
                int len = ReadInt(hdr, 0);
                string type = System.Text.Encoding.ASCII.GetString(hdr, 4, 4);
                if (type == "acTL") return true;
                if (type == "IDAT" || type == "IEND") return false;
                fs.Seek(len + 4L, SeekOrigin.Current);
            }
        }
        catch { }
        return false;
    }

    public static bool TryDecode(string path, LoadedImage result, CancellationToken ct)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 8 || !data.AsSpan(0, 8).SequenceEqual(Sig)) return false;

            var chunks = new List<Chunk>();
            int p = 8;
            while (p + 12 <= data.Length)
            {
                int len = ReadInt(data, p);
                if (len < 0 || p + 12L + len > data.Length) break;
                chunks.Add(new Chunk { Type = System.Text.Encoding.ASCII.GetString(data, p + 4, 4), DataOffset = p + 8, Length = len });
                p += 12 + len;
            }

            var ihdr = chunks.FirstOrDefault(c => c.Type == "IHDR");
            if (ihdr == null) return false;
            int canvasW = ReadInt(data, ihdr.DataOffset);
            int canvasH = ReadInt(data, ihdr.DataOffset + 4);
            int bitDepth = data[ihdr.DataOffset + 8];
            int colorType = data[ihdr.DataOffset + 9];
            if (canvasW <= 0 || canvasH <= 0 || (long)canvasW * canvasH > 120_000_000L) return false;

            var actl = chunks.FirstOrDefault(c => c.Type == "acTL");
            if (actl == null) return false;
            int plays = ReadInt(data, actl.DataOffset + 4);

            // Chunks, die in jedes Einzelbild kopiert werden müssen
            var shared = new List<Chunk>();
            foreach (var c in chunks)
            {
                if (c.Type == "IDAT" || c.Type == "fcTL" || c.Type == "fdAT" || c.Type == "acTL") break;
                if (c.Type is "PLTE" or "tRNS" or "gAMA" or "cHRM" or "sRGB" or "iCCP" or "sBIT" or "pHYs")
                    shared.Add(c);
            }

            var frames = new List<FrameInfo>();
            FrameInfo? cur = null;
            foreach (var c in chunks)
            {
                if (c.Type == "fcTL")
                {
                    cur = new FrameInfo
                    {
                        W = ReadInt(data, c.DataOffset + 4),
                        H = ReadInt(data, c.DataOffset + 8),
                        X = ReadInt(data, c.DataOffset + 12),
                        Y = ReadInt(data, c.DataOffset + 16),
                        DelayNum = (data[c.DataOffset + 20] << 8) | data[c.DataOffset + 21],
                        DelayDen = (data[c.DataOffset + 22] << 8) | data[c.DataOffset + 23],
                        Dispose = data[c.DataOffset + 24],
                        Blend = data[c.DataOffset + 25]
                    };
                    frames.Add(cur);
                }
                else if (c.Type == "IDAT" && cur != null && frames.Count == 1)
                {
                    // IDAT gehört nur zum ersten Bild, wenn davor ein fcTL stand
                    cur.Data.Write(data, c.DataOffset, c.Length);
                }
                else if (c.Type == "fdAT" && cur != null && c.Length > 4)
                {
                    cur.Data.Write(data, c.DataOffset + 4, c.Length - 4);
                }
            }

            if (frames.Count < 2) return false;

            // Jedes Einzelbild wird als volle Leinwand gespeichert: Gesamtgröße wie bei den anderen animierten Formaten begrenzen
            int maxFrames = (int)Math.Clamp(ImageLoader.MaxAnimatedPixels / Math.Max(1L, (long)canvasW * canvasH), 2, 2000);
            var canvas = new byte[canvasW * canvasH * 4];   // BGRA, gerade (non-premultiplied)
            int stride = canvasW * 4;
            byte[]? backup = null;
            FrameInfo? prev = null;
            int totalFrames = 0;

            foreach (var f in frames)
            {
                ct.ThrowIfCancellationRequested();

                // Dispose des vorherigen Bildes
                if (prev != null)
                {
                    if (prev.Dispose == 1) ClearRect(canvas, stride, prev.X, prev.Y, prev.W, prev.H, canvasW, canvasH);
                    else if (prev.Dispose == 2 && backup != null) Array.Copy(backup, canvas, canvas.Length);
                }
                if (f.Dispose == 2) backup = (byte[])canvas.Clone();

                var png = BuildPng(data, ihdr, shared, f, bitDepth, colorType);
                var dec = new PngBitmapDecoder(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var fmt = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
                var px = new byte[f.W * f.H * 4];
                fmt.CopyPixels(px, f.W * 4, 0);

                Blend(canvas, stride, px, f, canvasW, canvasH);

                var snap = BitmapSource.Create(canvasW, canvasH, 96, 96, PixelFormats.Bgra32, null, (byte[])canvas.Clone(), stride);
                snap.Freeze();
                result.Frames.Add(snap);

                double sec = f.DelayDen == 0 ? f.DelayNum / 100.0 : (double)f.DelayNum / f.DelayDen;
                if (sec < 0.02) sec = 0.1;
                result.Delays.Add(TimeSpan.FromSeconds(sec));

                prev = f;
                if (++totalFrames >= maxFrames) break;
            }

            result.LoopCount = plays;
            result.PixelWidth = canvasW;
            result.PixelHeight = canvasH;
            result.BitsPerChannel = bitDepth;
            int ch = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 4 };
            result.BitsPerPixel = colorType == 3 ? bitDepth : bitDepth * ch;
            result.ColorMode = colorType switch { 0 => Loc.T("Graustufen"), 2 => "RGB", 3 => Loc.T("Palette"), 4 => Loc.T("Graustufen+Alpha"), _ => "RGBA" };
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            result.Frames.Clear();
            result.Delays.Clear();
            return false;
        }
    }

    private static byte[] BuildPng(byte[] src, Chunk ihdr, List<Chunk> shared, FrameInfo f, int bitDepth, int colorType)
    {
        using var ms = new MemoryStream();
        ms.Write(Sig, 0, 8);

        var h = new byte[13];
        WriteInt(h, 0, f.W);
        WriteInt(h, 4, f.H);
        Array.Copy(src, ihdr.DataOffset + 8, h, 8, 5);   // bit depth, color type, compression, filter, interlace
        WriteChunk(ms, "IHDR", h, 0, 13);

        foreach (var c in shared) WriteChunk(ms, c.Type, src, c.DataOffset, c.Length);
        var idat = f.Data.ToArray();
        WriteChunk(ms, "IDAT", idat, 0, idat.Length);
        WriteChunk(ms, "IEND", Array.Empty<byte>(), 0, 0);
        return ms.ToArray();
    }

    private static void Blend(byte[] canvas, int stride, byte[] px, FrameInfo f, int cw, int ch)
    {
        for (int y = 0; y < f.H; y++)
        {
            int cy = f.Y + y;
            if (cy < 0 || cy >= ch) continue;
            for (int x = 0; x < f.W; x++)
            {
                int cx = f.X + x;
                if (cx < 0 || cx >= cw) continue;
                int si = (y * f.W + x) * 4;
                int di = cy * stride + cx * 4;
                byte sb = px[si], sg = px[si + 1], sr = px[si + 2], sa = px[si + 3];

                if (f.Blend == 0 || sa == 255)
                {
                    canvas[di] = sb; canvas[di + 1] = sg; canvas[di + 2] = sr; canvas[di + 3] = sa;
                }
                else if (sa != 0)
                {
                    int da = canvas[di + 3];
                    int outA = sa * 255 + da * (255 - sa);   // *255
                    if (outA == 0) continue;
                    canvas[di]     = (byte)((sb * sa * 255 + canvas[di]     * da * (255 - sa)) / outA);
                    canvas[di + 1] = (byte)((sg * sa * 255 + canvas[di + 1] * da * (255 - sa)) / outA);
                    canvas[di + 2] = (byte)((sr * sa * 255 + canvas[di + 2] * da * (255 - sa)) / outA);
                    canvas[di + 3] = (byte)(outA / 255);
                }
            }
        }
    }

    private static void ClearRect(byte[] canvas, int stride, int x, int y, int w, int h, int cw, int ch)
    {
        for (int yy = y; yy < y + h && yy < ch; yy++)
        {
            if (yy < 0) continue;
            int x0 = Math.Max(0, x), x1 = Math.Min(cw, x + w);
            if (x1 > x0) Array.Clear(canvas, yy * stride + x0 * 4, (x1 - x0) * 4);
        }
    }

    private static int ReadInt(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
    private static void WriteInt(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void WriteChunk(Stream s, string type, byte[] data, int off, int len)
    {
        var lenBytes = new byte[4]; WriteInt(lenBytes, 0, len); s.Write(lenBytes, 0, 4);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes, 0, 4);
        if (len > 0) s.Write(data, off, len);
        uint crc = Crc32(typeBytes, data, off, len);
        var crcBytes = new byte[4]; WriteInt(crcBytes, 0, (int)crc); s.Write(crcBytes, 0, 4);
    }

    private static uint[]? _table;
    private static uint Crc32(byte[] type, byte[] data, int off, int len)
    {
        if (_table == null)
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[n] = c;
            }
            _table = t;
        }
        uint crc = 0xFFFFFFFF;
        foreach (var b in type) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        for (int i = 0; i < len; i++) crc = _table[(crc ^ data[off + i]) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFF;
    }
}
