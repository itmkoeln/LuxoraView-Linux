using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LuxoraView.Rendering;

/// <summary>Kindfenster für die Direct3D-Swapchain; nimmt Maus (Zoom, Verschieben) selbst entgegen, der Fokus bleibt beim WPF-Fenster.</summary>
internal sealed class HdrHost : HwndHost
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ValidateRect(IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr hwnd, ref POINT p);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    private const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPSIBLINGS = 0x04000000;

    public HdrRenderer? Renderer { get; private set; }
    public event Action? ViewChanged;
    public string? InitError { get; private set; }
    private IntPtr _hwnd;
    private bool _drag;
    private int _lx, _ly;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _hwnd = CreateWindowEx(0, "static", "", WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS, 0, 0, 16, 16, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        return new HandleRef(this, _hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        Renderer?.Dispose(); Renderer = null;
        DestroyWindow(hwnd.Handle);
    }

    /// <summary>Muss nach dem ersten Layout aufgerufen werden (Fenstergröße bekannt).</summary>
    public bool StartRenderer(int pxW, int pxH)
    {
        var r = new HdrRenderer();
        if (!r.Init(_hwnd, pxW, pxH)) { InitError = HdrRenderer.LastError; r.Dispose(); return false; }
        Renderer = r;
        return true;
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case 0x0014: handled = true; return (IntPtr)1;                           // WM_ERASEBKGND
            case 0x0084: handled = true; return (IntPtr)1;                           // WM_NCHITTEST → HTCLIENT
            case 0x0005:                                                             // WM_SIZE
                if (Renderer != null)
                {
                    int w = (int)((long)lParam & 0xFFFF), h = (int)(((long)lParam >> 16) & 0xFFFF);
                    if (w > 0 && h > 0) { Renderer.Resize(w, h); Renderer.Render(); }
                    ViewChanged?.Invoke();
                }
                break;
            case 0x000F:                                                             // WM_PAINT
                if (Renderer != null) { Renderer.Render(); ValidateRect(hwnd, IntPtr.Zero); handled = true; return IntPtr.Zero; }
                break;
            case 0x007E:                                                             // WM_DISPLAYCHANGE
                Renderer?.RefreshDisplayInfo(); Renderer?.Render(); ViewChanged?.Invoke();
                break;
            case 0x0201:                                                             // WM_LBUTTONDOWN
                _drag = true; _lx = (short)((long)lParam & 0xFFFF); _ly = (short)(((long)lParam >> 16) & 0xFFFF);
                SetCapture(hwnd); handled = true; return IntPtr.Zero;
            case 0x0202:                                                             // WM_LBUTTONUP
                _drag = false; ReleaseCapture(); handled = true; return IntPtr.Zero;
            case 0x0203:                                                             // WM_LBUTTONDBLCLK (nur mit passender Fensterklasse)
                break;
            case 0x0200:                                                             // WM_MOUSEMOVE
                if (_drag && Renderer != null)
                {
                    int x = (short)((long)lParam & 0xFFFF), y = (short)(((long)lParam >> 16) & 0xFFFF);
                    Renderer.PanBy(x - _lx, y - _ly); _lx = x; _ly = y;
                    Renderer.Render(); ViewChanged?.Invoke();
                    handled = true; return IntPtr.Zero;
                }
                break;
            case 0x020A:                                                             // WM_MOUSEWHEEL (Zeigerposition in Bildschirmkoordinaten)
                if (Renderer != null)
                {
                    int delta = (short)(((long)wParam >> 16) & 0xFFFF);
                    var p = new POINT { X = (short)((long)lParam & 0xFFFF), Y = (short)(((long)lParam >> 16) & 0xFFFF) };
                    ScreenToClient(hwnd, ref p);
                    Renderer.ZoomAt(Math.Pow(1.15, delta / 120.0), p.X, p.Y);
                    Renderer.Render(); ViewChanged?.Invoke();
                    handled = true; return IntPtr.Zero;
                }
                break;
        }
        return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }
}
