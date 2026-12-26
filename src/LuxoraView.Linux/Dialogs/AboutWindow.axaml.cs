using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using LuxoraView.Platform;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>„Über LuxoraView“: Logo, Version, Formate, Funktionen, verwendete Komponenten.</summary>
public partial class AboutWindow : Window
{
    private readonly string _versionText;

    public sealed record CreditItem(string Name, string Info);

    public AboutWindow()
    {
        InitializeComponent();
        Loc.Apply(this);

        var v = typeof(AboutWindow).Assembly.GetName().Version;
        _versionText = v == null ? "1.33" : $"{v.Major}.{v.Minor}";
        LblVersion.Text = Loc.F("Version {0}", _versionText);

        foreach (var f in new[]
        {
            "JPG", "PNG", "GIF", "WebP", "AVIF", "HEIC", "JXL", "TIFF", "BMP", "ICO", "SVG", "EPS", "PDF", "PSD",
            "APNG", "WebM", "RAW", "Affinity", "EXR", "HDR", "JP2", "TGA", "DDS", "PNM", "XCF", "PSB", "AI", "PS",
            "EMF/WMF", "JXR", "QOI", "PCX", "DPX", "FITS", "DICOM", "SGI", "XBM/XPM", "CUR", "HEIC (animiert)",
            "RAW (LibRaw, alle)"
        })
            Chips.Children.Add(MakeChip(f, accent: true));

        foreach (var f in new[]
        {
            Loc.T("Vorschauleiste"), Loc.T("Zoom & Verschieben"), Loc.T("Diashow"), Loc.T("Vergleichen"),
            Loc.T("Aussortieren"), Loc.T("HDR-Ansicht"), Loc.T("RAW-Entwicklung"), Loc.T("Farbmanagement (ICC)"),
            Loc.T("Drehen"), Loc.T("Drucken"), Loc.T("Mehrere Bilder drucken"), Loc.T("Scannen"),
            Loc.T("Texterkennung (OCR)"), Loc.T("Schwärzen"), Loc.T("Metadaten entfernen"), Loc.T("E-Mail"),
            Loc.T("Upload (Ordner, WebDAV, FTPS, SFTP)"), Loc.T("Dateizuordnungen")
        })
            Features.Children.Add(MakeChip(f, accent: false));

        Credits.ItemsSource = new[]
        {
            new CreditItem("Avalonia", Loc.T("Oberflächen-Framework (Plattformübergreifend) – MIT")),
            new CreditItem("SkiaSharp", Loc.T("2D-Grafik- und Bild-Rendering – MIT")),
            new CreditItem("Svg.Skia", Loc.T("SVG-Darstellung über Skia – MIT")),
            new CreditItem("Magick.NET / ImageMagick", Loc.T("Bildformate (WebP, AVIF, HEIC, JXL, PSD, EPS …) – Apache-2.0 / ImageMagick-Lizenz")),
            new CreditItem("LibRaw (System)", Loc.T("RAW-Entwicklung – LGPL 2.1 / CDDL (Systembibliothek)")),
            new CreditItem("FluentFTP", Loc.T("FTP/FTPS-Übertragung – MIT")),
            new CreditItem("SSH.NET", Loc.T("SFTP-Übertragung – MIT")),
            new CreditItem("FluentIcons", Loc.T("Symbole für die Oberfläche – MIT")),
            new CreditItem("Tesseract (optional)", Loc.T("Texterkennung (OCR) – Apache-2.0, separat installiert")),
            new CreditItem("Ghostscript (optional)", Loc.T("PDF, AI, PS und EPS in voller Auflösung – AGPL, separat installiert")),
        };

        LblSystem.Text = BuildSystemInfo();
    }

    private static string BuildSystemInfo()
    {
        var parts = new List<string>
        {
            RuntimeInformation.FrameworkDescription
        };

        var distro = ReadLinuxDistro();
        if (!string.IsNullOrWhiteSpace(distro))
            parts.Add(distro);
        else
            parts.Add(RuntimeInformation.OSDescription);

        parts.Add(RuntimeInformation.ProcessArchitecture.ToString());

        var pkg = PlatformPaths.IsFlatpak ? "Flatpak" : PlatformPaths.IsSnap ? "Snap" : "System";
        parts.Add(pkg);

        return string.Join(" · ", parts);
    }

    private static string? ReadLinuxDistro()
    {
        try
        {
            if (!File.Exists("/etc/os-release")) return null;
            string? pretty = null, name = null, version = null;
            foreach (var raw in File.ReadLines("/etc/os-release"))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                var idx = line.IndexOf('=');
                if (idx <= 0) continue;
                var key = line[..idx];
                var val = line[(idx + 1)..].Trim().Trim('"');
                switch (key)
                {
                    case "PRETTY_NAME": pretty = val; break;
                    case "NAME": name = val; break;
                    case "VERSION_ID": version = val; break;
                }
            }
            if (!string.IsNullOrWhiteSpace(pretty)) return pretty;
            if (!string.IsNullOrWhiteSpace(name)) return string.IsNullOrWhiteSpace(version) ? name : $"{name} {version}";
        }
        catch { }
        return null;
    }

    private static Border MakeChip(string text, bool accent)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3, 10, 4),
            Margin = new Thickness(0, 0, 6, 6),
            Background = accent
                ? new SolidColorBrush(Color.FromArgb(0x33, 0x5B, 0x8C, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = accent
                ? new SolidColorBrush(Color.FromArgb(0x66, 0x5B, 0x8C, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = 12 }
        };
    }

    private static string? FindLicenseDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(PlatformPaths.AppDir, "licenses"),
            "/usr/share/licenses/luxoraview",
            "/app/share/licenses/luxoraview",
            "/app/share/licenses"
        };
        return candidates.FirstOrDefault(Directory.Exists);
    }

    private async void OnLicenses(object? sender, RoutedEventArgs e)
    {
        try
        {
            var dir = FindLicenseDirectory();
            if (dir != null && Proc.Open(dir)) return;
            await Msg.ShowAsync(this, Loc.T("Der Ordner „licenses“ wurde nicht gefunden."), "LuxoraView", MsgButtons.Ok, MsgIcon.Info);
        }
        catch (Exception ex)
        {
            await Msg.ShowAsync(this, ex.Message, "LuxoraView", MsgButtons.Ok, MsgIcon.Warning);
        }
    }

    private async void OnCopyInfo(object? sender, RoutedEventArgs e)
    {
        try
        {
            var cb = TopLevel.GetTopLevel(this)?.Clipboard;
            if (cb != null)
            {
                await cb.SetTextAsync($"LuxoraView {_versionText} · {LblSystem.Text}");
                if (sender is Button b) b.Content = Loc.T("Kopiert ✔");
            }
        }
        catch { }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
