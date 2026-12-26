using System.Text.RegularExpressions;
using System.Windows;

namespace LuxoraView.Services;

public enum RedactKind { Email, Phone, Address, Iban, Url, Custom, Manual }

public sealed class RedactItem
{
    public RedactKind Kind { get; init; }
    public string Text { get; init; } = "";
    public Rect Box { get; set; }
    public System.Windows.Shapes.Rectangle? Shape { get; set; }

    public string KindLabel => Kind switch
    {
        RedactKind.Email => Loc.T("E-Mail"),
        RedactKind.Phone => Loc.T("Telefon"),
        RedactKind.Address => Loc.T("Adresse"),
        RedactKind.Iban => "IBAN",
        RedactKind.Url => Loc.T("Web"),
        RedactKind.Custom => Loc.T("Begriff"),
        _ => Loc.T("Manuell")
    };

    public string Label => string.IsNullOrWhiteSpace(Text) ? $"{KindLabel} ({Box.X:0},{Box.Y:0})" : $"{KindLabel}: {Text}";
}

public sealed class DetectOptions
{
    public bool Email { get; set; } = true;
    public bool Phone { get; set; } = true;
    public bool Address { get; set; } = true;
    public bool Iban { get; set; } = true;
    public bool Url { get; set; }
    public string[] CustomTerms { get; set; } = Array.Empty<string>();
}

/// <summary>Findet Telefonnummern, E-Mail-Adressen, Adressen usw. im OCR-Ergebnis und liefert die zugehörigen Wortrechtecke.</summary>
public static class RedactionDetector
{
    private static readonly Regex EmailRx = new(@"[A-Za-z0-9._%+\-]+\s?@\s?[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex UrlRx = new(@"\b(?:https?://|www\.)\S+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex IbanRx = new(@"\b[A-Z]{2}\d{2}(?:\s?[A-Z0-9]{4}){2,7}(?:\s?[A-Z0-9]{1,4})?\b", RegexOptions.Compiled);
    private static readonly Regex PhoneRx = new(@"(?<![\w.])(?:\+\d{1,3}|\(?0\d{1,4}\)?)[\s\-./()]*\d[\d\s\-./()]{3,}\d(?!\w)", RegexOptions.Compiled);
    private static readonly Regex DateRx = new(@"^\d{1,2}\.\d{1,2}\.\d{2,4}$", RegexOptions.Compiled);

    private static readonly Regex StreetDeRx = new(
        @"\b[A-ZÄÖÜ][\wäöüß.\-]*(?:\s[A-ZÄÖÜ][\wäöüß.\-]*)?(?i:\s?(?:straße|strasse|str\.|weg|platz|allee|gasse|ring|damm|ufer|chaussee|steig|pfad))\s*\d{1,4}\s?[a-zA-Z]?\b",
        RegexOptions.Compiled);
    private static readonly Regex StreetEnRx = new(
        @"\b\d{1,5}\s+[A-Z][a-z]+(?:\s[A-Z][a-z]+)*\s(?:Street|St|Road|Rd|Avenue|Ave|Lane|Ln|Drive|Dr|Blvd)\b\.?",
        RegexOptions.Compiled);
    private static readonly Regex PostalRx = new(
        @"\b(?:D-)?\d{5}\s+[A-ZÄÖÜ][a-zäöüß]+(?:[\s\-][A-ZÄÖÜ][a-zäöüß]+)*", RegexOptions.Compiled);

    public static List<RedactItem> Detect(OcrOutcome ocr, DetectOptions o)
    {
        var items = new List<RedactItem>();

        foreach (var line in ocr.Lines)
        {
            if (line.Words.Count == 0) continue;
            // Wortoffsets in der mit Leerzeichen verbundenen Zeile
            var spans = new List<(int s, int e)>();
            int pos = 0;
            foreach (var w in line.Words) { spans.Add((pos, pos + w.Text.Length)); pos += w.Text.Length + 1; }
            var text = line.Text;

            if (o.Iban) Add(RedactKind.Iban, IbanRx);
            if (o.Email) Add(RedactKind.Email, EmailRx);
            if (o.Url) Add(RedactKind.Url, UrlRx);
            if (o.Address) { Add(RedactKind.Address, StreetDeRx); Add(RedactKind.Address, StreetEnRx); Add(RedactKind.Address, PostalRx); }
            if (o.Phone)
                Add(RedactKind.Phone, PhoneRx, m =>
                {
                    int digits = m.Value.Count(char.IsDigit);
                    return digits is >= 7 and <= 16 && !DateRx.IsMatch(m.Value.Trim());
                });
            foreach (var term in o.CustomTerms.Where(t => !string.IsNullOrWhiteSpace(t)))
                Add(RedactKind.Custom, new Regex(Regex.Escape(term.Trim()), RegexOptions.IgnoreCase));

            void Add(RedactKind kind, Regex rx, Func<Match, bool>? filter = null)
            {
                foreach (Match m in rx.Matches(text))
                {
                    if (!m.Success || m.Length < 3) continue;
                    if (filter != null && !filter(m)) continue;
                    var boxes = new List<Rect>();
                    for (int i = 0; i < spans.Count; i++)
                        if (spans[i].s < m.Index + m.Length && spans[i].e > m.Index) boxes.Add(line.Words[i].Box);
                    if (boxes.Count == 0) continue;
                    var r = boxes[0];
                    foreach (var b in boxes.Skip(1)) r.Union(b);
                    r.Inflate(3, 2);
                    if (items.Any(x => Overlap(x.Box, r) > 0.6)) continue;
                    items.Add(new RedactItem { Kind = kind, Text = m.Value.Trim(), Box = r });
                }
            }
        }
        return items;
    }

    private static double Overlap(Rect a, Rect b)
    {
        var i = Rect.Intersect(a, b);
        if (i.IsEmpty) return 0;
        double ia = i.Width * i.Height;
        double minArea = Math.Min(a.Width * a.Height, b.Width * b.Height);
        return minArea <= 0 ? 0 : ia / minArea;
    }
}
