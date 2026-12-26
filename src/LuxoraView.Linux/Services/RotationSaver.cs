using System.Buffers.Binary;
using Avalonia;
using Avalonia.Controls;
using LuxoraView.Dialogs;
using LuxoraView.Platform;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Schreibt die Ansichtsdrehung in die Datei. JPEG: verlustfrei über das EXIF-Orientation-Tag bzw. <c>jpegtran</c>,
/// PNG/BMP/TIFF: verlustfrei neu geschrieben, WebP/AVIF/HEIC/JXL: nach Rückfrage neu kodiert.
/// </summary>
public static class RotationSaver
{
    public static async Task<(bool ok, string message)> SaveAsync(string path, int rotationCw, Window? owner)
    {
        rotationCw = ((rotationCw % 360) + 360) % 360;
        if (rotationCw == 0) return (false, Loc.T("Keine Drehung vorhanden."));
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));

        try
        {
            if (ext is "jpg" or "jpeg" or "jpe" or "jfif")
            {
                if (TryExifRotateInPlace(path, rotationCw))
                    return (true, Loc.T("Drehung verlustfrei gespeichert (EXIF)"));

                if (await TryJpegtranRotateAsync(path, rotationCw))
                    return (true, Loc.T("Drehung verlustfrei gespeichert (EXIF)"));

                var ask = await Msg.ShowAsync(owner,
                    Loc.T("Diese JPEG-Datei enthält kein EXIF-Orientierungsfeld, das verlustfrei geändert werden kann.\n\n") +
                    Loc.T("Neu komprimieren und drehen? (leichter Qualitätsverlust)"),
                    Loc.T("Drehung speichern"), MsgButtons.YesNo, MsgIcon.Question);
                if (ask != MsgResult.Yes) return (false, Loc.T("Nicht gespeichert"));
                await Task.Run(() => MagickRotate(path, rotationCw));
                return (true, Loc.T("Gedreht und gespeichert"));
            }

            if (ext is "png" or "bmp" or "tif" or "tiff")
            {
                if (ext == "png" && ApngDecoder.HasAnimationControl(path))
                    return (false, Loc.T("Animierte PNGs können nicht gedreht gespeichert werden."));
                await Task.Run(() => MagickRotate(path, rotationCw));
                return (true, Loc.T("Gedreht und gespeichert"));
            }

            if (ext is "webp" or "avif" or "heic" or "heif" or "jxl")
            {
                if (ext == "webp" && ImageLoader.IsAnimatedWebp(path))
                    return (false, Loc.T("Animierte WebP-Dateien können nicht gedreht gespeichert werden."));
                if (ext is "heic" or "heif" && HeifSequence.TryReadDelays(path) != null)
                    return (false, Loc.T("Animierte HEIC/HEIF-Dateien können nicht gedreht gespeichert werden."));
                var ask = await Msg.ShowAsync(owner,
                    Loc.F("Das Format {0} muss zum Drehen neu kodiert werden (ggf. leichter Qualitätsverlust). Fortfahren?", ext.ToUpperInvariant()),
                    Loc.T("Drehung speichern"), MsgButtons.YesNo, MsgIcon.Question);
                if (ask != MsgResult.Yes) return (false, Loc.T("Nicht gespeichert"));
                await Task.Run(() => MagickRotate(path, rotationCw));
                return (true, Loc.T("Gedreht und gespeichert"));
            }

            return (false, Loc.T("Für dieses Format wird die Drehung nur in der Ansicht angewendet."));
        }
        catch (Exception ex)
        {
            return (false, Loc.T("Speichern fehlgeschlagen: ") + ex.Message);
        }
    }

    // ---------------------------------------------------------------- Verlustfreie JPEG-EXIF-Drehung (In-Place)
    /// <summary>Ändert das vorhandene EXIF-Orientation-Tag (0x0112) im APP1-Segment direkt in der JPEG-Datei ohne Neukodierung.</summary>
    private static bool TryExifRotateInPlace(string path, int rotationCw)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            if (fs.Length < 24) return false;

            Span<byte> hdr = stackalloc byte[2];
            if (fs.Read(hdr) != 2 || hdr[0] != 0xFF || hdr[1] != 0xD8) return false;

            while (fs.Position + 4 <= fs.Length)
            {
                int b = fs.ReadByte();
                if (b != 0xFF) return false;
                int marker;
                do { marker = fs.ReadByte(); } while (marker == 0xFF);
                if (marker < 0 || marker == 0xDA || marker == 0xD9) return false; // SOS / EOI

                if (fs.Read(hdr) != 2) return false;
                int segLen = BinaryPrimitives.ReadUInt16BigEndian(hdr);
                if (segLen < 2) return false;
                long segDataStart = fs.Position;
                int payloadLen = segLen - 2;

                if (marker == 0xE1 && payloadLen >= 16)
                {
                    var buf = new byte[payloadLen];
                    if (fs.Read(buf, 0, payloadLen) != payloadLen) return false;
                    if (buf[0] == 'E' && buf[1] == 'x' && buf[2] == 'i' && buf[3] == 'f' && buf[4] == 0 && buf[5] == 0)
                    {
                        int tiff = 6;
                        bool le = buf[tiff] == 'I' && buf[tiff + 1] == 'I';
                        bool be = buf[tiff] == 'M' && buf[tiff + 1] == 'M';
                        if (!le && !be) return false;

                        ushort ReadU16(int o) => le
                            ? BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(o, 2))
                            : BinaryPrimitives.ReadUInt16BigEndian(buf.AsSpan(o, 2));
                        uint ReadU32(int o) => le
                            ? BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o, 4))
                            : BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(o, 4));

                        if (ReadU16(tiff + 2) != 42) return false;
                        int ifd0 = tiff + (int)ReadU32(tiff + 4);
                        if (ifd0 < tiff || ifd0 + 2 > buf.Length) return false;

                        int entries = ReadU16(ifd0);
                        for (int i = 0; i < entries; i++)
                        {
                            int eOff = ifd0 + 2 + i * 12;
                            if (eOff + 12 > buf.Length) break;
                            ushort tag = ReadU16(eOff);
                            ushort type = ReadU16(eOff + 2);
                            uint count = ReadU32(eOff + 4);
                            if (tag == 0x0112 && type == 3 && count == 1)
                            {
                                int valOff = eOff + 8;
                                int cur = ReadU16(valOff);
                                if (cur < 1 || cur > 8) cur = 1;
                                ushort next = (ushort)Compose(cur, rotationCw);

                                Span<byte> outBytes = stackalloc byte[2];
                                if (le) BinaryPrimitives.WriteUInt16LittleEndian(outBytes, next);
                                else BinaryPrimitives.WriteUInt16BigEndian(outBytes, next);

                                fs.Position = segDataStart + valOff;
                                fs.Write(outBytes);
                                fs.Flush();
                                return true;
                            }
                        }
                    }
                }
                fs.Position = segDataStart + payloadLen;
            }
        }
        catch { }
        return false;
    }

    // ---------------------------------------------------------------- Verlustfreie JPEG-Drehung über jpegtran
    private static async Task<bool> TryJpegtranRotateAsync(string path, int rotationCw)
    {
        var exe = PlatformPaths.Which("jpegtran");
        if (exe == null) return false;

        var tmp = path + ".lvtmp";
        try
        {
            var args = new[] { "-rotate", rotationCw.ToString(), "-copy", "all", "-perfect", "-outfile", tmp, path };
            var (code, _, _) = await Proc.RunAsync(exe, args, timeoutMs: 30_000).ConfigureAwait(false);
            if (code == 0 && File.Exists(tmp) && new FileInfo(tmp).Length > 0)
            {
                FileSwap.Replace(tmp, path);
                return true;
            }
        }
        catch { }
        finally
        {
            if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
        }
        return false;
    }

    private static Matrix OrientationMatrix(int o)
    {
        static Matrix Rot(double deg) => Matrix.CreateRotation(deg * Math.PI / 180.0);
        return o switch
        {
            2 => Matrix.CreateScale(-1, 1),
            3 => Rot(180),
            4 => Matrix.CreateScale(1, -1),
            5 => Matrix.CreateScale(-1, 1) * Rot(270),
            6 => Rot(90),
            7 => Matrix.CreateScale(-1, 1) * Rot(90),
            8 => Rot(270),
            _ => Matrix.Identity
        };
    }

    private static int Compose(int currentOrientation, int rotationCw)
    {
        var m = OrientationMatrix(currentOrientation) * Matrix.CreateRotation(rotationCw * Math.PI / 180.0);
        for (int o = 1; o <= 8; o++)
        {
            var c = OrientationMatrix(o);
            if (Math.Abs(c.M11 - m.M11) < 1e-6 && Math.Abs(c.M12 - m.M12) < 1e-6 &&
                Math.Abs(c.M21 - m.M21) < 1e-6 && Math.Abs(c.M22 - m.M22) < 1e-6)
                return o;
        }
        return 1;
    }

    // ---------------------------------------------------------------- ImageMagick
    private static void MagickRotate(string path, int rotationCw)
    {
        var tmp = path + ".lvtmp";     // Endung ist kein Bildformat: eine liegengebliebene Temp-Datei erscheint nicht im Ordner
        try
        {
            var settings = MagickSafety.Settings(path);
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            if (ext is "tif" or "tiff")
            {
                // mehrseitige TIFFs: alle Seiten drehen, nicht nur die erste
                using var coll = new IM.MagickImageCollection(path, settings);
                if (coll.Count == 0) throw new InvalidDataException(Loc.T("Keine Bilddaten."));
                var fmt = coll[0].Format;
                foreach (var img in coll) { img.AutoOrient(); img.Rotate(rotationCw); }
                coll.Write(tmp, fmt);
            }
            else
            {
                using var img = new IM.MagickImage(path, settings);
                var fmt = img.Format;
                img.AutoOrient();               // vorhandene EXIF-Drehung einrechnen, Tag zurücksetzen
                img.Rotate(rotationCw);         // positive Werte = im Uhrzeigersinn
                img.Write(tmp, fmt);
            }
            FileSwap.Replace(tmp, path);
        }
        finally
        {
            if (File.Exists(tmp)) { try { File.Delete(tmp); } catch { } }
        }
    }
}
