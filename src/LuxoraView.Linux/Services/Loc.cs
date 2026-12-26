using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace LuxoraView.Services;

/// <summary>
/// Oberflächen-Lokalisierung (Deutsch = Quellsprache, dazu Englisch, Französisch, Spanisch, Italienisch).
/// Code-Texte laufen über <see cref="T"/>/<see cref="F"/>, XAML-Texte werden mit <see cref="Apply"/> nach dem Laden übersetzt.
/// </summary>
public static class Loc
{
    public static readonly (string Code, string Name)[] Languages =
    {
        ("de", "Deutsch"), ("en", "English"), ("fr", "Français"), ("es", "Español"), ("it", "Italiano")
    };

    public static string Code { get; private set; } = "de";
    private static int _idx = -1;     // Index in der Übersetzungszeile (en=0, fr=1, es=2, it=3), -1 = Deutsch

    /// <summary>setting: "auto" (Systemsprache aus LANG/LC_*; nicht unterstützte Sprachen → Englisch) oder ein Sprachcode.</summary>
    public static void Init(string? setting)
    {
        string code = string.IsNullOrWhiteSpace(setting) || setting == "auto" ? SystemLanguage() : setting.ToLowerInvariant();
        if (!Languages.Any(l => l.Code == code)) code = "en";
        Code = code;
        _idx = code switch { "en" => 0, "fr" => 1, "es" => 2, "it" => 3, _ => -1 };
        try
        {
            var ci = new CultureInfo(code);
            CultureInfo.CurrentUICulture = ci;
            CultureInfo.DefaultThreadCurrentUICulture = ci;
        }
        catch { }
    }

    private static string SystemLanguage()
    {
        // LANGUAGE (Prioritätenliste) > LC_ALL > LC_MESSAGES > LANG, z. B. "de_DE.UTF-8"
        foreach (var v in new[] { "LANGUAGE", "LC_ALL", "LC_MESSAGES", "LANG" })
        {
            var s = Environment.GetEnvironmentVariable(v);
            if (string.IsNullOrWhiteSpace(s) || s is "C" or "POSIX" || s.StartsWith("C.", StringComparison.Ordinal)) continue;
            var first = s.Split(':')[0];
            if (first.Length >= 2) return first[..2].ToLowerInvariant();
        }
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
    }

    public static string T(string de)
    {
        if (_idx < 0 || string.IsNullOrEmpty(de)) return de;
        if (LocTable.Map.TryGetValue(de, out var row)) return row[_idx];
        return LocTableLinux.Map.TryGetValue(de, out row) ? row[_idx] : de;
    }

    public static string F(string de, params object?[] args) => string.Format(T(de), args);

    // ---------------------------------------------------------------- XAML
    /// <summary>Übersetzt Titel, Texte, Inhalte, Watermarks und Tooltips im logischen Baum (nur feste, nicht gebundene Texte).</summary>
    public static void Apply(ILogical root)
    {
        if (_idx < 0) return;
        Walk(root);
    }

    private static void Walk(ILogical d)
    {
        Translate(d);
        foreach (var c in d.LogicalChildren.ToList()) Walk(c);
        // Menüs/ContextMenus hängen nicht immer im logischen Baum
        if (d is Control { ContextMenu: { } cm }) Walk(cm);
        if (d is Button { Flyout: MenuFlyout mf })
            foreach (var it in mf.Items.OfType<ILogical>()) Walk(it);
    }

    private static void Translate(ILogical d)
    {
        switch (d)
        {
            case Window w when w.Title is { } t && !IsBound(w, Window.TitleProperty):
                w.Title = T(t); break;
            case TextBlock tb when tb.Text is { } tt && tb.Inlines is not { Count: > 0 } && !IsBound(tb, TextBlock.TextProperty):
                tb.Text = T(tt); break;
            case HeaderedContentControl hcc when hcc.Header is string hs && !IsBound(hcc, HeaderedContentControl.HeaderProperty):
                hcc.Header = T(hs); break;
            case HeaderedItemsControl hic when hic.Header is string hs2 && !IsBound(hic, HeaderedItemsControl.HeaderProperty):
                hic.Header = T(hs2); break;
            case TextBox tbx when tbx.Watermark is { } wm:
                tbx.Watermark = T(wm); break;
        }
        if (d is ContentControl cc && cc.Content is string s && !IsBound(cc, ContentControl.ContentProperty))
            cc.Content = T(s);
        if (d is Control c && ToolTip.GetTip(c) is string tip)
            ToolTip.SetTip(c, T(tip));
    }

    /// <summary>
    /// Avalonia kennt kein BindingOperations.IsDataBound. Gebundene Texte werden geschützt, indem nur Texte übersetzt werden,
    /// die als Schlüssel in der Tabelle stehen (gebundene Laufzeitwerte wie Dateinamen stehen dort nicht).
    /// </summary>
    private static bool IsBound(AvaloniaObject o, AvaloniaProperty p) =>
        o.GetValue(p) is not string s || (!LocTable.Map.ContainsKey(s) && !LocTableLinux.Map.ContainsKey(s));
}
