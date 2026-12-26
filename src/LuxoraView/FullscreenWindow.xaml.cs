using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using LuxoraView.Services;

namespace LuxoraView;

/// <summary>
/// Halbtransparentes Vollbild im Picasa-Stil: ein rahmenloses, den ganzen Monitor füllendes Fenster,
/// dessen Hintergrund abgedunkelt, aber durchscheinend ist (Desktop/andere Fenster schimmern durch).
/// </summary>
public partial class FullscreenWindow : Window
{
    private readonly Native.RECT _monitorPx;
    private bool _allowClose;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;

    public FullscreenWindow(Window owner)
    {
        InitializeComponent();
        Loc.Apply(this);

        var hwnd = new WindowInteropHelper(owner).Handle;
        var mon = Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST);
        var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        Native.GetMonitorInfo(mon, ref mi);
        _monitorPx = mi.rcMonitor;

        var dpi = VisualTreeHelper.GetDpi(owner);
        Left = _monitorPx.Left / dpi.DpiScaleX;
        Top = _monitorPx.Top / dpi.DpiScaleY;
        Width = (_monitorPx.Right - _monitorPx.Left) / dpi.DpiScaleX;
        Height = (_monitorPx.Bottom - _monitorPx.Top) / dpi.DpiScaleY;

        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowPos(h, HWND_TOPMOST, _monitorPx.Left, _monitorPx.Top,
                _monitorPx.Right - _monitorPx.Left, _monitorPx.Bottom - _monitorPx.Top, SWP_NOACTIVATE);
        };

        Closing += (_, e) =>
        {
            if (_allowClose) return;
            // Alt+F4 im Vollbild beendet LuxoraView (wie bei Picasa)
            e.Cancel = true;
            owner.Close();
        };
    }

    public void AllowClose() => _allowClose = true;
}
