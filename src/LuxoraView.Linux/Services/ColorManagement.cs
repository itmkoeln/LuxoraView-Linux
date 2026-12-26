using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using LuxoraView.Platform;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Farbmanagement nur für die Anzeige: Pixel aus dem eingebetteten Profil des Bildes (ohne Profil: sRGB)
/// in das ICC-Profil des Monitors umrechnen. Dateien und Werkzeuge (Kopieren, Drucken, Bearbeiten) bleiben unverändert.
/// Unter Linux wird das Monitorprofil über <c>colormgr</c> bzw. X11 <c>xprop -root _ICC_PROFILE</c> ermittelt;
/// ohne Monitorprofil wird sRGB als Ziel verwendet.
/// </summary>
public static class ColorManagement
{
    private static readonly HashSet<string> TaggedExt = new(StringComparer.OrdinalIgnoreCase)
        { "jpg", "jpeg", "jpe", "jfif", "png", "tif", "tiff", "webp", "avif", "heic", "heif", "jxl", "psd", "jp2" };

    private const long MaxPixels = 120_000_000;

    private static readonly object ProfileCacheGate = new();
    private static string? _cachedKey;
    private static string? _cachedProfilePath;
    private static DateTime _cachedAtUtc;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(15);

    /// <summary>Löscht den zwischengespeicherten Monitorprofil-Pfad (z. B. nach Monitorwechsel).</summary>
    public static void ClearCache()
    {
        lock (ProfileCacheGate) { _cachedKey = null; _cachedProfilePath = null; _cachedAtUtc = DateTime.MinValue; }
    }

    /// <summary>Profildatei des Monitors, auf dem das Fenster liegt (oder des Hauptmonitors); null, wenn keins eingerichtet ist.</summary>
    public static string? MonitorProfilePath(Window? window = null)
    {
        string? screenName = null;
        try
        {
            if (window != null)
            {
                var mon = MonitorHelper.Resolve("", window);
                screenName = mon?.Device;
            }
        }
        catch { }
        return MonitorProfilePath(screenName);
    }

    /// <summary>Profildatei für einen bestimmten Bildschirmnamen (oder den ersten verfügbaren Monitor); null, wenn keins eingerichtet ist.</summary>
    public static string? MonitorProfilePath(string? screenName)
    {
        if (OperatingSystem.IsWindows()) return null;

        var key = screenName ?? "";
        lock (ProfileCacheGate)
        {
            if (_cachedKey == key && DateTime.UtcNow - _cachedAtUtc < CacheTtl)
                return _cachedProfilePath != null && File.Exists(_cachedProfilePath) ? _cachedProfilePath : null;
        }

        string? found = TryColormgr(screenName) ?? TryXpropIcc();

        lock (ProfileCacheGate)
        {
            _cachedKey = key;
            _cachedProfilePath = found;
            _cachedAtUtc = DateTime.UtcNow;
        }
        return found;
    }

    /// <summary>Gibt das für den Monitor umgerechnete Bild zurück – oder das Original, wenn nichts zu tun ist oder etwas schiefgeht.</summary>
    public static Task<Bitmap> ForDisplayAsync(string path, Bitmap src, Window? window = null)
    {
        if (!SettingsStore.Current.ColorManage) return Task.FromResult(src);
        string? screenName = null;
        try
        {
            if (window != null)
                screenName = MonitorHelper.Resolve("", window)?.Device;
        }
        catch { }
        return Task.Run(() => Convert(path, src, screenName));
    }

    private static Bitmap Convert(string path, Bitmap src, string? screenName)
    {
        try
        {
            if ((long)src.PixelSize.Width * src.PixelSize.Height > MaxPixels) return src;

            byte[]? embeddedBytes = null;
            var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
            if (TaggedExt.Contains(ext))
                embeddedBytes = ReadEmbeddedRgbProfile(path);

            var monitorProfilePath = MonitorProfilePath(screenName);
            bool monitorIsSrgb = monitorProfilePath == null
                || Path.GetFileName(monitorProfilePath).Contains("sRGB", StringComparison.OrdinalIgnoreCase);

            // sRGB → sRGB: nichts zu tun
            if (embeddedBytes == null && monitorIsSrgb) return src;

            IM.IColorProfile srcProfile = embeddedBytes != null
                ? new IM.ColorProfile(embeddedBytes)
                : IM.ColorProfiles.SRGB;

            byte[]? monitorBytes = null;
            if (monitorProfilePath != null)
            {
                try { monitorBytes = File.ReadAllBytes(monitorProfilePath); }
                catch { monitorBytes = null; }
            }

            if (embeddedBytes != null && monitorBytes != null && embeddedBytes.AsSpan().SequenceEqual(monitorBytes))
                return src;

            IM.IColorProfile dstProfile = monitorBytes != null
                ? new IM.ColorProfile(monitorBytes)
                : IM.ColorProfiles.SRGB;

            using var img = ImageOps.ToMagick(src);
            img.SetProfile(srcProfile);
            img.TransformColorSpace(dstProfile);
            return ImageOps.FromMagick(img);
        }
        catch { return src; }
    }

