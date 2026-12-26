using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Schreibt die Ansichtsdrehung in die Datei. JPEG: verlustfrei über das EXIF-Orientation-Tag (wie Picasa/Windows-Fotos),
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
                if (TryExifRotate(path, rotationCw)) return (true, Loc.T("Drehung verlustfrei gespeichert (EXIF)"));
                var ask = MessageBox.Show(owner,
                    Loc.T("Diese JPEG-Datei enthält kein EXIF-Orientierungsfeld, das verlustfrei geändert werden kann.\n\n") +
                    Loc.T("Neu komprimieren und drehen? (leichter Qualitätsverlust)"),
                    Loc.T("Drehung speichern"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask != MessageBoxResult.Yes) return (false, Loc.T("Nicht gespeichert"));
                await Task.Run(() => MagickRotate(path, rotationCw));
                return (true, Loc.T("Gedreht und gespeichert"));
            }

            if (ext is "png" or "bmp" or "tif" or "tiff")
            {
                if (ext == "png" && ApngDecoder.HasAnimationControl(path)) return (false, Loc.T("Animierte PNGs können nicht gedreht gespeichert werden."));
                await Task.Run(() => MagickRotate(path, rotationCw));
                return (true, Loc.T("Gedreht und gespeichert"));
            }

            if (ext is "webp" or "avif" or "heic" or "heif" or "jxl")
            {
                if (ext == "webp" && ImageLoader.IsAnimatedWebp(path)) return (false, Loc.T("Animierte WebP-Dateien können nicht gedreht gespeichert werden."));
                if (ext is "heic" or "heif" && HeifSequence.TryReadDelays(path) != null) return (false, Loc.T("Animierte HEIC/HEIF-Dateien können nicht gedreht gespeichert werden."));
                var ask = MessageBox.Show(owner,
                    Loc.F("Das Format {0} muss zum Drehen neu kodiert werden (ggf. leichter Qualitätsverlust). Fortfahren?", ext.ToUpperInvariant()),
                    Loc.T("Drehung speichern"), MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ask != MessageBoxResult.Yes) return (false, Loc.T("Nicht gespeichert"));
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

    // ---------------------------------------------------------------- EXIF
    private static bool TryExifRotate(string path, int rotationCw)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.Default);
            var frame = dec.Frames[0];
            int cur = ImageLoader.ReadOrientation(frame);
            int next = Compose(cur, rotationCw);
            var writer = frame.CreateInPlaceBitmapMetadataWriter();
            writer.SetQuery("/app1/ifd/{ushort=274}", (ushort)next);
            return writer.TrySave();
        }
        catch { return false; }
    }

    private static Matrix OrientationMatrix(int o)
    {
        var m = Matrix.Identity;
        switch (o)
        {
            case 2: m.Scale(-1, 1); break;
            case 3: m.Rotate(180); break;
            case 4: m.Scale(1, -1); break;
            case 5: m.Scale(-1, 1); m.Rotate(270); break;
            case 6: m.Rotate(90); break;
            case 7: m.Scale(-1, 1); m.Rotate(90); break;
            case 8: m.Rotate(270); break;
        }
        return m;
    }

    private static int Compose(int currentOrientation, int rotationCw)
    {
        var m = OrientationMatrix(currentOrientation);
        m.Rotate(rotationCw);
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
