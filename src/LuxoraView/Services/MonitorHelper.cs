using System.Diagnostics;

namespace LuxoraView.Services;

/// <summary>Findet den Bildschirm, auf dem der Explorer (das aktive Fenster) gerade liegt, und setzt ein Fenster dorthin.</summary>
internal static class MonitorHelper
{
    /// <summary>Monitor des Vordergrundfensters (z. B. Explorer); ist es ein eigenes Fenster, 0 (nicht verschieben). Ohne Vordergrundfenster: Monitor unter dem Mauszeiger.</summary>
    public static IntPtr ExplorerMonitor()
    {
        try
        {
            var fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                Native.GetWindowThreadProcessId(fg, out uint pid);
                if (pid == (uint)Environment.ProcessId) return IntPtr.Zero;
                return Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST);
            }
            if (Native.GetCursorPos(out var pt)) return Native.MonitorFromPoint(pt, Native.MONITOR_DEFAULTTONEAREST);
        }
        catch { }
        return IntPtr.Zero;
    }

    /// <summary>Verschiebt das Fenster (Pixel, mittig im Arbeitsbereich), falls es nicht schon auf dem Monitor liegt. Gibt true zurück, wenn verschoben wurde.</summary>
    public static bool PlaceOnMonitor(IntPtr hwnd, IntPtr monitor)
    {
        try
        {
            if (hwnd == IntPtr.Zero || monitor == IntPtr.Zero) return false;
            if (Native.MonitorFromWindow(hwnd, Native.MONITOR_DEFAULTTONEAREST) == monitor) return false;
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfo(monitor, ref mi) || !Native.GetWindowRect(hwnd, out var r)) return false;
            var w = mi.rcWork;
            int ww = w.Right - w.Left, wh = w.Bottom - w.Top;
            int cw = Math.Min(r.Right - r.Left, ww), ch = Math.Min(r.Bottom - r.Top, wh);
            int x = w.Left + (ww - cw) / 2, y = w.Top + (wh - ch) / 2;
            return Native.SetWindowPos(hwnd, IntPtr.Zero, x, y, cw, ch, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        }
        catch { return false; }
    }
}
