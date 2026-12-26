using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    private Border? _infoPanel;
    private Canvas? _histCanvas;
    private StackPanel? _infoRows;
    private TextBlock? _warnText;
    private int _infoVersion;

    private bool InfoPanelVisible => _infoPanel is { Visibility: Visibility.Visible };

    public void ToggleInfoPanel()
    {
        EnsureInfoPanel();
        bool on = _infoPanel!.Visibility != Visibility.Visible;
        _infoPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        SettingsStore.Current.ShowInfoPanel = on;
        try { SettingsStore.Save(); } catch { }
        if (on) _ = RefreshInfoPanelAsync();
    }

    /// <summary>Beim Start: Panel wiederherstellen, wenn es zuletzt offen war.</summary>
    public void RestoreInfoPanel()
    {
        if (SettingsStore.Current.ShowInfoPanel) { EnsureInfoPanel(); _infoPanel!.Visibility = Visibility.Visible; _ = RefreshInfoPanelAsync(); }
    }

    private void EnsureInfoPanel()
    {
        if (_infoPanel != null) return;
        _histCanvas = new Canvas { Width = 280, Height = 90, ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)) };
        _warnText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2), FontSize = 12 };
        _infoRows = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

        var title = new TextBlock { Text = Loc.T("Histogramm und Bildinfo"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) };
        var stack = new StackPanel();
        stack.Children.Add(title); stack.Children.Add(_histCanvas); stack.Children.Add(_warnText); stack.Children.Add(_infoRows);

        _infoPanel = new Border
        {
            Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(12, 64, 0, 0), Padding = new Thickness(12),
            Width = 306, CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x16, 0x1C)),
            Child = stack,
        };
        TextElement.SetForeground(_infoPanel, Brushes.WhiteSmoke);
        Root.Children.Add(_infoPanel);
    }

    private sealed record HistData(int[] R, int[] G, int[] B, long Total, double HighPct, double LowPct);

    private async Task RefreshInfoPanelAsync()
    {
        if (!InfoPanelVisible) return;
        int ver = ++_infoVersion;
        var cur = _current;
        _infoRows!.Children.Clear();
        _histCanvas!.Children.Clear();
        _warnText!.Text = "";
        if (cur == null) return;

        AddRow(Loc.T("Datei"), System.IO.Path.GetFileName(cur.Path));
        if (cur.PixelWidth > 0) AddRow(Loc.T("Abmessungen"), $"{cur.PixelWidth} × {cur.PixelHeight} px  ({cur.PixelWidth * (double)cur.PixelHeight / 1e6:0.0} MP)");
        try { AddRow(Loc.T("Dateigröße"), FormatBytes(new FileInfo(cur.Path).Length)); } catch { }
        if (!string.IsNullOrEmpty(cur.FormatName)) AddRow(Loc.T("Format"), cur.FormatName + (string.IsNullOrEmpty(cur.BitDepthText) ? "" : "  ·  " + cur.BitDepthText));

        var hwnd = OwnerWindow is { } ow ? new System.Windows.Interop.WindowInteropHelper(ow).Handle : IntPtr.Zero;
        var path = cur.Path;
        var src = cur.First;

        var infoTask = Task.Run(() => (Info: PhotoInfo.Read(path), Lens: PhotoInfo.Lens(path), Profile: ColorManagement.MonitorProfilePath(hwnd)));
        Task<HistData?>? histTask = null;
        if (src != null)
        {
            histTask = src.IsFrozen ? Task.Run(() => ComputeHistogram(src)) : Task.FromResult(ComputeHistogram(src));
        }

        var (info, lens, profile) = await infoTask;
        if (ver != _infoVersion || !InfoPanelVisible) return;
        if (info.Taken != null) AddRow(Loc.T("Aufnahme"), info.Taken.Value.ToString("g"));
        if (info.Camera.Length > 0) AddRow(Loc.T("Kamera und Belichtung"), info.Camera);
        if (lens.Length > 0) AddRow(Loc.T("Objektiv"), lens);
        string mon = profile == null ? Loc.T("keins (sRGB angenommen)") : System.IO.Path.GetFileNameWithoutExtension(profile);
        AddRow(Loc.T("Monitorprofil"), mon + (SettingsStore.Current.ColorManage ? "" : "  (" + Loc.T("aus") + ")"));

        if (histTask == null) return;
        var h = await histTask;
        if (ver != _infoVersion || h == null || !InfoPanelVisible) return;
        DrawHistogram(h);
        var warns = new List<string>();
        if (h.HighPct >= 0.5) warns.Add(Loc.F("Lichter abgeschnitten: {0} % der Pixel", h.HighPct.ToString("0.#")));
        if (h.LowPct >= 0.5) warns.Add(Loc.F("Tiefen abgesoffen: {0} % der Pixel", h.LowPct.ToString("0.#")));
        if (warns.Count == 0) { _warnText!.Text = Loc.T("Belichtung unauffällig"); _warnText.Foreground = Brushes.LightGreen; }
        else { _warnText!.Text = string.Join("\n", warns); _warnText.Foreground = Brushes.Orange; }
    }

    private void AddRow(string label, string value)
    {
        var g = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var l = new TextBlock { Text = label, Foreground = Brushes.Gray, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        var v = new TextBlock { Text = value, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(v, 1);
        g.Children.Add(l); g.Children.Add(v);
        _infoRows!.Children.Add(g);
    }

    private static string FormatBytes(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.00} GB" : b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB" : $"{b / 1024.0:0} KB";

    private static HistData? ComputeHistogram(BitmapSource src)
    {
        try
        {
            BitmapSource s = src;
            int longest = Math.Max(src.PixelWidth, src.PixelHeight);
            if (longest > 640)
            {
                double f = 640.0 / longest;
                s = new TransformedBitmap(src, new ScaleTransform(f, f));
            }
            if (s.Format != PixelFormats.Bgra32) s = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int w = s.PixelWidth, hgt = s.PixelHeight, stride = w * 4;
            var buf = new byte[(long)stride * hgt];
            s.CopyPixels(buf, stride, 0);
            var r = new int[256]; var g = new int[256]; var b = new int[256];
            long total = 0, hi = 0, lo = 0;
            for (int i = 0; i + 3 < buf.Length; i += 4)
            {
                if (buf[i + 3] < 16) continue;                          // transparent ignorieren
                byte bl = buf[i], gr = buf[i + 1], rd = buf[i + 2];
                b[bl]++; g[gr]++; r[rd]++;
                total++;
                int mx = Math.Max(rd, Math.Max(gr, bl));
                if (mx >= 253) hi++;
                if (mx <= 2) lo++;
            }
            if (total == 0) return null;
            return new HistData(r, g, b, total, hi * 100.0 / total, lo * 100.0 / total);
        }
        catch { return null; }
    }

    private void DrawHistogram(HistData h)
    {
        var c = _histCanvas!;
        c.Children.Clear();
        // Skalierung: Spitzen an den Rändern (0 und 255) nicht den Rest platt drücken – 99,5-%-Wert der mittleren Bins
        var all = new List<int>(768);
        for (int i = 1; i < 255; i++) { all.Add(h.R[i]); all.Add(h.G[i]); all.Add(h.B[i]); }
        all.Sort();
        double top = Math.Max(1, all[(int)(all.Count * 0.995)]);
        void Layer(int[] bins, Color col)
        {
            var pts = new PointCollection { new Point(0, c.Height) };
            for (int i = 0; i < 256; i++)
            {
                double v = Math.Min(1, bins[i] / top);
                v = Math.Sqrt(v);
                pts.Add(new Point(i * (c.Width - 1) / 255.0, c.Height - v * (c.Height - 2)));
            }
            pts.Add(new Point(c.Width, c.Height));
            c.Children.Add(new Polygon { Points = pts, Fill = new SolidColorBrush(Color.FromArgb(0x70, col.R, col.G, col.B)) });
        }
        Layer(h.R, Color.FromRgb(255, 70, 70));
        Layer(h.G, Color.FromRgb(70, 220, 90));
        Layer(h.B, Color.FromRgb(80, 130, 255));
    }
}
