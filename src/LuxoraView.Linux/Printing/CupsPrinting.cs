using System.Globalization;
using System.Text.RegularExpressions;
using LuxoraView.Platform;
using LuxoraView.Services;

namespace LuxoraView.Printing;

/// <summary>
/// Linux-Druckanbindung über CUPS (<c>lpstat</c>, <c>lpoptions</c>, <c>lp</c>).
/// Alle externen Programme laufen über <see cref="HostCommand"/>, sodass auch Flatpak/Snap funktioniert.
/// </summary>
public static partial class CupsPrinting
{
    public sealed record PrinterInfo(string Name, bool IsDefault)
    {
        public override string ToString() => IsDefault ? $"{Name} ({Loc.T("Standard")})" : Name;
    }

    public sealed record PaperOption(string CupsName, string Label, double WidthMm, double HeightMm, bool IsDefault)
    {
        public double WidthPt => WidthMm * PdfRenderer.MmToPt;
        public double HeightPt => HeightMm * PdfRenderer.MmToPt;
        public override string ToString() => Label;
    }

    public sealed record QualityOption(string OptionKey, string CupsValue, string Label, int Dpi, bool IsDefault)
    {
        public override string ToString() => Label;
    }

    public sealed record ChoiceOption(string OptionKey, string CupsValue, string Label, bool IsDefault)
    {
        public override string ToString() => Label;
    }

    public sealed class PrinterOptions
    {
        public List<PaperOption> Papers { get; } = new();
        public List<QualityOption> Qualities { get; } = new();
        public List<ChoiceOption> ColorModels { get; } = new();
        public List<ChoiceOption> DuplexModes { get; } = new();
    }

    public sealed class PrintJobOptions
    {
        public string PrinterName { get; init; } = "";
        public string JobTitle { get; init; } = "LuxoraView";
        public int Copies { get; init; } = 1;
        public string? Media { get; init; }
        public bool Landscape { get; init; }
        public bool FitToPage { get; init; } = true;
        public QualityOption? Quality { get; init; }
        public ChoiceOption? ColorModel { get; init; }
        public ChoiceOption? Duplex { get; init; }
    }

    public static PaperOption DefaultA4 => new("A4", "A4 (21,0 × 29,7 cm)", 210.0, 297.0, true);

    /// <summary>Sind CUPS-Kommandozeilenwerkzeuge (<c>lp</c> und <c>lpstat</c>) verfügbar?</summary>
    public static bool IsAvailable => HostCommand.Exists("lp") && HostCommand.Exists("lpstat");

    /// <summary>Kann ein externes Drucker-Konfigurationswerkzeug oder die CUPS-Weboberfläche geöffnet werden?</summary>
    public static bool CanOpenPrinterSettings => HostCommand.Exists("system-config-printer") || IsAvailable;

    /// <summary>Öffnet <c>system-config-printer</c> oder die lokale CUPS-Weboberfläche.</summary>
    public static bool OpenPrinterSettings(string? printerName = null)
    {
        if (HostCommand.Exists("system-config-printer") && HostCommand.Start("system-config-printer"))
            return true;
        if (!IsAvailable) return false;
        var url = string.IsNullOrWhiteSpace(printerName)
            ? "http://localhost:631/printers/"
            : $"http://localhost:631/printers/{Uri.EscapeDataString(printerName)}";
        return Proc.Open(url);
    }

    /// <summary>Ermittelt alle eingerichteten CUPS-Drucker (<c>lpstat -e</c>) sowie den Standarddrucker (<c>lpstat -d</c>).</summary>
    public static async Task<List<PrinterInfo>> GetPrintersAsync(CancellationToken ct = default)
    {
        var result = new List<PrinterInfo>();
        if (!IsAvailable) return result;

        string? defaultPrinter = null;
        try
        {
            var (code, stdout, _) = await HostCommand.RunAsync("lpstat", new[] { "-d" }, ct: ct);
            if (code == 0 && !string.IsNullOrWhiteSpace(stdout))
                defaultPrinter = ParseDefaultPrinter(stdout);
        }
        catch { }

        var names = new List<string>();
        try
        {
            var (code, stdout, _) = await HostCommand.RunAsync("lpstat", new[] { "-e" }, ct: ct);
            if (code == 0)
            {
                foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var name = line.Trim();
                    if (name.Length > 0 && !names.Contains(name, StringComparer.Ordinal))
                        names.Add(name);
                }
            }
        }
        catch { }

