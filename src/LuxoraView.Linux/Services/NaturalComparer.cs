namespace LuxoraView.Services;

/// <summary>
/// Natürliche Sortierung wie Windows StrCmpLogicalW bzw. Nautilus/Dolphin ("Bild2" vor "Bild10"),
/// ohne Groß-/Kleinschreibung, kulturbewusst für Buchstaben.
/// </summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();

    public static int CompareStrings(string? x, string? y) => Instance.Compare(x, y);

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x == null) return -1;
        if (y == null) return 1;
        int i = 0, j = 0;
        var cmp = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (si < x.Length && x[si] == '0') si++;
                while (sj < y.Length && y[sj] == '0') sj++;
                int ei = si, ej = sj;
                while (ei < x.Length && char.IsDigit(x[ei])) ei++;
                while (ej < y.Length && char.IsDigit(y[ej])) ej++;
                int li = ei - si, lj = ej - sj;
                if (li != lj) return li.CompareTo(lj);
                int c = string.CompareOrdinal(x, si, y, sj, li);
                if (c != 0) return c;
                int zi = si - i, zj = sj - j;          // mehr führende Nullen zuerst
                if (zi != zj) return zj.CompareTo(zi);
                i = ei; j = ej;
            }
            else
            {
                int ei = i, ej = j;
                while (ei < x.Length && !char.IsDigit(x[ei])) ei++;
                while (ej < y.Length && !char.IsDigit(y[ej])) ej++;
                int c = cmp.Compare(x, i, ei - i, y, j, ej - j, System.Globalization.CompareOptions.IgnoreCase);
                if (c != 0) return c;
                i = ei; j = ej;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}
