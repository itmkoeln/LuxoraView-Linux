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
    public string UiLanguage { get; set; } = "auto";

    public SortMode SortMode { get; set; } = SortMode.Name;
    public bool SortDescending { get; set; }

    public double SlideshowSeconds { get; set; } = 4;
    public bool SlideshowLoop { get; set; } = true;
    public bool SlideshowStartsFullscreen { get; set; } = true;

    public double FullscreenBackdropOpacity { get; set; } = 0.86;
    public bool UpscaleInWindow { get; set; } = true;
    public int PreloadCount { get; set; } = 3;
    public bool PrintPhotoStyle { get; set; } = true;

    /// <summary>Fenstermodus halbtransparent (benötigt einen Compositor). Wirkt nach Neustart.</summary>
    public bool WindowTransparency { get; set; } = false;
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

    /// <summary>Linux: $XDG_CONFIG_HOME/LuxoraView (Standard ~/.config/LuxoraView).</summary>
    public static string Dir => Path.Combine(PlatformPaths.ConfigHome, "LuxoraView");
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
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, Json));
            File.Move(tmp, FilePath, true);
            PlatformPaths.RestrictToOwner(FilePath);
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
