using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using LuxoraView.Services;
using LuxoraView.Views;

namespace LuxoraView.Dialogs;

/// <summary>
/// HDR-Ansicht unter Linux (Avalonia/CPU-Tone-Mapping statt Direct3D 11): rendert lineare Daten aus <see cref="HdrDecoder"/>
/// mit weichem Filmic/Reinhard-Tone-Mapping. Bedienung: Mausrad = Zoom, Ziehen = Verschieben, Pfeiltasten = Bild wechseln,
/// Auf/Ab = Belichtung (EV), [ ] = SDR-Weißpegel, 0 = Einpassen, 1 = 100 %, F11 = Vollbild, Esc = zurück.
/// </summary>
public sealed class HdrWindow : Window
{
    private const int LinLutSize = 4096;
    private static readonly float[] SrgbToLinear = BuildSrgbToLinear();
    private static readonly byte[] LinearToSrgb = BuildLinearToSrgb();

    private readonly IReadOnlyList<string> _files;
    private readonly ImageCanvas _canvas = new() { AllowUpscaleToFit = true, Background = Brushes.Black };
    private readonly TextBlock _statusBar = new();
    private readonly TextBlock _overlayMsg = new();
    private CancellationTokenSource? _cts;
    private int _index;
    private int _loadVersion;
    private string _status = "";
    private bool _fullscreen;

    private double _exposureEv;
    private double _sdrWhiteNits = 203;
    private ImageOps.Pixels? _srcPixels;
    private bool _srcLinear;

    public int LastIndex => _index;

