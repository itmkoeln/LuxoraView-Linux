using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace LuxoraView.Services;

/// <summary>Bildschirm-Helfer über Avalonia <see cref="Screens"/> (ohne plattformspezifische Explorer-Monitor-Logik).</summary>
internal static class MonitorHelper
{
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
