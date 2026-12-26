using System.Globalization;
using Avalonia;
using Avalonia.Media.Imaging;
using LuxoraView.Platform;

namespace LuxoraView.Services;

public sealed record TextWord(string Text, Rect Box);

public sealed class TextLine
{
    public string Text { get; init; } = "";
    public List<TextWord> Words { get; init; } = new();
}

public sealed class OcrOutcome
{
    public List<TextLine> Lines { get; init; } = new();
    public string FullText { get; init; } = "";
    public string LanguageTag { get; init; } = "";
}

/// <summary>
/// Texterkennung über Tesseract-CLI (<c>tesseract &lt;png&gt; stdout -l … --psm 3 tsv</c>).
/// Liefert Zeilen und Wortrechtecke in Pixelkoordinaten (für Textauswahl und Schwärzungserkennung).
/// </summary>
public static class OcrService
{
    private const int MaxOcrDimension = 4000;

    /// <summary>Einstellungswert: alle installierten Sprachen aus <see cref="Wanted"/> kombiniert nutzen.</summary>
    public const string MultiTag = "multi";

    /// <summary>Gewünschte OCR-Sprachen (2-Buchstaben-Code, Tesseract-Sprachcode): Deutsch, Englisch, Französisch, Spanisch, Italienisch.</summary>
    public static readonly (string Code, string Capability)[] Wanted =
    {
        ("de", "deu"),
        ("en", "eng"),
        ("fr", "fra"),
        ("es", "spa"),
        ("it", "ita"),
    };

    private static readonly Dictionary<string, string> TessToTag = new(StringComparer.OrdinalIgnoreCase)
    {
        ["deu"] = "de", ["eng"] = "en", ["fra"] = "fr", ["spa"] = "es", ["ita"] = "it",
        ["nld"] = "nl", ["por"] = "pt", ["pol"] = "pl", ["rus"] = "ru", ["tur"] = "tr",
        ["ces"] = "cs", ["swe"] = "sv", ["dan"] = "da", ["nor"] = "no", ["fin"] = "fi",
        ["ukr"] = "uk", ["jpn"] = "ja", ["kor"] = "ko", ["ara"] = "ar",
        ["chi_sim"] = "zh-Hans", ["chi_tra"] = "zh-Hant",
    };

    private static readonly Dictionary<string, string> TagToTess = new(StringComparer.OrdinalIgnoreCase)
    {
        ["de"] = "deu", ["en"] = "eng", ["fr"] = "fra", ["es"] = "spa", ["it"] = "ita",
        ["nl"] = "nld", ["pt"] = "por", ["pl"] = "pol", ["ru"] = "rus", ["tr"] = "tur",
        ["cs"] = "ces", ["sv"] = "swe", ["da"] = "dan", ["no"] = "nor", ["fi"] = "fin",
        ["uk"] = "ukr", ["ja"] = "jpn", ["ko"] = "kor", ["ar"] = "ara",
        ["zh-hans"] = "chi_sim", ["zh-hant"] = "chi_tra", ["zh"] = "chi_sim",
    };

