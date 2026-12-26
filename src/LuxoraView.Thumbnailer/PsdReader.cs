using ImageMagick;

namespace LuxoraView.Thumbnailer;

/// <summary>
/// PSD/PSB-Vorschau ohne Photoshop:
/// 1) eingebettetes JPEG-Vorschaubild (Image Resource 1036),
/// 2) sonst Composite-Bild (8/16 Bit, RGB/Graustufen, RAW oder RLE) – zeilenweise unterabgetastet.
/// </summary>
internal static class PsdReader
{
    public static MagickImage? Decode(Stream st, int maxSize)
    {
        st.Position = 0;
        using var br = new BinaryReader(st, System.Text.Encoding.ASCII, leaveOpen: true);
        if (st.Length < 26) return null;
        if (br.ReadByte() != '8' || br.ReadByte() != 'B' || br.ReadByte() != 'P' || br.ReadByte() != 'S')
            return null;

        int version = U16(br);                       // 1 = PSD, 2 = PSB
        if (version is not (1 or 2)) return null;
        st.Seek(6, SeekOrigin.Current);
        int channels = U16(br);
        int height = (int)U32(br), width = (int)U32(br);
        int depth = U16(br), mode = U16(br);
        bool big = version == 2;

        if (width <= 0 || height <= 0 || channels <= 0) return null;

        // Farbmodus-Daten überspringen
        long cm = U32(br);
        if (st.Position + cm > st.Length) return null;
        st.Seek(cm, SeekOrigin.Current);

        // Image Resources
        long resLen = U32(br);
        long resEnd = st.Position + resLen;
        if (resEnd > st.Length) return null;

        while (st.Position + 12 <= resEnd)
        {
            var sig = br.ReadBytes(4);
            if (sig.Length < 4 || sig[0] != '8' || sig[1] != 'B' || sig[2] != 'I' || sig[3] != 'M')
                break;
            int id = U16(br);
            int nameLen = br.ReadByte();
            st.Seek(((nameLen + 1 + 1) & ~1) - 1, SeekOrigin.Current);   // Pascal-String auf gerade Länge
            long size = U32(br);
            long dataStart = st.Position;
            if (id == 1036 && size > 28 && dataStart + size <= resEnd)
            {
                int format = (int)U32(br);
                st.Seek(24, SeekOrigin.Current);          // width, height, widthbytes, totalsize, compressedsize, bits+planes
                if (format == 1)
                {
                    var jpg = br.ReadBytes((int)Math.Min(size - 28, 8 * 1024 * 1024));
                    try
                    {
                        return new MagickImage(jpg, MagickFormat.Jpeg);
                    }
                    catch
                    {
                        // weiter mit Composite
                    }
                }
            }
            st.Position = dataStart + ((size + 1) & ~1L);
        }
        st.Position = resEnd;

        // Layer-and-Mask-Section überspringen
        long lm = big ? (long)U64(br) : U32(br);
        if (lm < 0 || st.Position + lm > st.Length) return null;
        st.Seek(lm, SeekOrigin.Current);

        // Composite
        if (depth is not (8 or 16) || mode is not (1 or 3) || (long)width * height > 400_000_000L)
            return null;
        int needed = mode == 3 ? 3 : 1;
        if (channels < needed) return null;

        if (st.Position + 2 > st.Length) return null;
        int compression = U16(br);
        int bytesPer = depth / 8;
        int rowLen = width * bytesPer;
        long dataStart2 = st.Position;
        int target = Math.Max(32, maxSize * 2);
        int step = Math.Max(1, Math.Max(width, height) / target);
        int ow = (width + step - 1) / step, oh = (height + step - 1) / step;

        long[]? rowOffsets = null;                     // für RLE: Startoffset jeder Zeile (alle Kanäle nacheinander)
        if (compression == 1)
        {
            int count = height * channels;
            var counts = new long[count];
            for (int i = 0; i < count; i++) counts[i] = big ? U32(br) : U16(br);
            long pos = st.Position;
            rowOffsets = new long[count + 1];
            for (int i = 0; i < count; i++) { rowOffsets[i] = pos; pos += counts[i]; }
            rowOffsets[count] = pos;
        }
        else if (compression != 0)
        {
            return null;
        }

        var planes = new byte[needed][];
        for (int c = 0; c < needed; c++) planes[c] = new byte[ow * oh];

        var rowBuf = new byte[rowLen];
        for (int c = 0; c < needed; c++)
        {
            for (int oy = 0; oy < oh; oy++)
            {
                int y = oy * step;
                if (compression == 0)
                {
                    st.Position = dataStart2 + ((long)c * height + y) * rowLen;
                    ReadFully(st, rowBuf, rowLen);
                }
                else
                {
                    int idx = c * height + y;
                    long len = rowOffsets![idx + 1] - rowOffsets[idx];
                    if (len < 0 || len > rowLen * 2L + 1024) return null;
                    st.Position = rowOffsets[idx];
                    var packed = new byte[len];
                    ReadFully(st, packed, (int)len);
                    UnpackBits(packed, rowBuf, rowLen);
                }
                for (int ox = 0; ox < ow; ox++)
                    planes[c][oy * ow + ox] = rowBuf[ox * step * bytesPer];
            }
        }

        var rgb = new byte[ow * oh * 3];
        for (int i = 0; i < ow * oh; i++)
        {
            byte r = planes[0][i];
            byte g = needed == 3 ? planes[1][i] : r;
            byte b = needed == 3 ? planes[2][i] : r;
            rgb[i * 3] = r;
            rgb[i * 3 + 1] = g;
            rgb[i * 3 + 2] = b;
        }

        var settings = new PixelReadSettings((uint)ow, (uint)oh, StorageType.Char, PixelMapping.RGB);
        return new MagickImage(rgb, settings);
    }

    private static void UnpackBits(byte[] src, byte[] dst, int dstLen)
    {
        int i = 0, o = 0;
        while (i < src.Length && o < dstLen)
        {
            sbyte n = (sbyte)src[i++];
            if (n >= 0)
            {
                int c = n + 1;
                for (int k = 0; k < c && o < dstLen && i < src.Length; k++) dst[o++] = src[i++];
            }
            else if (n != -128 && i < src.Length)
            {
                int c = 1 - n;
                byte v = src[i++];
                for (int k = 0; k < c && o < dstLen; k++) dst[o++] = v;
            }
        }
    }

    private static void ReadFully(Stream s, byte[] buf, int count)
    {
        int read = 0;
        while (read < count)
        {
            int n = s.Read(buf, read, count - read);
            if (n <= 0) break;
            read += n;
        }
    }

    private static int U16(BinaryReader r)
    {
        var b = r.ReadBytes(2);
        return b.Length < 2 ? 0 : (b[0] << 8) | b[1];
    }

    private static uint U32(BinaryReader r)
    {
        var b = r.ReadBytes(4);
        return b.Length < 4 ? 0 : (uint)((b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3]);
    }

    private static ulong U64(BinaryReader r)
    {
        ulong hi = U32(r), lo = U32(r);
        return (hi << 32) | lo;
    }
}
