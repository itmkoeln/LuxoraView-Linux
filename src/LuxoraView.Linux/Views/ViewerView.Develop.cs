using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LuxoraView.Services;

namespace LuxoraView.Views;

public partial class ViewerView
{
    private Border? _devPanel;
    private DispatcherTimer? _devTimer;
    private bool _devBuilding;
    private ComboBox? _devWb, _devHi;
    private Slider? _devTemp, _devEv;
    private CheckBox? _devAuto;
    private TextBlock? _devTempLbl, _devEvLbl;

    private bool IsRawCurrent => _nav.Current is { } p && FormatCatalog.Get(p)?.Kind == FormatKind.Raw;

    /// <summary>Öffnet die HDR-Ansicht für das aktuelle Bild; danach geht es dort weiter, wo man aufgehört hat.</summary>
    public async void OpenHdrView()
    {
        if (_nav.Count == 0 || _nav.Current == null) return;
        var win = new Dialogs.HdrWindow(_nav.Files.ToList(), Math.Max(0, _nav.Index));
        await ShowDialogOwnedAsync(win);
        int last = win.LastIndex;
        if (last >= 0 && last < _nav.Count && last != _nav.Index) await GoToAsync(last);
    }

    public void ToggleDevelopPanel()
    {
        if (!LibRawDecoder.IsAvailable) { ShowToast(Loc.T("Für die RAW-Entwicklung fehlt libraw.dll")); return; }
        if (!IsRawCurrent && (_devPanel == null || !_devPanel.IsVisible)) return;
        EnsureDevelopPanel();
        _devPanel!.IsVisible = !_devPanel.IsVisible;
    }

    private void EnsureDevelopPanel()
    {
        if (_devPanel != null) return;
        _devTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _devTimer.Tick += async (_, _) => { _devTimer.Stop(); await ApplyRawDevelopmentAsync(); };

        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = Loc.T("RAW-Entwicklung"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 8) });

        s.Children.Add(DevLabel(Loc.T("Weißabgleich")));
        _devWb = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _devWb.Items.Add(Loc.T("Standard (Tageslicht)"));
        _devWb.Items.Add(Loc.T("Kamera (wie aufgenommen)"));
        _devWb.SelectionChanged += (_, _) => DevChanged();
        s.Children.Add(_devWb);

        _devTempLbl = DevLabel("");
        s.Children.Add(_devTempLbl);
        _devTemp = new Slider { Minimum = -100, Maximum = 100, TickFrequency = 10, IsSnapToTickEnabled = false };
        _devTemp.ValueChanged += (_, _) => DevChanged();
        s.Children.Add(_devTemp);

        _devEvLbl = DevLabel("");
        s.Children.Add(_devEvLbl);
        _devEv = new Slider { Minimum = -3, Maximum = 3, TickFrequency = 0.1 };
        _devEv.ValueChanged += (_, _) => DevChanged();
        s.Children.Add(_devEv);

        s.Children.Add(DevLabel(Loc.T("Lichter")));
        _devHi = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var t in new[] { "Abschneiden", "Aufhellen", "Mischen", "Rekonstruieren" }) _devHi.Items.Add(Loc.T(t));
        _devHi.SelectionChanged += (_, _) => DevChanged();
        s.Children.Add(_devHi);

        _devAuto = new CheckBox { Content = Loc.T("Automatische Helligkeit"), Margin = new Thickness(0, 10, 0, 0) };
        _devAuto.Click += (_, _) => DevChanged();
        s.Children.Add(_devAuto);

        var reset = new Button { Content = Loc.T("Zurücksetzen"), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        reset.Click += (_, _) =>
        {
            var c = SettingsStore.Current;
            c.RawWhiteBalance = "default"; c.RawTemperature = 0; c.RawBrightEv = 0; c.RawHighlight = 0; c.RawAutoBright = true;
            LoadDevControls();
            DevChanged();
        };
        s.Children.Add(reset);
        s.Children.Add(new TextBlock
        {
            Text = Loc.T("Gilt für alle RAW-Bilder; die Datei bleibt unverändert."),
            Foreground = Brushes.Gray,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        });

        _devPanel = new Border
        {
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 64, 12, 0),
            Padding = new Thickness(14),
            Width = 280,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0x14, 0x16, 0x1C)),
            Child = s,
        };
        TextElement.SetForeground(_devPanel, Brushes.WhiteSmoke);
        LoadDevControls();
        Root.Children.Add(_devPanel);
    }

    private static TextBlock DevLabel(string t) => new() { Text = t, Foreground = Brushes.Gray, FontSize = 12, Margin = new Thickness(0, 8, 0, 3) };

    private void LoadDevControls()
    {
        _devBuilding = true;
        var c = SettingsStore.Current;
        _devWb!.SelectedIndex = c.RawWhiteBalance == "camera" ? 1 : 0;
        _devTemp!.Value = c.RawTemperature;
        _devEv!.Value = c.RawBrightEv;
        _devHi!.SelectedIndex = c.RawHighlight switch { 1 => 1, 2 => 2, 5 => 3, _ => 0 };
        _devAuto!.IsChecked = c.RawAutoBright;
        _devBuilding = false;
        UpdateDevLabels();
    }

    private void UpdateDevLabels()
    {
        _devTempLbl!.Text = Loc.F("Farbtemperatur: {0}", _devTemp!.Value.ToString("+0;-0;0"));
        _devEvLbl!.Text = Loc.F("Helligkeit: {0} EV", _devEv!.Value.ToString("+0.0;-0.0;0.0"));
    }

    private void DevChanged()
    {
        if (_devBuilding || _devWb == null || _devHi == null || _devTemp == null || _devEv == null || _devAuto == null) return;
        var c = SettingsStore.Current;
        c.RawWhiteBalance = _devWb.SelectedIndex == 1 ? "camera" : "default";
        c.RawTemperature = Math.Round(_devTemp.Value);
        c.RawBrightEv = Math.Round(_devEv.Value, 1);
        c.RawHighlight = _devHi.SelectedIndex switch { 1 => 1, 2 => 2, 3 => 5, _ => 0 };
        c.RawAutoBright = _devAuto.IsChecked == true;
        UpdateDevLabels();
        _devTimer!.Stop();
        _devTimer.Start();
    }

    /// <summary>Entwickelt das aktuelle RAW mit den neuen Einstellungen neu (Zoom und Ausschnitt bleiben).</summary>
    private async Task ApplyRawDevelopmentAsync()
    {
        try { SettingsStore.Save(); } catch { }
        foreach (var k in _preload.Keys.Where(k => FormatCatalog.Get(k)?.Kind == FormatKind.Raw).ToList())
        {
            _preload[k].Cts.Cancel();
            _preload.Remove(k);
        }
        if (!IsRawCurrent) return;
        var view = Surface.GetView();
        bool wasFit = Surface.IsFit;
        await ShowCurrentAsync();
        if (!wasFit) Surface.SetView(view.ZoomNorm, view.Focus);
    }
}