    public HdrWindow(IReadOnlyList<string> files, int startIndex)
    {
        _files = files;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, files.Count - 1));

        var c = SettingsStore.Current;
        _sdrWhiteNits = Math.Clamp(c.HdrSdrWhiteNits, 80, 480);
        _exposureEv = Math.Clamp(c.HdrExposureEv, -4, 4);

        Background = Brushes.Black;
        Width = 1200;
        Height = 800;
        WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = "LuxoraView – HDR";

        _overlayMsg.Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xCE, 0xDC));
        _overlayMsg.FontSize = 15;
        _overlayMsg.HorizontalAlignment = HorizontalAlignment.Center;
        _overlayMsg.VerticalAlignment = VerticalAlignment.Center;
        _overlayMsg.TextWrapping = TextWrapping.Wrap;
        _overlayMsg.Margin = new Thickness(24);
        _overlayMsg.IsHitTestVisible = false;

        var viewArea = new Grid();
        viewArea.Children.Add(_canvas);
        viewArea.Children.Add(_overlayMsg);

        _statusBar.Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA0, 0xB2));
        _statusBar.FontSize = 12;
        _statusBar.Margin = new Thickness(12, 6, 12, 6);
        _statusBar.TextTrimming = TextTrimming.CharacterEllipsis;
        var bar = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1D, 0x1F, 0x26)),
            Child = _statusBar
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition(1, GridUnitType.Star));
        root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        root.Children.Add(viewArea);
        Grid.SetRow(bar, 1);
        root.Children.Add(bar);
        Content = root;

        _canvas.ZoomChanged += UpdateChrome;

        Opened += async (_, _) =>
        {
            Focus();
            await LoadAsync();
        };

        Closed += (_, _) =>
        {
            _cts?.Cancel();
            var s = SettingsStore.Current;
            s.HdrSdrWhiteNits = _sdrWhiteNits;
            s.HdrExposureEv = _exposureEv;
            try { SettingsStore.Save(); } catch { }
        };
    }

    private async Task LoadAsync()
    {
        if (_files.Count == 0) return;
        int ver = ++_loadVersion;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        var path = _files[_index];
        _status = Loc.T("Lädt …");
        _overlayMsg.Text = _status;
        UpdateChrome();

        try
        {
            var result = await Task.Run(() =>
            {
                var (bmp, linear) = HdrDecoder.Decode(path, cts.Token);
                cts.Token.ThrowIfCancellationRequested();
                var px = ImageOps.ToPixels(bmp);
                var mapped = ToneMapToBitmap(px, linear, _exposureEv, _sdrWhiteNits);
                return (px, linear, mapped);
            }, cts.Token);

            if (ver != _loadVersion || cts.IsCancellationRequested) return;
            _srcPixels = result.px;
            _srcLinear = result.linear;
            _status = "";
            _overlayMsg.Text = "";
            _canvas.SetImage(result.mapped, resetView: true);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (ver != _loadVersion) return;
            _srcPixels = null;
            _canvas.Clear();
            _status = Loc.T("Fehler: ") + ex.Message;
            _overlayMsg.Text = _status;
        }
        UpdateChrome();
    }

    private void ReRenderToneMap()
    {
        if (_srcPixels == null) return;
        var mapped = ToneMapToBitmap(_srcPixels, _srcLinear, _exposureEv, _sdrWhiteNits);
        _canvas.SetImage(mapped, resetView: false);
        UpdateChrome();
    }

    private void UpdateChrome()
    {
        string name = _files.Count > 0 ? Path.GetFileName(_files[_index]) : "";
        string ev = $"{_exposureEv:+0.00;-0.00;0.00} EV";
        string white = $"{Math.Round(_sdrWhiteNits):0} Nit";
        string zoom = _canvas.HasContent ? $" · {_canvas.Zoom * 100:0} %" : "";
        string mode = Loc.T("Linux: weiches Tone-Mapping aktiv");

        Title = $"{name}  ·  {_index + 1}/{_files.Count}  ·  {ev}  ·  {Loc.T("SDR-Weiß")} {white}"
            + (_status.Length > 0 ? "  ·  " + _status : "");

        _statusBar.Text = $"{mode}  ·  {ev}  ·  {Loc.T("SDR-Weiß")} {white}{zoom}  ·  "
            + Loc.T("↑/↓ Belichtung · [/] SDR-Weiß · ←/→ Bild · 0 einpassen · 1 100 % · F11 Vollbild · Esc schließen");
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool handled = true;
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Right:
            case Key.PageDown:
            case Key.Space:
                if (_index < _files.Count - 1) { _index++; await LoadAsync(); }
                break;
            case Key.Left:
            case Key.PageUp:
                if (_index > 0) { _index--; await LoadAsync(); }
                break;
            case Key.Home:
                if (_index != 0) { _index = 0; await LoadAsync(); }
                break;
            case Key.End:
                if (_index != _files.Count - 1) { _index = _files.Count - 1; await LoadAsync(); }
                break;
            case Key.Up:
                _exposureEv = Math.Min(4, _exposureEv + 0.25);
                ReRenderToneMap();
                break;
            case Key.Down:
                _exposureEv = Math.Max(-4, _exposureEv - 0.25);
                ReRenderToneMap();
                break;
            case Key.OemCloseBrackets:
                _sdrWhiteNits = Math.Min(480, _sdrWhiteNits + 20);
                ReRenderToneMap();
                break;
            case Key.OemOpenBrackets:
                _sdrWhiteNits = Math.Max(80, _sdrWhiteNits - 20);
                ReRenderToneMap();
                break;
            case Key.D0:
            case Key.NumPad0:
            case Key.F:
                _canvas.FitToWindow();
                break;
            case Key.D1:
            case Key.NumPad1:
                _canvas.ActualSize();
                break;
            case Key.F11:
                ToggleFullscreen();
                break;
            default:
                handled = false;
                break;
        }
        e.Handled = handled;
    }

    private void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            SystemDecorations = SystemDecorations.None;
            WindowState = WindowState.FullScreen;
        }
        else
        {
            SystemDecorations = SystemDecorations.Full;
            WindowState = WindowState.Maximized;
        }
    }

    // ---------------------------------------------------------------- CPU Tone-Mapping (Filmic / Reinhard)
    private static Bitmap ToneMapToBitmap(ImageOps.Pixels src, bool linearInput, double exposureEv, double sdrWhiteNits)
    {
        int w = src.Width, h = src.Height;
        var inBuf = src.Bgra;
        var outBuf = new byte[inBuf.Length];

        // Belichtung in EV + SDR-Weißpegel (203 Nit = Referenz-SDR-Weiß)
        float gain = MathF.Pow(2f, (float)exposureEv) * (203f / MathF.Max(80f, (float)sdrWhiteNits));
        if (linearInput) gain *= (float)HdrDecoder.RawGain;

        const float Inv255 = 1f / 255f;
        const float LutMax = LinLutSize - 1;
        var s2l = SrgbToLinear;
        var l2s = LinearToSrgb;

        Parallel.For(0, h, y =>
        {
            int row = y * w * 4;
            int end = row + w * 4;
            if (linearInput)
            {
                for (int i = row; i < end; i += 4)
                {
                    float b = ToneMapFilmic(inBuf[i] * Inv255 * gain);
                    float g = ToneMapFilmic(inBuf[i + 1] * Inv255 * gain);
                    float r = ToneMapFilmic(inBuf[i + 2] * Inv255 * gain);
                    outBuf[i] = l2s[(int)(b * LutMax + 0.5f)];
                    outBuf[i + 1] = l2s[(int)(g * LutMax + 0.5f)];
                    outBuf[i + 2] = l2s[(int)(r * LutMax + 0.5f)];
                    outBuf[i + 3] = inBuf[i + 3];
                }
            }
            else
            {
                for (int i = row; i < end; i += 4)
                {
                    float b = ToneMapSoft(s2l[inBuf[i]] * gain);
                    float g = ToneMapSoft(s2l[inBuf[i + 1]] * gain);
                    float r = ToneMapSoft(s2l[inBuf[i + 2]] * gain);
                    outBuf[i] = l2s[(int)(b * LutMax + 0.5f)];
                    outBuf[i + 1] = l2s[(int)(g * LutMax + 0.5f)];
                    outBuf[i + 2] = l2s[(int)(r * LutMax + 0.5f)];
                    outBuf[i + 3] = inBuf[i + 3];
                }
            }
        });

        return ImageOps.FromBgra(outBuf, w, h);
    }

    /// <summary>ACES-Filmic-Kurve für lineare HDR/RAW-Daten mit weichem Lichter-Rolloff.</summary>
    private static float ToneMapFilmic(float x)
    {
        if (x <= 0f) return 0f;
        const float a = 2.51f, b = 0.03f, c = 2.43f, d = 0.59f, e = 0.14f;
        float v = (x * (a * x + b)) / (x * (c * x + d) + e);
        return v <= 0f ? 0f : (v >= 1f ? 1f : v);
    }

    /// <summary>Weiche Reinhard-Kurve mit Weißpunkt-Schulter für sRGB-Quellen, damit normale Belichtung (0 EV) neutral bleibt.</summary>
    private static float ToneMapSoft(float x)
    {
        if (x <= 0f) return 0f;
        // Bis ~0.75 linear nahezu unverändert, darüber sanfte Kompression statt hartem Abschneiden
        const float w2 = 4.0f; // Weißpunkt L_white = 2.0
        float v = x * (1f + x / w2) / (1f + x);
        return v <= 0f ? 0f : (v >= 1f ? 1f : v);
    }

    private static float[] BuildSrgbToLinear()
    {
        var lut = new float[256];
        for (int i = 0; i < 256; i++)
        {
            double s = i / 255.0;
            lut[i] = (float)(s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4));
        }
        return lut;
    }

    private static byte[] BuildLinearToSrgb()
    {
        var lut = new byte[LinLutSize];
        for (int i = 0; i < LinLutSize; i++)
        {
            double l = i / (double)(LinLutSize - 1);
            double s = l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1.0 / 2.4) - 0.055;
            lut[i] = (byte)Math.Clamp((int)Math.Round(s * 255.0), 0, 255);
        }
        return lut;
    }
}
