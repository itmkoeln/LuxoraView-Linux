using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace LuxoraView.Services;

/// <summary>Bildschirm-Helfer über Avalonia <see cref="Screens"/>.</summary>
public static class MonitorHelper
{
    public sealed record MonitorInfo(string Device, int Index, PixelRect Bounds, bool IsPrimary, Screen? Screen = null)
    {
        public int Width => Bounds.Width;
        public int Height => Bounds.Height;
        public override string ToString()
        {
            var label = Loc.F("Bildschirm {0} ({1} × {2})", Index, Width, Height);
            if (!string.IsNullOrWhiteSpace(Device) && !Device.StartsWith("DISPLAY", StringComparison.OrdinalIgnoreCase))
                label += " – " + Device;
            if (IsPrimary)
                label += " – " + Loc.T("Hauptbildschirm");
            return label;
        }
    }

    /// <summary>Alle angeschlossenen Bildschirme, von links nach rechts sortiert.</summary>
    public static List<MonitorInfo> All(Window owner)
    {
        var list = new List<MonitorInfo>();
        try
        {
            var screens = owner.Screens.All
                .OrderBy(s => s.Bounds.X)
                .ThenBy(s => s.Bounds.Y)
                .ToList();
            for (int i = 0; i < screens.Count; i++)
            {
                var s = screens[i];
                var dev = !string.IsNullOrWhiteSpace(s.DisplayName) ? s.DisplayName : $"DISPLAY{i + 1}";
                list.Add(new MonitorInfo(dev, i + 1, s.Bounds, s.IsPrimary, s));
            }
        }
        catch { }
        return list;
    }

    /// <summary>Gewünschter Bildschirm (Gerätename) oder, wenn leer/abgesteckt, der Bildschirm des Fensters.</summary>
    public static MonitorInfo? Resolve(string device, Window owner)
    {
        var all = All(owner);
        if (all.Count == 0) return null;
        if (!string.IsNullOrEmpty(device))
        {
            var hit = all.FirstOrDefault(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
        }
        var cur = CurrentScreen(owner);
        if (cur != null)
        {
            var match = all.FirstOrDefault(m => m.Bounds == cur.Bounds && m.IsPrimary == cur.IsPrimary)
                     ?? all.FirstOrDefault(m => m.Bounds == cur.Bounds);
            if (match != null) return match;
        }
        return all.FirstOrDefault(m => m.IsPrimary) ?? all.FirstOrDefault();
    }

    /// <summary>Liefert den Bildschirm, auf dem das Fenster aktuell liegt (oder den primären Bildschirm).</summary>
    public static Screen? CurrentScreen(Window window)
    {
        try
        {
            return window.Screens.ScreenFromWindow(window)
                ?? window.Screens.ScreenFromPoint(window.Position)
                ?? window.Screens.Primary
                ?? window.Screens.All.FirstOrDefault();
        }
        catch { return null; }
    }

    /// <summary>Prüft, ob die gespeicherte Fensterposition auf mindestens einem angeschlossenen Bildschirm sichtbar liegt.</summary>
    public static bool IsPositionVisible(Window window, PixelPoint pos, Size size)
    {
        try
        {
            foreach (var screen in window.Screens.All)
            {
                var wa = screen.WorkingArea;
                if (pos.X > wa.X - 50 && pos.Y > wa.Y - 10 &&
                    pos.X < wa.Right - 100 && pos.Y < wa.Bottom - 100)
                    return true;
            }
        }
        catch { }
        return false;
    }
}
