using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Media.Ocr;
using WGI = Windows.Graphics.Imaging;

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

/// <summary>Texterkennung mit der in Windows eingebauten OCR-Engine (Windows.Media.Ocr) – keine Zusatzpakete nötig.</summary>
public static class OcrService
{
    public static IReadOnlyList<string> AvailableLanguageTags()
    {
        try { return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    /// <summary>Einstellungswert: alle installierten Sprachen aus <see cref="Wanted"/> probieren und das beste Ergebnis nehmen.</summary>
    public const string MultiTag = "multi";

    /// <summary>Gewünschte OCR-Sprachen (Sprachcode, Windows-Fähigkeit): Deutsch, Englisch, Französisch, Spanisch, Italienisch.</summary>
    public static readonly (string Code, string Capability)[] Wanted =
    {
        ("de", "Language.OCR~~~de-DE~~~0.0.1.0"),
        ("en", "Language.OCR~~~en-US~~~0.0.1.0"),
        ("fr", "Language.OCR~~~fr-FR~~~0.0.1.0"),
        ("es", "Language.OCR~~~es-ES~~~0.0.1.0"),
        ("it", "Language.OCR~~~it-IT~~~0.0.1.0"),
    };

    public static string LabelFor(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return Loc.T("Automatisch (Windows-Sprachen)");
        if (tag == MultiTag) return Loc.T("Mehrsprachig (DE/EN/FR/ES/IT automatisch)");
        try { var c = new System.Globalization.CultureInfo(tag); return $"{c.NativeName} ({tag})"; } catch { return tag; }
    }

    /// <summary>Welche der gewünschten Sprachen sind als OCR-Sprachpaket installiert (Sprachcodes).</summary>
    public static IReadOnlyList<string> InstalledWantedCodes() =>
        Wanted.Select(w => w.Code).Where(c => AvailableLanguageTags().Any(t => t.StartsWith(c, StringComparison.OrdinalIgnoreCase))).ToList();

    /// <summary>Installiert die fehlenden OCR-Sprachpakete über Windows-Optionale-Funktionen (Administrator, Windows Update). Gibt Fehlertext oder null zurück.</summary>
    public static string? InstallMissingLanguagePacks()
    {
        var have = InstalledWantedCodes();
        var missing = Wanted.Where(w => !have.Contains(w.Code)).Select(w => w.Capability).ToList();
        if (missing.Count == 0) return null;
        var cmd = string.Join("; ", missing.Select(c => $"Add-WindowsCapability -Online -Name '{c}'"));
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"")
            { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal };
            using var p = System.Diagnostics.Process.Start(psi);
            if (p != null && !p.WaitForExit(15 * 60 * 1000)) return Loc.T("Installation nicht abgeschlossen (Zeitüberschreitung).");
            return p != null && p.ExitCode != 0 ? Loc.F("PowerShell meldete Fehlercode {0} (Internetverbindung/Windows Update erforderlich).", p.ExitCode) : null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    private static List<OcrEngine> CreateEngines(string? languageTag)
    {
        var engines = new List<OcrEngine>();
        if (languageTag == MultiTag)
        {
            foreach (var l in OcrEngine.AvailableRecognizerLanguages)
                if (Wanted.Any(w => l.LanguageTag.StartsWith(w.Code, StringComparison.OrdinalIgnoreCase)))
                {
                    var e = OcrEngine.TryCreateFromLanguage(l);
                    if (e != null) engines.Add(e);
                }
        }
        else if (!string.IsNullOrWhiteSpace(languageTag))
        {
            try
            {
                var lang = new Language(languageTag);
                if (OcrEngine.IsLanguageSupported(lang)) { var e = OcrEngine.TryCreateFromLanguage(lang); if (e != null) engines.Add(e); }
            }
            catch { }
        }
        if (engines.Count == 0) { var e = OcrEngine.TryCreateFromUserProfileLanguages(); if (e != null) engines.Add(e); }
        return engines;
    }

    /// <summary>Qualitätsmaß: Anzahl Buchstaben in „echten“ Wörtern (nur Buchstaben, ≥ 3 Zeichen) – falsche Sprache liefert viel Zeichensalat.</summary>
    private static int Score(Windows.Media.Ocr.OcrResult r) =>
        r.Lines.SelectMany(l => l.Words).Select(w => w.Text).Where(t => t.Length >= 3 && t.All(char.IsLetter)).Sum(t => t.Length);

    public static async Task<OcrOutcome> RecognizeAsync(BitmapSource source, string? languageTag)
    {
        var engines = CreateEngines(languageTag);
        if (engines.Count == 0)
            throw new InvalidOperationException(
                Loc.T("Es ist keine OCR-Sprache installiert.\nEinstellungen → „OCR-Sprachpakete installieren“ (oder Windows: Zeit und Sprache → Sprache → Optionale Funktionen → Texterkennung)."));

        int max = (int)OcrEngine.MaxImageDimension;
        double scale = 1;
        var bmp = source;
        int longest = Math.Max(source.PixelWidth, source.PixelHeight);
        if (longest > max)
        {
            scale = (double)max / longest;
            bmp = ImageOps.Downscale(source, max);
        }

        var flat = FlattenOnWhite(bmp);
        using var ms = new MemoryStream();
        var enc = new BmpBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(flat));
        enc.Save(ms);
        ms.Position = 0;

        using var ras = ms.AsRandomAccessStream();
        var decoder = await WGI.BitmapDecoder.CreateAsync(ras);
        using var sb = await decoder.GetSoftwareBitmapAsync(WGI.BitmapPixelFormat.Bgra8, WGI.BitmapAlphaMode.Premultiplied);

        OcrEngine? bestEngine = null; Windows.Media.Ocr.OcrResult? result = null; int bestScore = -1;
        foreach (var engine in engines)
        {
            var r = await engine.RecognizeAsync(sb);
            int sc = Score(r);
            if (sc > bestScore) { bestScore = sc; result = r; bestEngine = engine; }
        }
        result ??= await engines[0].RecognizeAsync(sb);
        bestEngine ??= engines[0];

        var lines = new List<TextLine>();
        foreach (var l in result.Lines)
        {
            var words = new List<TextWord>();
            foreach (var w in l.Words)
            {
                var r = w.BoundingRect;
                words.Add(new TextWord(w.Text, new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale)));
            }
            lines.Add(new TextLine { Text = string.Join(" ", words.Select(w => w.Text)), Words = words });
        }

        return new OcrOutcome
        {
            Lines = lines,
            FullText = string.Join(Environment.NewLine, lines.Select(l => l.Text)),
            LanguageTag = bestEngine.RecognizerLanguage.LanguageTag
        };
    }

    private static BitmapSource FlattenOnWhite(BitmapSource src)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
            dc.DrawImage(src, new Rect(0, 0, src.PixelWidth, src.PixelHeight));
        }
        var rtb = new RenderTargetBitmap(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var conv = new FormatConvertedBitmap(rtb, PixelFormats.Bgr24, null, 0);
        conv.Freeze();
        return conv;
    }
}
