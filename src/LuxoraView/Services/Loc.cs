using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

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

    /// <summary>setting: "auto" (Systemsprache; nicht unterstützte Sprachen → Englisch) oder ein Sprachcode.</summary>
    public static void Init(string? setting)
    {
        string code = string.IsNullOrWhiteSpace(setting) || setting == "auto"
            ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant()
            : setting.ToLowerInvariant();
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

    public static string T(string de)
    {
        if (_idx < 0 || string.IsNullOrEmpty(de)) return de;
        return LocTable.Map.TryGetValue(de, out var row) ? row[_idx] : de;
    }

    public static string F(string de, params object?[] args) => string.Format(T(de), args);

    // ---------------------------------------------------------------- XAML
    /// <summary>Übersetzt Titel, Texte, Inhalte und Tooltips im logischen Baum (nur feste, nicht gebundene Texte).</summary>
    public static void Apply(DependencyObject root)
    {
        if (_idx < 0) return;
        Walk(root);
    }

    private static void Walk(DependencyObject d)
    {
        Translate(d);
        foreach (var c in LogicalTreeHelper.GetChildren(d))
            if (c is DependencyObject child) Walk(child);
    }

    private static void Translate(DependencyObject d)
    {
        switch (d)
        {
            case Window w when !BindingOperations.IsDataBound(w, Window.TitleProperty):
                w.Title = T(w.Title); break;
            case TextBlock tb when !BindingOperations.IsDataBound(tb, TextBlock.TextProperty):
                tb.Text = T(tb.Text); break;
            case HeaderedContentControl hcc when hcc.Header is string hs && !BindingOperations.IsDataBound(hcc, HeaderedContentControl.HeaderProperty):
                hcc.Header = T(hs); break;
            case HeaderedItemsControl hic when hic.Header is string hs2 && !BindingOperations.IsDataBound(hic, HeaderedItemsControl.HeaderProperty):
                hic.Header = T(hs2); break;
        }
        if (d is ContentControl cc && cc.Content is string s && !BindingOperations.IsDataBound(cc, ContentControl.ContentProperty))
            cc.Content = T(s);
        if (d is FrameworkElement fe && fe.ToolTip is string tip && !BindingOperations.IsDataBound(fe, FrameworkElement.ToolTipProperty))
            fe.ToolTip = T(tip);
    }
}
