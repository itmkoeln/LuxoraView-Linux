using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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

        foreach (var f in new[] { "JPG", "PNG", "GIF", "WebP", "AVIF", "HEIC", "JXL", "TIFF", "BMP", "ICO", "SVG", "EPS", "PDF", "PSD", "APNG", "WebM", "RAW", "Affinity", "EXR", "HDR", "JP2", "TGA", "DDS", "PNM", "XCF", "PSB", "AI", "PS", "EMF/WMF", "JXR", "QOI", "PCX", "DPX", "FITS", "DICOM", "SGI", "XBM/XPM", "CUR", "HEIC (animiert)", "RAW (LibRaw, alle)" })
            Chips.Children.Add(MakeChip(f, accent: true));

        foreach (var f in new[]
        {
            Loc.T("Vorschauleiste"), Loc.T("Zoom & Verschieben"), Loc.T("Diashow"), Loc.T("Drehen"), Loc.T("Drucken"), Loc.T("Mehrere Bilder drucken"), Loc.T("Aussortieren"),
            Loc.T("Scannen"), Loc.T("Texterkennung (OCR)"), Loc.T("Schwärzen"), Loc.T("Metadaten entfernen"),
            Loc.T("E-Mail"), Loc.T("Upload (UNC, WebDAV, FTPS, SFTP)"), Loc.T("Dateizuordnungen")
        })
            Features.Children.Add(MakeChip(f, accent: false));

        Credits.ItemsSource = new[]
        {
            new CreditItem("Magick.NET / ImageMagick", Loc.T("Bildformate (WebP, AVIF, HEIC, JXL, PSD, EPS …) – Apache-2.0 / ImageMagick-Lizenz")),
            new CreditItem("LibRaw 0.22.3", Loc.T("RAW-Entwicklung – LGPL 2.1 / CDDL, als austauschbare DLL")),
            new CreditItem("SharpVectors", Loc.T("SVG-Darstellung – BSD-3-Clause")),
            new CreditItem("FluentFTP", Loc.T("FTP/FTPS-Übertragung – MIT")),
            new CreditItem("SSH.NET", Loc.T("SFTP-Übertragung – MIT")),
            new CreditItem("Microsoft WebView2", Loc.T("Wiedergabe animierter AVIF-Dateien")),
            new CreditItem("Ghostscript (optional)", Loc.T("PDF, AI, PS und EPS in voller Auflösung – AGPL, separat installiert")),
        };

        LblSystem.Text = $"{RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSDescription} · {RuntimeInformation.ProcessArchitecture}";
    }

    private static Border MakeChip(string text, bool accent)
    {
        return new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 3, 10, 4),
            Margin = new Thickness(0, 0, 6, 6),
            Background = accent ? new SolidColorBrush(Color.FromArgb(0x33, 0x5B, 0x8C, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = accent ? new SolidColorBrush(Color.FromArgb(0x66, 0x5B, 0x8C, 0xFF)) : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = text, FontSize = 12 }
        };
    }

    private void OnLicenses(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "licenses");
            if (Directory.Exists(dir)) Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            else MessageBox.Show(this, Loc.T("Der Ordner „licenses“ wurde nicht gefunden."), "LuxoraView", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "LuxoraView", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OnCopyInfo(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText($"LuxoraView {_versionText} · {LblSystem.Text}");
            if (sender is Button b) b.Content = Loc.T("Kopiert ✔");
        }
        catch { }
    }
}
