using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>Aufnahmedatum und Kamera/Belichtung aus den EXIF-Daten (über Windows-Codecs; bei anderen Formaten bleibt es leer).</summary>
internal static class PhotoInfo
{
    internal sealed record Info(DateTime? Taken, string Camera);

    public static Info Read(string path)
    {
        DateTime? taken = null;
        string camera = "";
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            if (dec.Frames.Count > 0 && dec.Frames[0].Metadata is BitmapMetadata md)
            {
                taken = ParseDate(Safe(() => md.DateTaken));
                camera = BuildCamera(md);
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
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            if (dec.Frames.Count > 0 && dec.Frames[0].Metadata is BitmapMetadata md)
                foreach (var prefix in new[] { "/app1/ifd/exif/", "/ifd/exif/" })
                    if (Safe(() => md.GetQuery(prefix + "{ushort=42036}")) is string l && l.Trim().Length > 0) return l.Trim();
        }
        catch { }
        return "";
    }

    private static T? Safe<T>(Func<T> f) { try { return f(); } catch { return default; } }

    private static DateTime? ParseDate(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        return null;
    }

    private static string BuildCamera(BitmapMetadata md)
    {
        var parts = new List<string>();
        string model = (Safe(() => md.CameraModel) ?? "").Trim();
        string make = (Safe(() => md.CameraManufacturer) ?? "").Trim();
        string cam = model;
        if (make.Length > 0 && !model.StartsWith(make, StringComparison.OrdinalIgnoreCase)) cam = (make + " " + model).Trim();
        if (cam.Length > 0) parts.Add(cam);

        object? Q(int tag)
        {
            foreach (var prefix in new[] { "/app1/ifd/exif/", "/ifd/exif/" })
            {
                var v = Safe(() => md.GetQuery(prefix + "{ushort=" + tag + "}"));
                if (v != null) return v;
            }
            return null;
        }

        var exp = Rational(Q(0x829A));
        if (exp is { } e && e.Num > 0 && e.Den > 0)
        {
            double sec = (double)e.Num / e.Den;
            parts.Add(sec >= 1 ? $"{sec:0.#} s" : $"1/{Math.Round(e.Den / (double)e.Num):0} s");
        }
        var fn = Rational(Q(0x829D));
        if (fn is { } f && f.Den > 0 && f.Num > 0) parts.Add($"f/{(double)f.Num / f.Den:0.#}");
        object? iso = Q(0x8827);
        if (iso is ushort[] arr && arr.Length > 0) iso = arr[0];
        if (iso is ushort u && u > 0) parts.Add("ISO " + u);
        var fl = Rational(Q(0x920A));
        if (fl is { } l && l.Den > 0 && l.Num > 0) parts.Add($"{(double)l.Num / l.Den:0} mm");
        return string.Join("  ·  ", parts);
    }

    /// <summary>EXIF-RATIONAL: WIC liefert ihn als ulong (Zähler = untere, Nenner = obere 32 Bit).</summary>
    private static (uint Num, uint Den)? Rational(object? o)
    {
        if (o is ulong v) return ((uint)(v & 0xFFFFFFFF), (uint)(v >> 32));
        return null;
    }
}
