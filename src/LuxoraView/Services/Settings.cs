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
    public bool SlideshowStartsFullscreen { get; set; } = true;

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

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LuxoraView");
    public static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Current { get; private set; } = new();

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new AppSettings();
        }
        catch { Current = new AppSettings(); }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Current, Json));
        }
        catch { /* nicht kritisch */ }
    }
}
