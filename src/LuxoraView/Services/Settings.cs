using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxoraView.Services;

public enum UploadKind { Folder, WebDav, Ftps, Sftp }

public sealed class UploadTarget
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Neues Ziel";
    public UploadKind Kind { get; set; } = UploadKind.Folder;

    /// <summary>Ordner/UNC-Pfad (Folder) bzw. URL (WebDAV: https://host/remote.php/dav/files/user/) bzw. Hostname (FTPS/SFTP).</summary>
    public string Location { get; set; } = "";
    public int Port { get; set; } = 0;
    public string RemoteDir { get; set; } = "/";
    public string User { get; set; } = "";
    /// <summary>DPAPI-geschützt (CurrentUser), Base64.</summary>
    public string PasswordProtected { get; set; } = "";
    public string KeyFile { get; set; } = "";
    public bool AcceptAnyCertificate { get; set; }
    public bool Overwrite { get; set; }
    public bool ImplicitFtps { get; set; }

    [JsonIgnore]
    public string Password
    {
        get
        {
            if (string.IsNullOrEmpty(PasswordProtected)) return "";
            try
            {
                var raw = ProtectedData.Unprotect(Convert.FromBase64String(PasswordProtected), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(raw);
            }
            catch { return ""; }
        }
        set
        {
            PasswordProtected = string.IsNullOrEmpty(value)
                ? ""
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
        }
    }

    public override string ToString() => $"{Name}  ({Kind})";
}

public enum SortMode { Explorer, Name, Modified, Created, Size, Type }

public sealed class AppSettings
{
    /// <summary>Oberflächensprache: "auto" (Systemsprache) oder de/en/fr/es/it.</summary>
    public string UiLanguage { get; set; } = "auto";

    public SortMode SortMode { get; set; } = SortMode.Explorer;
    public bool SortDescending { get; set; }

    public double SlideshowSeconds { get; set; } = 4;
    public bool SlideshowLoop { get; set; } = true;
    public bool SlideshowStartsFullscreen { get; set; } = true;   // veraltet (die Diashow hat ein eigenes Vollbildfenster), bleibt wegen alter Einstellungsdateien

    /// <summary>Übergang: fade, slide, kenburns, cut.</summary>
    public string SlideshowTransition { get; set; } = "fade";
    public bool SlideshowShuffle { get; set; }
    /// <summary>Gerätename des Bildschirms (z. B. \\.\DISPLAY2); leer = Bildschirm des LuxoraView-Fensters.</summary>
    public string SlideshowMonitor { get; set; } = "";
    public bool SlideshowShowName { get; set; } = true;
    public bool SlideshowShowDate { get; set; }
    public bool SlideshowShowCamera { get; set; }
    public bool SlideshowShowCounter { get; set; } = true;
    /// <summary>Vor jedem Start den Einrichtungsdialog zeigen (Umschalter „Nicht mehr fragen“).</summary>
    public bool SlideshowAsk { get; set; } = true;

    /// <summary>Vergleichsansicht: Anzahl der Bilder (2..4) und ob Zoom/Verschieben synchron laufen.</summary>
    public int CompareCount { get; set; } = 2;
    public bool CompareSync { get; set; } = true;

    /// <summary>Platz für den Miniaturen-Zwischenspeicher auf der Platte in MB (0 = aus).</summary>
    public int ThumbCacheMb { get; set; } = 300;

    /// <summary>Die Einführung beim ersten Start wurde gezeigt.</summary>
    public bool TourDone { get; set; }

    /// <summary>Anzeige mit dem ICC-Profil des Monitors umrechnen.</summary>
    public bool ColorManage { get; set; } = true;

    /// <summary>Histogramm- und Info-Panel war zuletzt geöffnet.</summary>
    public bool ShowInfoPanel { get; set; }

    // HDR-Ansicht
    /// <summary>Helligkeit von SDR-Weiß in Nit, wenn Windows-HDR aktiv ist.</summary>
    public double HdrSdrWhiteNits { get; set; } = 203;
    public double HdrExposureEv { get; set; }

