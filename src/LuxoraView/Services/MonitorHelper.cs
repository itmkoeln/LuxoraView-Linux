using System.Diagnostics;

namespace LuxoraView.Services;

/// <summary>Findet den Bildschirm, auf dem der Explorer (das aktive Fenster) gerade liegt, und setzt ein Fenster dorthin.</summary>
internal static class MonitorHelper
{
    internal sealed record MonitorInfo(string Device, int Index, Native.RECT Bounds, bool IsPrimary)
    {
        public int Width => Bounds.Right - Bounds.Left;
        public int Height => Bounds.Bottom - Bounds.Top;
        public override string ToString() =>
            Loc.F("Bildschirm {0} ({1} × {2})", Index, Width, Height) + (IsPrimary ? " – " + Loc.T("Hauptbildschirm") : "");
    }

    /// <summary>Alle angeschlossenen Bildschirme, links nach rechts, Nummer wie in den Windows-Anzeigeeinstellungen (Gerätename).</summary>
    public static List<MonitorInfo> All()
    {
        var list = new List<MonitorInfo>();
        try
        {
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hMon, _, _, _) =>
            {
                var mi = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
                if (Native.GetMonitorInfoEx(hMon, ref mi))
                {
                    string dev = mi.szDevice ?? "";
                    int n = 0;
                    var digits = new string(dev.Where(char.IsDigit).ToArray());
                    int.TryParse(digits, out n);
                    list.Add(new MonitorInfo(dev, n, mi.rcMonitor, (mi.dwFlags & 1) != 0));
                }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        list.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Bounds.Left.CompareTo(b.Bounds.Left));
        return list;
    }

    /// <summary>Gewünschter Bildschirm (Gerätename) oder, wenn leer/abgesteckt, der Bildschirm des Fensters.</summary>
    public static MonitorInfo? Resolve(string device, IntPtr ownerHwnd)
    {
        var all = All();
        var hit = string.IsNullOrEmpty(device) ? null : all.FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase));
        if (hit != null) return hit;
        try
        {
            var mon = Native.MonitorFromWindow(ownerHwnd, Native.MONITOR_DEFAULTTONEAREST);
            var mi = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (Native.GetMonitorInfoEx(mon, ref mi))
                return all.FirstOrDefault(m => string.Equals(m.Device, mi.szDevice, StringComparison.OrdinalIgnoreCase));
        }
        catch { }
        return all.FirstOrDefault(m => m.IsPrimary) ?? all.FirstOrDefault();
    }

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