        // Fallback für ältere CUPS-Versionen ohne -e
        if (names.Count == 0)
        {
            try
            {
                var (code, stdout, _) = await HostCommand.RunAsync("lpstat", new[] { "-a" }, ct: ct);
                if (code == 0)
                {
                    foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var sp = line.IndexOf(' ');
                        var name = (sp > 0 ? line[..sp] : line).Trim();
                        if (name.Length > 0 && !names.Contains(name, StringComparer.Ordinal))
                            names.Add(name);
                    }
                }
            }
            catch { }
        }

        foreach (var name in names)
            result.Add(new PrinterInfo(name, string.Equals(name, defaultPrinter, StringComparison.Ordinal)));

        return result;
    }

    /// <summary>Liest die Druckeroptionen über <c>lpoptions -p &lt;name&gt; -l</c> aus.</summary>
    public static async Task<PrinterOptions> GetPrinterOptionsAsync(string printerName, CancellationToken ct = default)
    {
        var opts = new PrinterOptions();
        if (string.IsNullOrWhiteSpace(printerName) || !HostCommand.Exists("lpoptions"))
        {
            opts.Papers.Add(DefaultA4);
            return opts;
        }

        try
        {
            var (code, stdout, _) = await HostCommand.RunAsync("lpoptions", new[] { "-p", printerName, "-l" }, ct: ct);
            if (code == 0 && !string.IsNullOrWhiteSpace(stdout))
                ParseLpOptions(stdout, opts);
        }
        catch { }

        if (opts.Papers.Count == 0)
            opts.Papers.Add(DefaultA4);

        return opts;
    }

    /// <summary>Sendet eine PDF-Datei per <c>lp</c> an CUPS.</summary>
    public static async Task PrintPdfAsync(string pdfPath, PrintJobOptions job, CancellationToken ct = default)
    {
        if (!IsAvailable)
            throw new InvalidOperationException(Loc.T("Kein CUPS-Druckdienst gefunden."));
        if (string.IsNullOrWhiteSpace(job.PrinterName))
            throw new InvalidOperationException(Loc.T("Kein Drucker ausgewählt."));
        if (!File.Exists(pdfPath))
            throw new FileNotFoundException(Loc.T("Druckdatei nicht gefunden."), pdfPath);

        var args = new List<string>
        {
            "-d", job.PrinterName,
            "-n", Math.Clamp(job.Copies, 1, 999).ToString(CultureInfo.InvariantCulture)
        };

        if (!string.IsNullOrWhiteSpace(job.JobTitle))
        {
            args.Add("-t");
            args.Add(job.JobTitle);
        }
        if (!string.IsNullOrWhiteSpace(job.Media))
        {
            args.Add("-o");
            args.Add("media=" + job.Media);
        }
        if (job.FitToPage)
        {
            args.Add("-o");
            args.Add("fit-to-page");
        }
        if (job.Landscape)
        {
            args.Add("-o");
            args.Add("landscape");
        }
        if (job.Quality != null)
        {
            args.Add("-o");
            args.Add($"{job.Quality.OptionKey}={job.Quality.CupsValue}");
        }
        if (job.ColorModel != null)
        {
            args.Add("-o");
            args.Add($"{job.ColorModel.OptionKey}={job.ColorModel.CupsValue}");
        }
        if (job.Duplex != null)
        {
            args.Add("-o");
            args.Add($"{job.Duplex.OptionKey}={job.Duplex.CupsValue}");
        }

        args.Add("--");
        args.Add(pdfPath);

        var (code, _, stderr) = await HostCommand.RunAsync("lp", args, ct: ct);
        if (code != 0)
        {
            var msg = string.IsNullOrWhiteSpace(stderr)
                ? Loc.F("CUPS meldete Fehlercode {0}.", code)
                : stderr.Trim();
            throw new InvalidOperationException(msg);
        }
    }

    // ---------------------------------------------------------------- Parsing
    internal static string? ParseDefaultPrinter(string stdout)
    {
        foreach (var rawLine in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = rawLine.LastIndexOf(':');
            if (colon < 0 || colon >= rawLine.Length - 1) continue;
            var val = rawLine[(colon + 1)..].Trim();
            if (val.Length > 0 && !val.Contains(' '))
                return val;
        }
        return null;
    }

    internal static void ParseLpOptions(string stdout, PrinterOptions opts)
    {
        var seenPapers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenQualities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = rawLine.IndexOf(':');
            if (colon <= 0) continue;

            var header = rawLine[..colon].Trim();
            var slash = header.IndexOf('/');
            var key = (slash >= 0 ? header[..slash] : header).Trim();
            var valuesPart = rawLine[(colon + 1)..].Trim();
            if (valuesPart.Length == 0) continue;

            var tokens = valuesPart.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (key.Equals("PageSize", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("media", StringComparison.OrdinalIgnoreCase))
            {
                if (opts.Papers.Count > 0) continue; // erste passende Option bevorzugen (PageSize vor media)
                foreach (var tok in tokens)
                {
                    bool isDef = tok.StartsWith('*');
                    var val = isDef ? tok[1..] : tok;
                    if (string.IsNullOrWhiteSpace(val) || val.StartsWith("Custom.", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (TryParsePaper(val, isDef, out var paper) && seenPapers.Add(paper.CupsName))
                        opts.Papers.Add(paper);
                }
            }
            else if (key.Equals("Resolution", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("OutputResolution", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("print-quality", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("cupsPrintQuality", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("Quality", StringComparison.OrdinalIgnoreCase))
            {
                if (opts.Qualities.Count > 0) continue;
                foreach (var tok in tokens)
                {
                    bool isDef = tok.StartsWith('*');
                    var val = isDef ? tok[1..] : tok;
                    if (string.IsNullOrWhiteSpace(val)) continue;
                    var q = ParseQuality(key, val, isDef);
                    if (seenQualities.Add(q.Label))
                        opts.Qualities.Add(q);
                }
            }
            else if (key.Equals("ColorModel", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("print-color-mode", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("ColorMode", StringComparison.OrdinalIgnoreCase))
            {
                if (opts.ColorModels.Count > 0) continue;
                foreach (var tok in tokens)
                {
                    bool isDef = tok.StartsWith('*');
                    var val = isDef ? tok[1..] : tok;
                    if (string.IsNullOrWhiteSpace(val)) continue;
                    opts.ColorModels.Add(new ChoiceOption(key, val, FormatColorModelLabel(val), isDef));
                }
            }
            else if (key.Equals("Duplex", StringComparison.OrdinalIgnoreCase) ||
                     key.Equals("sides", StringComparison.OrdinalIgnoreCase))
            {
                if (opts.DuplexModes.Count > 0) continue;
                foreach (var tok in tokens)
                {
                    bool isDef = tok.StartsWith('*');
                    var val = isDef ? tok[1..] : tok;
                    if (string.IsNullOrWhiteSpace(val)) continue;
                    opts.DuplexModes.Add(new ChoiceOption(key, val, FormatDuplexLabel(val), isDef));
                }
            }
        }
    }

    private static bool TryParsePaper(string cupsName, bool isDefault, out PaperOption paper)
    {
        bool borderless = false;
        var clean = cupsName;
        foreach (var suffix in new[] { ".Borderless", ".FullBleed", ".FB", ".Transverse" })
        {
            if (clean.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                if (!suffix.Equals(".Transverse", StringComparison.OrdinalIgnoreCase))
                    borderless = true;
                clean = clean[..^suffix.Length];
            }
        }

        double wMm = 0, hMm = 0;
        string displayName = clean;

        // 1) PWG/IPP-Format, z. B. iso_a4_210x297mm, na_letter_8.5x11in, oe_photo-4x6_4x6in
        var m = PwgSizeRegex().Match(clean);
        if (m.Success)
        {
            double w = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            double h = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            double factor = m.Groups[3].Value.Equals("in", StringComparison.OrdinalIgnoreCase) ? 25.4 : 1.0;
            wMm = w * factor;
            hMm = h * factor;
            displayName = FriendlyPwgName(clean);
        }
        else if (KnownPapersMm.TryGetValue(clean, out var known))
        {
            wMm = known.W;
            hMm = known.H;
            displayName = known.Display;
        }
        else
        {
            paper = DefaultA4;
            return false;
        }

        if (wMm <= 5 || hMm <= 5)
        {
            paper = DefaultA4;
            return false;
        }

        // Immer Hochformat-Grundmaß (W <= H)
        if (wMm > hMm) (wMm, hMm) = (hMm, wMm);

        string cm = $"{wMm / 10.0:0.0} × {hMm / 10.0:0.0} cm";
        string bl = borderless ? $" {Loc.T("randlos")}" : "";
        string label = string.IsNullOrEmpty(displayName) ? $"{cm}{bl}" : $"{displayName}{bl} ({cm})";
        paper = new PaperOption(cupsName, label, wMm, hMm, isDefault);
        return true;
    }

    private static string FriendlyPwgName(string pwg)
    {
        var parts = pwg.Split('_');
        if (parts.Length >= 2)
        {
            var mid = parts[1].ToUpperInvariant();
            if (mid is "A3" or "A4" or "A5" or "A6" or "B4" or "B5" or "B6" or "C5" or "C6" or "DL")
                return mid;
            if (mid == "LETTER") return "Letter";
            if (mid == "LEGAL") return "Legal";
            if (mid == "EXECUTIVE") return "Executive";
            if (mid == "LEDGER" || mid == "TABLOID") return "Tabloid";
            return parts[1].Replace('-', ' ');
        }
        return pwg;
    }

    private static QualityOption ParseQuality(string key, string val, bool isDefault)
    {
        var m = DpiRegex().Match(val);
        if (m.Success)
        {
            int rx = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int ry = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : rx;
            string label = rx == ry ? $"{rx} dpi" : $"{rx} × {ry} dpi";
            return new QualityOption(key, val, label, Math.Max(rx, ry), isDefault);
        }

        return val.ToLowerInvariant() switch
        {
            "3" or "draft" or "fast" => new QualityOption(key, val, Loc.T("Entwurf"), 150, isDefault),
            "4" or "normal" or "standard" => new QualityOption(key, val, Loc.T("Normal"), 300, isDefault),
            "5" or "high" or "best" or "photo" => new QualityOption(key, val, Loc.T("Hoch"), 600, isDefault),
            _ => new QualityOption(key, val, val, 300, isDefault)
        };
    }

    private static string FormatColorModelLabel(string val) => val.ToLowerInvariant() switch
    {
        "rgb" or "srgb" or "color" or "cmyk" or "cmy" => Loc.T("Farbe") + $" ({val})",
        "gray" or "grayscale" or "grey" or "monochrome" or "kgray" or "black" => Loc.T("Graustufen"),
        "auto" => Loc.T("Automatisch"),
        _ => val
    };

    private static string FormatDuplexLabel(string val) => val.ToLowerInvariant() switch
    {
        "none" or "one-sided" or "off" => Loc.T("Einseitig"),
        "duplexnotumble" or "two-sided-long-edge" => Loc.T("Beidseitig (lange Kante)"),
        "duplextumble" or "two-sided-short-edge" => Loc.T("Beidseitig (kurze Kante)"),
        _ => val
    };

    private static readonly Dictionary<string, (double W, double H, string Display)> KnownPapersMm = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A3"] = (297, 420, "A3"),
        ["A4"] = (210, 297, "A4"),
        ["A5"] = (148, 210, "A5"),
        ["A6"] = (105, 148, "A6"),
        ["B4"] = (250, 353, "B4"),
        ["B5"] = (176, 250, "B5"),
        ["JISB5"] = (182, 257, "JIS B5"),
        ["Letter"] = (215.9, 279.4, "Letter"),
        ["Legal"] = (215.9, 355.6, "Legal"),
        ["Executive"] = (184.15, 266.7, "Executive"),
        ["Tabloid"] = (279.4, 431.8, "Tabloid"),
        ["Ledger"] = (279.4, 431.8, "Ledger"),
        ["Statement"] = (139.7, 215.9, "Statement"),
        ["Folio"] = (215.9, 330.2, "Folio"),
        ["4x6"] = (101.6, 152.4, "Foto 10 × 15"),
        ["Photo4x6"] = (101.6, 152.4, "Foto 10 × 15"),
        ["10x15cm"] = (100, 150, "Foto 10 × 15"),
        ["5x7"] = (127, 177.8, "Foto 13 × 18"),
        ["Photo5x7"] = (127, 177.8, "Foto 13 × 18"),
        ["13x18cm"] = (130, 180, "Foto 13 × 18"),
        ["3.5x5"] = (88.9, 127, "Foto 9 × 13"),
        ["Photo3.5x5"] = (88.9, 127, "Foto 9 × 13"),
        ["9x13cm"] = (90, 130, "Foto 9 × 13"),
        ["8x10"] = (203.2, 254, "Foto 20 × 25"),
        ["Hagaki"] = (100, 148, "Hagaki"),
        ["Env10"] = (104.8, 241.3, "Umschlag #10"),
        ["EnvDL"] = (110, 220, "Umschlag DL"),
        ["EnvC5"] = (162, 229, "Umschlag C5"),
        ["EnvC6"] = (114, 162, "Umschlag C6"),
    };

    [GeneratedRegex(@"_(\d+(?:\.\d+)?)x(\d+(?:\.\d+)?)(mm|in)$", RegexOptions.IgnoreCase)]
    private static partial Regex PwgSizeRegex();

    [GeneratedRegex(@"(\d+)(?:x(\d+))?\s*dpi", RegexOptions.IgnoreCase)]
    private static partial Regex DpiRegex();
}