    // RAW-Entwicklung (LibRaw)
    /// <summary>"default" (Tageslicht-Standard) oder "camera" (Weißabgleich der Aufnahme).</summary>
    public string RawWhiteBalance { get; set; } = "default";
    /// <summary>Farbtemperatur-Verschiebung -100 (kühler) bis +100 (wärmer).</summary>
    public double RawTemperature { get; set; }
    /// <summary>Helligkeit in Blendenstufen, -3 bis +3.</summary>
    public double RawBrightEv { get; set; }
    public bool RawAutoBright { get; set; } = true;
    /// <summary>0 abschneiden, 1 aufhellen (unclip), 2 mischen, 5 rekonstruieren.</summary>
    public int RawHighlight { get; set; }

    /// <summary>Deckkraft des abgedunkelten Vollbild-Hintergrunds (0.3 .. 1.0).</summary>
    public double FullscreenBackdropOpacity { get; set; } = 0.86;

    /// <summary>Kleine Bilder im Fenstermodus auf Fenstergröße vergrößern (im Vollbild immer).</summary>
    public bool UpscaleInWindow { get; set; } = true;

    /// <summary>Anzahl der Nachbarbilder je Seite, die im Voraus geladen werden (0 = aus, 1..3).</summary>
    public int PreloadCount { get; set; } = 3;

    /// <summary>Druckdialog im Stil der Windows-Fotoanzeige (sonst der Standard-Windows-Druckdialog).</summary>
    public bool PrintPhotoStyle { get; set; } = true;

    /// <summary>Fenstermodus halbtransparent (Desktop scheint durch). Wirkt nach Neustart.</summary>
    public bool WindowTransparency { get; set; } = true;
    /// <summary>Deckkraft des Fensterhintergrunds im Fenstermodus (0.3 .. 1.0).</summary>
    public double WindowBackdropOpacity { get; set; } = 0.88;

    public bool FilmstripAutoFade { get; set; } = true;
    public int FadeDelayMs { get; set; } = 2200;
    public int ThumbnailSize { get; set; } = 84;

    public bool HardwareAcceleration { get; set; } = true;
    public bool UseOpenCl { get; set; } = false;

    public bool EditorLookupDone { get; set; }
    public string EditorPath { get; set; } = "";
    public string EditorName { get; set; } = "";

    public bool RememberWindow { get; set; } = true;
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 820;
    public bool WindowMaximized { get; set; }

    public string OcrLanguageTag { get; set; } = "multi";
    public string DefaultUploadTargetId { get; set; } = "";
    public List<UploadTarget> UploadTargets { get; set; } = new();
    /// <summary>Gepinnte SFTP-Hostkeys: "host:port" → SHA256-Fingerprint.</summary>
    public Dictionary<string, string> PinnedHostKeys { get; set; } = new();

    public bool WarnOnOverwrite { get; set; } = true;
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Portable-Modus: Liegt <c>portable.txt</c> neben der EXE, steht alles im Unterordner <c>Data</c> daneben (kein %AppData%).</summary>
    public static bool IsPortable { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt"));

    public static string Dir { get; } = IsPortable
        ? Path.Combine(AppContext.BaseDirectory, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuxoraView");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Current { get; private set; } = new();

    /// <summary>Schützt Einstellungen (inkl. gepinnter Hostkeys) gegen gleichzeitigen Zugriff aus Hintergrund-Threads.</summary>
    public static readonly object Sync = new();

    private static string BackupPath => FilePath + ".bak";

    public static void Load()
    {
        lock (Sync)
        {
            if (TryRead(FilePath, out var s)) { Current = s; return; }
            if (File.Exists(FilePath))
            {
                // kaputte Datei nicht überschreiben, sondern beiseitelegen; dann die Sicherung versuchen
                try { File.Move(FilePath, FilePath + ".defekt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
            }
            Current = TryRead(BackupPath, out var b) ? b : new AppSettings();
        }
    }

    private static bool TryRead(string path, out AppSettings settings)
    {
        settings = new AppSettings();
        try
        {
            if (!File.Exists(path)) return false;
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json);
            if (s == null) return false;
            settings = s;
            return true;
        }
        catch { return false; }
    }

    /// <summary>Schreibt in eine Temp-Datei und ersetzt dann atomar; die vorige Fassung bleibt als .bak erhalten.</summary>
    public static void Save()
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Dir);
                var json = JsonSerializer.Serialize(Current, Json);
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, BackupPath, true);
                else File.Move(tmp, FilePath);
            }
        }
        catch { /* nicht kritisch */ }
    }
}
