using System.IO;
using System.Text;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Schutz beim Lesen unbekannter Dateien mit ImageMagick:
/// 1) Das Format wird aus der Dateiendung festgelegt, statt aus dem Inhalt erraten zu werden – sonst könnte eine „foto.jpg“
///    mit MVG-, MSL- oder PostScript-Inhalt bei einem Skript-Decoder landen (Muster „ImageTragick“).
/// 2) Eine einfache Inhaltsprüfung weist Skriptformate unter fremder Endung ab (auch bei Endungen ohne feste Zuordnung, z. B. RAW).
/// 3) Ressourcengrenzen gegen Speicher-, Platten- und Pixelbomben.
/// </summary>
public static class MagickSafety
{
    private static readonly Dictionary<string, string> FormatByExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["jpg"] = "Jpeg", ["jpeg"] = "Jpeg", ["jpe"] = "Jpeg", ["jfif"] = "Jpeg",
        ["png"] = "Png", ["apng"] = "Png", ["gif"] = "Gif", ["bmp"] = "Bmp", ["dib"] = "Dib",
        ["tif"] = "Tiff", ["tiff"] = "Tiff", ["webp"] = "WebP", ["avif"] = "Avif",
        ["heic"] = "Heic", ["heif"] = "Heic", ["hif"] = "Heic", ["heics"] = "Heic", ["heifs"] = "Heic",
        ["jxl"] = "Jxl", ["ico"] = "Ico", ["svg"] = "Svg",
        ["eps"] = "Eps", ["epsi"] = "Eps", ["ps"] = "Ps", ["pdf"] = "Pdf", ["ai"] = "Ai",
        ["psd"] = "Psd", ["psb"] = "Psb", ["tga"] = "Tga", ["dds"] = "Dds", ["exr"] = "Exr", ["hdr"] = "Hdr",
        ["jp2"] = "Jp2", ["j2k"] = "J2k", ["j2c"] = "J2c", ["jpc"] = "Jpc",
        ["pbm"] = "Pbm", ["pgm"] = "Pgm", ["ppm"] = "Ppm", ["pnm"] = "Pnm", ["pam"] = "Pam",
        ["pcx"] = "Pcx", ["dcx"] = "Dcx", ["sgi"] = "Sgi", ["xcf"] = "Xcf", ["qoi"] = "Qoi",
    };

    /// <summary>Einmal beim Start: Ressourcengrenzen setzen.</summary>
    public static void Initialize()
    {
        try
        {
            IM.ResourceLimits.Memory = 4UL << 30;        // 4 GiB RAM, darüber wird auf die Platte ausgelagert
            IM.ResourceLimits.Disk = 8UL << 30;          // 8 GiB Auslagerung
            IM.ResourceLimits.Width = 200_000UL;
            IM.ResourceLimits.Height = 200_000UL;
            IM.ResourceLimits.Area = 2_000_000_000UL;    // 2 Gigapixel
        }
        catch { /* Grenzen sind eine zusätzliche Absicherung, kein Start-Hindernis */ }
    }

    /// <summary>Legt das Format nach Dateiendung fest (falls bekannt) und prüft den Dateikopf.</summary>
    public static IM.MagickReadSettings Apply(IM.MagickReadSettings settings, string path)
    {
        EnsureSafe(path);
        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        if (FormatByExt.TryGetValue(ext, out var name) && Enum.TryParse<IM.MagickFormat>(name, true, out var fmt))
            settings.Format = fmt;
        return settings;
    }

    public static IM.MagickReadSettings Settings(string path) => Apply(new IM.MagickReadSettings(), path);

    /// <summary>Wirft, wenn der Dateikopf ein Skriptformat zeigt, das zur Endung nicht passt.</summary>
    public static void EnsureSafe(string path)
    {
        string head;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[1024];
            int n = fs.Read(b, 0, b.Length);
            head = Encoding.Latin1.GetString(b, 0, n).TrimStart('\uFEFF', 'ï', '»', '¿', ' ', '\t', '\r', '\n', '\0').ToLowerInvariant();
        }
        catch { return; }   // nicht lesbar → der eigentliche Ladevorgang meldet den Fehler

        var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
        bool bad =
            head.StartsWith("push graphic-context") || head.StartsWith("viewbox") ||         // MVG
            head.Contains("<msl") || head.StartsWith("msl:") || head.StartsWith("mvg:") ||    // MSL / Präfixe
            head.StartsWith("url:") || head.StartsWith("ephemeral:") || head.StartsWith("@") ||
            (ext != "svg" && head.StartsWith("<svg")) ||
            (ext != "svg" && head.StartsWith("<?xml") && head.Contains("<svg")) ||
            (ext is not ("eps" or "epsi" or "ps" or "ai" or "pdf") && head.StartsWith("%!ps"));
        if (bad) throw new InvalidDataException(Loc.T("Der Dateiinhalt passt nicht zur Dateiendung und wird aus Sicherheitsgründen nicht geöffnet."));
    }
}
