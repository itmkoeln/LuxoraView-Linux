using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LuxoraView.Rendering;
using LuxoraView.Services;

namespace LuxoraView.Dialogs;

/// <summary>
/// HDR-Ansicht: eigenes Fenster mit Direct3D-Renderer (scRGB, 16 Bit Fließkomma). Bei aktivem Windows-HDR werden Helligkeiten
/// über SDR-Weiß dargestellt, sonst wird weich in den normalen Bereich abgebildet. Bedienung: Mausrad = Zoom, Ziehen = Verschieben,
/// Pfeiltasten = Bild wechseln, Auf/Ab = Belichtung, [ ] = SDR-Weißpegel, 0 = Einpassen, 1 = 100 %, F11 = Vollbild, Esc = zurück.
/// </summary>
internal sealed class HdrWindow : Window
{
    private readonly IReadOnlyList<string> _files;
    private int _index;
    private readonly HdrHost _host = new();
    private CancellationTokenSource? _cts;
    private int _loadVersion;
    private string _status = "";
    private bool _fullscreen;

    public int LastIndex => _index;

    internal HdrWindow(IReadOnlyList<string> files, int startIndex)
    {
        _files = files;
        _index = Math.Clamp(startIndex, 0, Math.Max(0, files.Count - 1));
        Background = Brushes.Black;
        Width = 1200; Height = 800;
        WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = _host;
        Title = "LuxoraView – HDR";

        Loaded += async (_, _) =>
        {
            var src = PresentationSource.FromVisual(this);
            double sx = src?.CompositionTarget?.TransformToDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformToDevice.M22 ?? 1;
            int w = Math.Max(16, (int)(_host.ActualWidth * sx)), h = Math.Max(16, (int)(_host.ActualHeight * sy));
            if (!_host.StartRenderer(w, h))
            {
                MessageBox.Show(this, Loc.T("Die HDR-Ansicht konnte nicht gestartet werden:") + "\n" + _host.InitError, "LuxoraView", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }
            var c = SettingsStore.Current;
            _host.Renderer!.SdrWhiteNits = Math.Clamp(c.HdrSdrWhiteNits, 80, 480);
            _host.Renderer.ExposureEv = Math.Clamp(c.HdrExposureEv, -4, 4);
            _host.ViewChanged += UpdateTitle;
            await LoadAsync();
        };
        LocationChanged += (_, _) => { _host.Renderer?.RefreshDisplayInfo(); UpdateTitle(); };
        PreviewKeyDown += OnKey;
        Closed += (_, _) =>
        {
            _cts?.Cancel();
            var c = SettingsStore.Current;
            if (_host.Renderer != null) { c.HdrSdrWhiteNits = _host.Renderer.SdrWhiteNits; c.HdrExposureEv = _host.Renderer.ExposureEv; }
            try { SettingsStore.Save(); } catch { }
        };
    }

    private async Task LoadAsync()
    {
        var r = _host.Renderer;
        if (r == null || _files.Count == 0) return;
        int ver = ++_loadVersion;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        var path = _files[_index];
        _status = Loc.T("Lädt …");
        UpdateTitle();
        try
        {
            await Task.Run(() =>
            {
                var (bmp, linear) = HdrDecoder.Decode(path, cts.Token);
                if (cts.IsCancellationRequested || ver != _loadVersion) return;
                r.SetImage(bmp, linear, linear ? HdrDecoder.RawGain : 1.0);
            }, cts.Token);
            if (ver != _loadVersion) return;
            _status = "";
            r.Render();
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex)
        {
            if (ver != _loadVersion) return;
            _status = Loc.T("Fehler: ") + ex.Message;
        }
        UpdateTitle();
    }

    private void UpdateTitle()
    {
        var r = _host.Renderer;
        string name = _files.Count > 0 ? Path.GetFileName(_files[_index]) : "";
        string mode = r == null ? "" : r.HdrActive
            ? Loc.F("HDR an ({0} Nit, SDR-Weiß {1} Nit)", Math.Round(r.PeakNits), Math.Round(r.SdrWhiteNits))
            : Loc.T("HDR aus (SDR-Monitor oder Windows-HDR ausgeschaltet)");
        string ev = r == null ? "" : $"{r.ExposureEv:+0.00;-0.00;0.00} EV";
        Title = $"{name}  ·  {_index + 1}/{_files.Count}  ·  {mode}  ·  {ev}" + (_status.Length > 0 ? "  ·  " + _status : "");
    }

    private async void OnKey(object sender, KeyEventArgs e)
    {
        var r = _host.Renderer;
        if (r == null) return;
        bool handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Right: case Key.PageDown: case Key.Space:
                if (_index < _files.Count - 1) { _index++; await LoadAsync(); } break;
            case Key.Left: case Key.PageUp:
                if (_index > 0) { _index--; await LoadAsync(); } break;
            case Key.Home: if (_index != 0) { _index = 0; await LoadAsync(); } break;
            case Key.End: if (_index != _files.Count - 1) { _index = _files.Count - 1; await LoadAsync(); } break;
            case Key.Up: r.ExposureEv = Math.Min(4, r.ExposureEv + 0.25); r.Render(); UpdateTitle(); break;
            case Key.Down: r.ExposureEv = Math.Max(-4, r.ExposureEv - 0.25); r.Render(); UpdateTitle(); break;
            case Key.OemCloseBrackets: r.SdrWhiteNits = Math.Min(480, r.SdrWhiteNits + 20); r.Render(); UpdateTitle(); break;
            case Key.OemOpenBrackets: r.SdrWhiteNits = Math.Max(80, r.SdrWhiteNits - 20); r.Render(); UpdateTitle(); break;
            case Key.D0: case Key.NumPad0: case Key.F: r.FitToWindow(); r.Render(); break;
            case Key.D1: case Key.NumPad1: r.ActualSize(); r.Render(); break;
            case Key.F11: ToggleFullscreen(); break;
            default: handled = false; break;
        }
        e.Handled = handled;
    }

    private void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen) { WindowStyle = WindowStyle.None; WindowState = WindowState.Normal; WindowState = WindowState.Maximized; }
        else { WindowStyle = WindowStyle.SingleBorderWindow; }
    }
}