    public static IReadOnlyList<string> AvailableLanguageTags()
    {
        var raw = GetRawTesseractLangs();
        if (raw.Count == 0) return Array.Empty<string>();
        return raw
            .Select(t => TessToTag.TryGetValue(t, out var tag) ? tag : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string LabelFor(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return Loc.T("Automatisch (Systemsprachen)");
        if (tag == MultiTag) return Loc.T("Mehrsprachig (DE/EN/FR/ES/IT automatisch)");
        try { var c = new CultureInfo(tag); return $"{c.NativeName} ({tag})"; } catch { return tag; }
    }

    /// <summary>Welche der gewünschten Sprachen sind als Tesseract-Sprachdaten installiert (2-Buchstaben-Codes).</summary>
    public static IReadOnlyList<string> InstalledWantedCodes() =>
        Wanted.Select(w => w.Code)
            .Where(c => AvailableLanguageTags().Any(t => t.StartsWith(c, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>
    /// Installiert fehlende Tesseract-Sprachpakete über PackageKit (<c>pkcon</c>), falls verfügbar,
    /// oder gibt einen Hinweis mit dem passenden Paketbefehl zurück. Gibt null zurück, wenn alles vorhanden ist.
    /// </summary>
    public static string? InstallMissingLanguagePacks()
    {
        var have = InstalledWantedCodes();
        var missing = Wanted.Where(w => !have.Contains(w.Code)).Select(w => w.Capability).ToList();
        bool hasTesseract = HostCommand.Exists("tesseract");

        if (hasTesseract && missing.Count == 0) return null;

        if (PlatformPaths.IsFlatpak)
            return Loc.T("OCR-Sprachdaten für Tesseract werden über das Flatpak-Paket bzw. das Host-System bereitgestellt.");

        var pkgs = new List<string>();
        if (!hasTesseract) pkgs.Add("tesseract-ocr");
        foreach (var m in missing) pkgs.Add("tesseract-ocr-" + m);

        if (!OperatingSystem.IsWindows() && HostCommand.Exists("pkcon"))
        {
            var args = new List<string> { "install", "-y" };
            args.AddRange(pkgs);
            var (_, _, stderr) = Task.Run(() => HostCommand.RunAsync("pkcon", args, timeoutMs: 10 * 60 * 1000))
                .GetAwaiter().GetResult();

            if (HostCommand.Exists("tesseract") && InstalledWantedCodes().Count == Wanted.Length)
                return null;

            var cmd = GhostscriptService.DistroInstallCommand(pkgs.ToArray());
            return Loc.F("Installation nicht vollständig ({0}).\nBitte installieren Sie die Pakete manuell:\n{1}",
                string.IsNullOrWhiteSpace(stderr) ? "pkcon" : stderr.Trim(), cmd);
        }

        return Loc.F("Bitte installieren Sie Tesseract und die Sprachpakete über Ihre Paketverwaltung:\n{0}",
            GhostscriptService.DistroInstallCommand(pkgs.ToArray()));
    }

    public static async Task<OcrOutcome> RecognizeAsync(Bitmap source, string? languageTag)
    {
        if (!HostCommand.Exists("tesseract"))
            throw new InvalidOperationException(
                Loc.T("Tesseract OCR ist nicht installiert.\nBitte installieren Sie das Paket „tesseract-ocr“ (inkl. Sprachpakete, z. B. tesseract-ocr-deu)."));

        var installedRaw = await GetRawTesseractLangsAsync().ConfigureAwait(false);
        if (installedRaw.Count == 0)
            throw new InvalidOperationException(
                Loc.T("Es ist keine OCR-Sprache installiert.\nBitte installieren Sie mindestens ein Tesseract-Sprachpaket (z. B. tesseract-ocr-deu oder tesseract-ocr-eng)."));

        var langArg = ResolveLangArgument(languageTag, installedRaw);

        double scale = 1.0;
        var bmp = source;
        int longest = Math.Max(source.PixelSize.Width, source.PixelSize.Height);
        if (longest > MaxOcrDimension)
        {
            scale = (double)MaxOcrDimension / longest;
            bmp = ImageOps.Downscale(source, MaxOcrDimension);
        }

        var flat = FlattenOnWhite(bmp);
        var tmpDir = Path.Combine(Path.GetTempPath(), "LuxoraView");
        Directory.CreateDirectory(tmpDir);
        var tmpPng = Path.Combine(tmpDir, $"ocr_{Guid.NewGuid():N}.png");

        try
        {
            flat.Save(tmpPng);
            var (code, stdout, stderr) = await HostCommand.RunAsync(
                "tesseract",
                new[] { tmpPng, "stdout", "-l", langArg, "--psm", "3", "tsv" },
                timeoutMs: 120_000).ConfigureAwait(false);

            if (code != 0)
            {
                var msg = string.IsNullOrWhiteSpace(stderr) ? $"Exitcode {code}" : stderr.Trim();
                throw new InvalidOperationException(Loc.F("Tesseract-Fehler: {0}", msg));
            }

            var lines = ParseTsv(stdout, scale);
            return new OcrOutcome
            {
                Lines = lines,
                FullText = string.Join(Environment.NewLine, lines.Select(l => l.Text)),
                LanguageTag = langArg
            };
        }
        finally
        {
            try { if (File.Exists(tmpPng)) File.Delete(tmpPng); } catch { }
            if (!ReferenceEquals(flat, bmp)) flat.Dispose();
            if (!ReferenceEquals(bmp, source)) bmp.Dispose();
        }
    }

    private static string ResolveLangArgument(string? languageTag, IReadOnlyList<string> installedRaw)
    {
        if (string.IsNullOrWhiteSpace(languageTag) || languageTag == MultiTag)
        {
            var wantedInstalled = Wanted
                .Select(w => w.Capability)
                .Where(c => installedRaw.Contains(c, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (wantedInstalled.Count > 0)
                return string.Join("+", wantedInstalled);
            return string.Join("+", installedRaw);
        }

        // Einzelne Sprache: "de", "de-DE" oder direkt "deu"
        var tess = ToTesseractCode(languageTag);
        var exact = installedRaw.FirstOrDefault(r => string.Equals(r, tess, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact;

        return installedRaw[0];
    }

    private static string ToTesseractCode(string tag)
    {
        var trimmed = tag.Trim();
        if (TagToTess.TryGetValue(trimmed, out var direct)) return direct;
        var dash = trimmed.IndexOf('-');
        if (dash > 0 && TagToTess.TryGetValue(trimmed[..dash], out var baseLang)) return baseLang;
        return trimmed.ToLowerInvariant();
    }

    private static List<string> GetRawTesseractLangs() =>
        Task.Run(GetRawTesseractLangsAsync).GetAwaiter().GetResult();

    private static async Task<List<string>> GetRawTesseractLangsAsync()
    {
        if (!HostCommand.Exists("tesseract")) return new List<string>();
        try
        {
            var (code, stdout, stderr) = await HostCommand.RunAsync(
                "tesseract", new[] { "--list-langs" }, timeoutMs: 8000).ConfigureAwait(false);
            if (code != 0) return new List<string>();

            var text = string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
            var langs = new List<string>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.Contains(':') || line.Contains(' ')) continue;
                if (line.Equals("osd", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("equ", StringComparison.OrdinalIgnoreCase))
                    continue;
                langs.Add(line);
            }
            return langs;
        }
        catch
        {
            return new List<string>();
        }
    }

    private static List<TextLine> ParseTsv(string tsv, double scale)
    {
        var grouped = new Dictionary<(int Page, int Block, int Par, int Line), List<TextWord>>();
        var order = new List<(int Page, int Block, int Par, int Line)>();

        bool first = true;
        foreach (var raw in tsv.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (first) { first = false; continue; }   // Kopfzeile überspringen
            if (line.Length == 0) continue;

            var cols = line.Split('\t', 12);
            if (cols.Length < 12) continue;
            if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level != 5)
                continue;

            var text = cols[11].Trim();
            if (text.Length == 0) continue;

            if (!int.TryParse(cols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int page) ||
                !int.TryParse(cols[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int block) ||
                !int.TryParse(cols[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int par) ||
                !int.TryParse(cols[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lineNum) ||
                !double.TryParse(cols[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double left) ||
                !double.TryParse(cols[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double top) ||
                !double.TryParse(cols[8], NumberStyles.Float, CultureInfo.InvariantCulture, out double width) ||
                !double.TryParse(cols[9], NumberStyles.Float, CultureInfo.InvariantCulture, out double height))
                continue;

            var key = (page, block, par, lineNum);
            if (!grouped.TryGetValue(key, out var list))
            {
                list = new List<TextWord>();
                grouped[key] = list;
                order.Add(key);
            }

            list.Add(new TextWord(text, new Rect(left / scale, top / scale, width / scale, height / scale)));
        }

        var result = new List<TextLine>(order.Count);
        foreach (var key in order)
        {
            var words = grouped[key];
            if (words.Count == 0) continue;
            result.Add(new TextLine
            {
                Text = string.Join(" ", words.Select(w => w.Text)),
                Words = words
            });
        }
        return result;
    }

    /// <summary>Blendet transparente Pixel auf Weiß ein, damit Tesseract zuverlässig erkennt.</summary>
    private static Bitmap FlattenOnWhite(Bitmap src)
    {
        var p = ImageOps.ToPixels(src);
        var buf = p.Bgra;
        for (int i = 0; i < buf.Length; i += 4)
        {
            int a = buf[i + 3];
            if (a < 255)
            {
                int inv = 255 - a;
                buf[i]     = (byte)((buf[i]     * a + 255 * inv) / 255);
                buf[i + 1] = (byte)((buf[i + 1] * a + 255 * inv) / 255);
                buf[i + 2] = (byte)((buf[i + 2] * a + 255 * inv) / 255);
                buf[i + 3] = 255;
            }
        }
        return ImageOps.FromPixels(p);
    }
}
