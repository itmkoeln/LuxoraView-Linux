using Avalonia.Controls;
using LuxoraView.Platform;

namespace LuxoraView.Dialogs;

/// <summary>
/// Linux-Ersatz für die WebView2-Wiedergabe (animiertes AVIF, WebM usw.).
/// Öffnet die Datei bevorzugt in mpv, vlc oder celluloid (falls installiert) und sonst im System-Standardprogramm (<see cref="Proc.Open"/>).
/// Behält die öffentliche API der WPF-Klasse (<see cref="IsRuntimeAvailable"/>, <see cref="IsAvailable"/>, Konstruktor + <see cref="Show()"/>) bei.
/// </summary>
public sealed class BrowserPlayerWindow
{
    private static readonly string[] PreferredPlayers = { "mpv", "vlc", "celluloid" };

    private readonly string _file;

    /// <summary>Kompatibilitäts-Eigenschaft für Aufrufer im Viewer (entspricht <c>Window.Owner</c>).</summary>
    public Window? Owner { get; set; }

    /// <summary>Ist ein geeigneter Medienplayer oder das Standard-Öffnen verfügbar?</summary>
    public static bool IsRuntimeAvailable => IsAvailable;

    /// <summary>Alias für <see cref="IsRuntimeAvailable"/>.</summary>
    public static bool IsAvailable =>
        OperatingSystem.IsWindows()
        || FindPlayer() != null
        || PlatformPaths.Which("xdg-open") != null
        || PlatformPaths.Which("gio") != null;

    public BrowserPlayerWindow(string file)
    {
        _file = file;
    }

    /// <summary>Startet die Wiedergabe im bevorzugten Medienplayer oder Standardprogramm.</summary>
    public void Show() => Open(_file);

    /// <summary>Überladung mit Owner-Fenster für Avalonia-Aufrufer.</summary>
    public void Show(Window? owner)
    {
        Owner = owner;
        Open(_file);
    }

    /// <summary>Öffnet eine Datei (z. B. animiertes AVIF oder WebM) in mpv/vlc/celluloid oder im Standardprogramm.</summary>
    public static bool Open(string file)
    {
        if (string.IsNullOrWhiteSpace(file)) return false;

        var player = FindPlayer();
        if (player != null && Proc.Start(player, file))
            return true;

        return Proc.Open(file);
    }

    private static string? FindPlayer()
    {
        foreach (var name in PreferredPlayers)
        {
            var path = PlatformPaths.Which(name);
            if (path != null) return path;
        }
        return null;
    }
}
