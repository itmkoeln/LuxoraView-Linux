using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LuxoraView.Platform;

namespace LuxoraView.Services;

public enum UploadKind { Folder, WebDav, Ftps, Sftp }

public sealed class UploadTarget
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Neues Ziel";
    public UploadKind Kind { get; set; } = UploadKind.Folder;

    /// <summary>Ordnerpfad (Folder) bzw. URL (WebDAV) bzw. Hostname (FTPS/SFTP).</summary>
    public string Location { get; set; } = "";
    public int Port { get; set; } = 0;
    public string RemoteDir { get; set; } = "/";
    public string User { get; set; } = "";
    /// <summary>Verschlüsselt (Linux: AES-GCM mit Schlüssel aus dem Schlüsselbund bzw. geschützter Schlüsseldatei), Base64.</summary>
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
            try { return Encoding.UTF8.GetString(SecretProtector.Unprotect(Convert.FromBase64String(PasswordProtected))); }
            catch { return ""; }
        }
        set
        {
            PasswordProtected = string.IsNullOrEmpty(value)
                ? ""
                : Convert.ToBase64String(SecretProtector.Protect(Encoding.UTF8.GetBytes(value)));
        }
    }

    public override string ToString() => $"{Name}  ({Kind})";
}

/// <summary>"Explorer" heißt hier: Reihenfolge wie im Dateimanager (unter Linux = natürliche Namenssortierung).</summary>
public enum SortMode { Explorer, Name, Modified, Created, Size, Type }

public sealed class AppSettings
{
    /// <summary>Oberflächensprache: "auto" (Systemsprache) oder de/en/fr/es/it.</summary>
    public string UiLanguage { get; set; } = "auto";

    public SortMode SortMode { get; set; } = SortMode.Name;
    public bool SortDescending { get; set; }

    public double SlideshowSeconds { get; set; } = 4;
    public bool SlideshowLoop { get; set; } = true;
    public bool SlideshowStartsFullscreen { get; set; } = true;   // veraltet (die Diashow hat ein eigenes Vollbildfenster), bleibt wegen alter Einstellungsdateien

    /// <summary>Übergang: fade, slide, kenburns, cut.</summary>
    public string SlideshowTransition { get; set; } = "fade";
    public bool SlideshowShuffle { get; set; }
    /// <summary>Gerätename des Bildschirms; leer = Bildschirm des LuxoraView-Fensters.</summary>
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
    /// <summary>Helligkeit von SDR-Weiß in Nit für die HDR-Darstellung.</summary>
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
    public bool PrintPhotoStyle { get; set; } = true;

    /// <summary>Fenstermodus halbtransparent (benötigt einen Compositor). Wirkt nach Neustart.</summary>
    public bool WindowTransparency { get; set; } = false;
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
    /// <summary>Schützt Einstellungen (inkl. gepinnter Hostkeys) gegen gleichzeitigen Zugriff aus Hintergrund-Threads.</summary>
    public static readonly object Sync = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Linux: $XDG_CONFIG_HOME/LuxoraView (Standard ~/.config/LuxoraView).</summary>
    public static string Dir => Path.Combine(PlatformPaths.ConfigHome, "LuxoraView");
    public static string FilePath => Path.Combine(Dir, "settings.json");
    private static string BackupPath => FilePath + ".bak";

    public static AppSettings Current { get; private set; } = new();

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
                PlatformPaths.RestrictToOwner(tmp);
                if (File.Exists(FilePath))
                {
                    try
                    {
                        File.Replace(tmp, FilePath, BackupPath, true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
                    {
                        try { File.Copy(FilePath, BackupPath, true); } catch { }
                        File.Move(tmp, FilePath, true);
                    }
                }
                else
                {
                    File.Move(tmp, FilePath, true);
                }
                PlatformPaths.RestrictToOwner(FilePath);
                if (File.Exists(BackupPath)) PlatformPaths.RestrictToOwner(BackupPath);
            }
        }
        catch { /* nicht kritisch */ }
    }
}

/// <summary>
/// Ersatz für DPAPI: AES-256-GCM. Der Schlüssel liegt bevorzugt im Schlüsselbund der Sitzung (libsecret über
/// <c>secret-tool</c>, GNOME-Schlüsselbund/KWallet), sonst in einer nur für den Benutzer lesbaren Datei.
/// </summary>
public static class SecretProtector
{
    private static byte[]? _key;
    private static readonly object Gate = new();

    public static byte[] Protect(byte[] plain)
    {
        var key = Key();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(key, 16)) gcm.Encrypt(nonce, plain, cipher, tag);
        var o = new byte[1 + 12 + 16 + cipher.Length];
        o[0] = 1;
        nonce.CopyTo(o, 1); tag.CopyTo(o, 13); cipher.CopyTo(o, 29);
        return o;
    }

    public static byte[] Unprotect(byte[] data)
    {
        if (data.Length < 29 || data[0] != 1) throw new CryptographicException("format");
        var key = Key();
        var plain = new byte[data.Length - 29];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(data.AsSpan(1, 12), data.AsSpan(29), data.AsSpan(13, 16), plain);
        return plain;
    }

    private static byte[] Key()
    {
        lock (Gate)
        {
            if (_key != null) return _key;
            _key = SecretKeyStore.LoadOrCreate();
            return _key;
        }
    }
}