    /// <summary>Liest ein eingebettetes RGB-ICC-Profil aus der Datei; null, wenn keines vorhanden oder CMYK/Gray.</summary>
    private static byte[]? ReadEmbeddedRgbProfile(string path)
    {
        try
        {
            using var img = new IM.MagickImage();
            img.Ping(path, MagickSafety.Settings(path));
            var icc = img.GetColorProfile();
            if (icc == null) return null;
            var cs = icc.ColorSpace.ToString();
            if (cs.Contains("CMYK", StringComparison.OrdinalIgnoreCase) || cs.Contains("Gray", StringComparison.OrdinalIgnoreCase))
                return null;
            var data = icc.ToByteArray();
            return data != null && data.Length >= 128 ? data : null;
        }
        catch { return null; }
    }

    /// <summary>Sucht das aktive Monitorprofil über colord (<c>colormgr get-devices-by-kind display</c>).</summary>
    private static string? TryColormgr(string? screenName)
    {
        try
        {
            var (code, stdout, _) = HostCommand.RunAsync(
                "colormgr",
                new[] { "get-devices-by-kind", "display" },
                timeoutMs: 3000).GetAwaiter().GetResult();
            if (code != 0 || string.IsNullOrWhiteSpace(stdout)) return null;

            // Blöcke sind durch Leerzeilen getrennt; jeder Block enthält u. a. "Device ID:", "Metadata:" / "XRANDR_name=" und "Profile 1:" -> "Filename:"
            string? firstMatch = null;
            var blocks = stdout.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var block in blocks)
            {
                string? blockIcc = null;
                bool nameMatches = false;
                foreach (var rawLine in block.Split('\n'))
                {
                    var line = rawLine.Trim();
                    if (!string.IsNullOrEmpty(screenName) && line.Contains(screenName, StringComparison.OrdinalIgnoreCase))
                        nameMatches = true;
                    if (blockIcc == null && line.StartsWith("Filename:", StringComparison.OrdinalIgnoreCase))
                    {
                        var candidate = line["Filename:".Length..].Trim();
                        if ((candidate.EndsWith(".icc", StringComparison.OrdinalIgnoreCase) || candidate.EndsWith(".icm", StringComparison.OrdinalIgnoreCase))
                            && File.Exists(candidate))
                            blockIcc = candidate;
                    }
                }
                if (blockIcc == null) continue;
                if (nameMatches) return blockIcc;
                firstMatch ??= blockIcc;
            }
            return firstMatch;
        }
        catch { return null; }
    }

    /// <summary>Liest das X11-Atom <c>_ICC_PROFILE</c> über <c>xprop</c> und speichert es im Cache-Verzeichnis.</summary>
    private static string? TryXpropIcc()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return null;
        try
        {
            var (code, stdout, _) = HostCommand.RunAsync(
                "xprop",
                new[] { "-root", "-notype", "8c", "_ICC_PROFILE" },
                timeoutMs: 3000).GetAwaiter().GetResult();
            if (code != 0 || string.IsNullOrWhiteSpace(stdout)) return null;
            int eq = stdout.IndexOf('=');
            if (eq < 0) return null;

            var parts = stdout[(eq + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 128) return null;
            var bytes = new byte[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i].Trim(), out int v)) return null;
                bytes[i] = unchecked((byte)v);
            }

            var name = System.Convert.ToHexString(SHA256.HashData(bytes), 0, 16) + ".icc";
            var dir = Path.Combine(PlatformPaths.CacheHome, "LuxoraView", "icc");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, name);
            if (!File.Exists(file))
            {
                var tmp = file + "." + Environment.ProcessId + ".tmp";
                File.WriteAllBytes(tmp, bytes);
                try { File.Move(tmp, file, true); } catch { try { File.Delete(tmp); } catch { } }
            }
            return File.Exists(file) ? file : null;
        }
        catch { return null; }
    }
}
