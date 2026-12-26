using System.Globalization;
using Avalonia.Media.Imaging;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>Aufnahmedatum, Kamera/Belichtung, Objektiv und Dateiinfos aus den EXIF-Daten (über ImageMagick ohne WPF).</summary>
public static class PhotoInfo
{
    public sealed record Info(DateTime? Taken, string Camera);

    public static Info Read(string path)
    {
        DateTime? taken = null;
        string camera = "";
        try
        {
            using var img = new IM.MagickImage();
            img.Ping(path, MagickSafety.Settings(path));
            var exif = img.GetExifProfile();
            if (exif != null)
            {
                taken = ParseExifDate(GetString(exif, IM.ExifTag.DateTimeOriginal))
                     ?? ParseExifDate(GetString(exif, IM.ExifTag.DateTimeDigitized))
                     ?? ParseExifDate(GetString(exif, IM.ExifTag.DateTime));
                camera = BuildCamera(exif);
            }
        }
        catch { }

        if (taken == null)
        {
            try { taken = File.GetLastWriteTime(path); } catch { }
        }
        return new Info(taken, camera);
    }

    /// <summary>Objektivbezeichnung aus den EXIF-Daten (leer, wenn nicht vorhanden).</summary>
    public static string Lens(string path)
    {
        try
        {
            using var img = new IM.MagickImage();
            img.Ping(path, MagickSafety.Settings(path));
            var exif = img.GetExifProfile();
            if (exif == null) return "";
            var model = GetString(exif, IM.ExifTag.LensModel);
            if (!string.IsNullOrWhiteSpace(model)) return model.Trim();
            var make = GetString(exif, IM.ExifTag.LensMake);
            return string.IsNullOrWhiteSpace(make) ? "" : make.Trim();
        }
        catch { return ""; }
    }

    /// <summary>Formatierte Dateigröße (z. B. „3,4 MB“), leer bei Fehler.</summary>
    public static string FileSizeText(string path)
    {
        try
        {
            long bytes = new FileInfo(path).Length;
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024L * 1024) return $"{bytes / 1024.0:0.#} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1048576.0:0.#} MB";
            return $"{bytes / 1073741824.0:0.##} GB";
        }
        catch { return ""; }
    }

    /// <summary>Abmessungen einer Avalonia-Bitmap als Text (z. B. „4000 × 3000 px“).</summary>
    public static string DimensionsText(Bitmap? bmp) =>
        bmp == null ? "" : $"{bmp.PixelSize.Width} × {bmp.PixelSize.Height} px";

    private static string? GetString(IM.IExifProfile exif, IM.ExifTag<string> tag)
    {
        try { return exif.GetValue(tag)?.Value; }
        catch { return null; }
    }

    private static DateTime? ParseExifDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().TrimEnd('\0');
        if (DateTime.TryParseExact(s, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) return d;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        return null;
    }

    private static string BuildCamera(IM.IExifProfile exif)
    {
        var parts = new List<string>();
        string model = (GetString(exif, IM.ExifTag.Model) ?? "").Trim().TrimEnd('\0');
        string make = (GetString(exif, IM.ExifTag.Make) ?? "").Trim().TrimEnd('\0');
        string cam = model;
        if (make.Length > 0 && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase))
            cam = (make + " " + model).Trim();
        if (cam.Length > 0) parts.Add(cam);

        if (exif.GetValue(IM.ExifTag.ExposureTime)?.Value is { } exp && exp.Numerator > 0 && exp.Denominator > 0)
        {
            double sec = (double)exp.Numerator / exp.Denominator;
            parts.Add(sec >= 1 ? $"{sec:0.#} s" : $"1/{Math.Round(exp.Denominator / (double)exp.Numerator):0} s");
        }

        if (exif.GetValue(IM.ExifTag.FNumber)?.Value is { } fn && fn.Numerator > 0 && fn.Denominator > 0)
            parts.Add($"f/{(double)fn.Numerator / fn.Denominator:0.#}");

        var isoArr = exif.GetValue(IM.ExifTag.ISOSpeedRatings)?.Value;
        if (isoArr != null && isoArr.Length > 0 && isoArr[0] > 0)
            parts.Add("ISO " + isoArr[0]);

        if (exif.GetValue(IM.ExifTag.FocalLength)?.Value is { } fl && fl.Numerator > 0 && fl.Denominator > 0)
            parts.Add($"{(double)fl.Numerator / fl.Denominator:0} mm");

        return string.Join("  ·  ", parts);
    }
}
