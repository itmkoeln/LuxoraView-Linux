using System.Collections.Concurrent;
using System.Text;
using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// Verwaltet Dateizuordnungen unter Linux über freedesktop.org MIME-Typen (<c>xdg-mime</c> und
/// <c>$XDG_CONFIG_HOME/mimeapps.list</c>) mit der Desktop-ID <see cref="DesktopId"/>.
/// In Flatpak/Snap werden <c>xdg-mime</c>-Aufrufe über <see cref="HostCommand"/> an den Host geleitet.
/// </summary>
public static class FileAssociationService
{
    public const string DesktopId = "io.luxoraview.LuxoraView.desktop";

    /// <summary>Beibehalten für API-Kompatibilität mit der Windows-Version.</summary>
    public const string ThumbsClsid = "{7B1D4B2E-3C5A-4E0F-9A66-5D2F0E8C1A31}";

    public static readonly string[] ThumbsExts =
        { "psd", "afphoto", "af", "ao", "eps", "orf", "raf", "arw", "nef", "cr3", "cr2", "crw", "rw2", "pef", "x3f", "dng", "raw",
          "3fr", "ari", "dcr", "drf", "erf", "gpr", "iiq", "k25", "kdc", "mdc", "mef", "mrw", "nrw", "pxn", "rwl", "sr2", "srf", "srw" };

    private static readonly string[] ThumbnailerCandidatePaths =
    {
        "/usr/share/thumbnailers/luxoraview.thumbnailer",
        "/usr/local/share/thumbnailers/luxoraview.thumbnailer",
        Path.Combine(PlatformPaths.DataHome, "thumbnailers", "luxoraview.thumbnailer"),
        Path.Combine(PlatformPaths.AppDir, "luxoraview.thumbnailer"),
    };

    private static readonly Dictionary<string, string> ExtToMime = new(StringComparer.OrdinalIgnoreCase)
    {
        // Standard
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["jpe"] = "image/jpeg",
        ["jfif"] = "image/jpeg",
        ["png"] = "image/png",
        ["apng"] = "image/apng",
        ["gif"] = "image/gif",
        ["bmp"] = "image/bmp",
        ["dib"] = "image/bmp",
        ["rle"] = "image/bmp",
        ["tif"] = "image/tiff",
        ["tiff"] = "image/tiff",
        ["ico"] = "image/vnd.microsoft.icon",
        ["cur"] = "image/x-win-bitmap",
        ["jxr"] = "image/jxr",
        ["wdp"] = "image/vnd.ms-photo",
        ["hdp"] = "image/vnd.ms-photo",
        // Modern
        ["webp"] = "image/webp",
        ["avif"] = "image/avif",
        ["heic"] = "image/heic",
        ["heics"] = "image/heic-sequence",
        ["heif"] = "image/heif",
        ["hif"] = "image/heif",
        ["heifs"] = "image/heif-sequence",
        ["jxl"] = "image/jxl",
        // Vektor
        ["svg"] = "image/svg+xml",
        ["eps"] = "image/x-eps",
        ["epsi"] = "image/x-eps",
        ["ai"] = "application/illustrator",
        ["ps"] = "application/postscript",
        ["pdf"] = "application/pdf",
        ["emf"] = "image/emf",
        ["wmf"] = "image/wmf",
        // Photoshop
        ["psd"] = "image/vnd.adobe.photoshop",
        ["psb"] = "image/vnd.adobe.photoshop",
        // Affinity
        ["afphoto"] = "application/x-affinity-photo",
        ["afdesign"] = "application/x-affinity-designer",
        ["afpub"] = "application/x-affinity-publisher",
        ["af"] = "application/x-affinity",
        ["ao"] = "application/x-affinity-ao",
        // RAW
        ["cr2"] = "image/x-canon-cr2",
        ["cr3"] = "image/x-canon-cr3",
        ["crw"] = "image/x-canon-crw",
        ["nef"] = "image/x-nikon-nef",
        ["nrw"] = "image/x-nikon-nrw",
        ["arw"] = "image/x-sony-arw",
        ["sr2"] = "image/x-sony-sr2",
        ["srf"] = "image/x-sony-srf",
        ["orf"] = "image/x-olympus-orf",
        ["raf"] = "image/x-fuji-raf",
        ["dng"] = "image/x-adobe-dng",
        ["rw2"] = "image/x-panasonic-rw2",
        ["pef"] = "image/x-pentax-pef",
        ["x3f"] = "image/x-sigma-x3f",
        ["raw"] = "image/x-dcraw",
        ["3fr"] = "image/x-hasselblad-3fr",
        ["fff"] = "image/x-hasselblad-3fr",
        ["dcr"] = "image/x-kodak-dcr",
        ["dcs"] = "image/x-kodak-dcr",
        ["drf"] = "image/x-kodak-dcr",
        ["k25"] = "image/x-kodak-k25",
        ["kdc"] = "image/x-kodak-kdc",
        ["erf"] = "image/x-epson-erf",
        ["mrw"] = "image/x-minolta-mrw",
        ["mdc"] = "image/x-minolta-mrw",
        ["srw"] = "image/x-samsung-srw",
        ["rwl"] = "image/x-leica-rwl",
        ["iiq"] = "image/x-phaseone-iiq",
        ["mef"] = "image/x-mamiya-mef",
        ["mos"] = "image/x-leaf-mos",
        ["ari"] = "image/x-dcraw",
        ["bay"] = "image/x-dcraw",
        ["cs1"] = "image/x-dcraw",
        ["gpr"] = "image/x-dcraw",
        ["pxn"] = "image/x-dcraw",
        // Weitere Formate
        ["tga"] = "image/x-tga",
        ["vda"] = "image/x-tga",
        ["icb"] = "image/x-tga",
        ["vst"] = "image/x-tga",
        ["dds"] = "image/x-dds",
        ["exr"] = "image/x-exr",
        ["hdr"] = "image/vnd.radiance",
        ["pfm"] = "image/x-portable-anymap",
        ["jp2"] = "image/jp2",
        ["j2k"] = "image/jp2",
        ["j2c"] = "image/jp2",
        ["jpc"] = "image/jp2",
        ["pbm"] = "image/x-portable-bitmap",
        ["pgm"] = "image/x-portable-graymap",
        ["ppm"] = "image/x-portable-pixmap",
        ["pnm"] = "image/x-portable-anymap",
        ["pam"] = "image/x-portable-anymap",
        ["wbmp"] = "image/vnd.wap.wbmp",
        ["xbm"] = "image/x-xbitmap",
        ["xpm"] = "image/x-xpixmap",
        ["xwd"] = "image/x-xwindowdump",
        ["pcx"] = "image/vnd.zbrush.pcx",
        ["dcx"] = "image/vnd.zbrush.pcx",
        ["sgi"] = "image/x-sgi",
        ["sun"] = "image/x-sun-raster",
        ["ras"] = "image/x-sun-raster",
        ["pict"] = "image/x-pict",
        ["pct"] = "image/x-pict",
        ["qoi"] = "image/qoi",
        ["fits"] = "image/fits",
        ["fts"] = "image/fits",
        ["dcm"] = "application/dicom",
        ["xcf"] = "image/x-xcf",
        ["dpx"] = "image/x-dpx",
        ["cin"] = "image/x-cineon",
        // Video
        ["webm"] = "video/webm",
    };

    private static readonly ConcurrentDictionary<string, string?> MimeDefaultCache = new(StringComparer.OrdinalIgnoreCase);

    private static string MimeAppsPath => Path.Combine(PlatformPaths.ConfigHome, "mimeapps.list");

    public static string? MimeTypeFor(string ext)
    {
        var clean = ext.TrimStart('.').ToLowerInvariant();
        return ExtToMime.TryGetValue(clean, out var mime) ? mime : null;
    }

    public static void InvalidateCache() => MimeDefaultCache.Clear();

    // ------------------------------------------------------------ Thumbnailer (Linux: im Paket enthalten)
    public static string ThumbsDllPath =>
        ThumbnailerCandidatePaths.FirstOrDefault(File.Exists) ?? ThumbnailerCandidatePaths[0];

    public static bool ThumbsDllAvailable => ThumbsProviderInstalled();

    /// <summary>Ist der LuxoraView-Thumbnailer (<c>luxoraview.thumbnailer</c>) auf dem System vorhanden?</summary>
    public static bool ThumbsProviderInstalled() => ThumbnailerCandidatePaths.Any(File.Exists);

    /// <summary>Unter Linux wird der Thumbnailer mit dem Systempaket ausgeliefert (no-op).</summary>
    public static string? InstallThumbsProvider(bool install) =>
        ThumbsProviderInstalled()
            ? null
            : Loc.T("Der LuxoraView-Thumbnailer wird unter Linux automatisch über das Installationspaket bereitgestellt.");

    /// <summary>Unter Linux nicht erforderlich (no-op).</summary>
    public static void SetThumbsHandlers(bool enable) { }

    public static string ProgId(string ext) => "LuxoraView." + ext.TrimStart('.').ToLowerInvariant();

    // ------------------------------------------------------------ Registrierung
    public static void Register(IEnumerable<string> extensions, bool claimUnassigned = false)
    {
        var mimes = extensions
            .Select(MimeTypeFor)
            .Where(m => !string.IsNullOrEmpty(m))
            .Select(m => m!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (mimes.Count == 0) return;

        var toSetDefault = claimUnassigned
            ? mimes.Where(m => string.IsNullOrEmpty(QueryDefaultForMime(m))).ToList()
            : mimes;

        // 1) xdg-mime default (funktioniert über HostCommand auch aus Flatpak/Snap)
        if (toSetDefault.Count > 0 && !OperatingSystem.IsWindows() && HostCommand.Exists("xdg-mime"))
        {
            var args = new List<string>(toSetDefault.Count + 2) { "default", DesktopId };
            args.AddRange(toSetDefault);
            try
            {
                Task.Run(() => HostCommand.RunAsync("xdg-mime", args, timeoutMs: 15_000)).GetAwaiter().GetResult();
            }
            catch { }
        }

        // 2) Direktes Pflegen von $XDG_CONFIG_HOME/mimeapps.list ([Default Applications] & [Added Associations])
        UpdateMimeApps(toSetDefault, mimes, remove: false);
        InvalidateCache();
    }

    public static void Unregister(IEnumerable<string> extensions)
    {
        var mimes = extensions
            .Select(MimeTypeFor)
            .Where(m => !string.IsNullOrEmpty(m))
            .Select(m => m!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (mimes.Count == 0) return;

        UpdateMimeApps(mimes, mimes, remove: true);
        InvalidateCache();
    }

    public static void UnregisterEverything()
    {
        Unregister(FormatCatalog.Formats.Select(f => f.Ext));
    }

    // ------------------------------------------------------------ Status
    public static bool IsRegistered(string ext)
    {
        var mime = MimeTypeFor(ext);
        if (mime == null) return false;
        if (IsDefault(ext)) return true;

        var sections = ReadMimeApps();
        if (sections.TryGetValue("Added Associations", out var added) &&
            added.TryGetValue(mime, out var vals) &&
            vals.Contains(DesktopId, StringComparer.OrdinalIgnoreCase))
            return true;

        return false;
    }

    /// <summary>Desktop-ID, die aktuell als Standard für die Endung gesetzt ist (z. B. <c>io.luxoraview.LuxoraView.desktop</c>).</summary>
    public static string? CurrentProgId(string ext)
    {
        var mime = MimeTypeFor(ext);
        return mime == null ? null : QueryDefaultForMime(mime);
    }

    public static bool IsDefault(string ext) =>
        string.Equals(CurrentProgId(ext), DesktopId, StringComparison.OrdinalIgnoreCase);

    public static string DescribeCurrent(string ext)
    {
        var desktop = CurrentProgId(ext);
        if (string.IsNullOrEmpty(desktop)) return Loc.T("– nicht zugeordnet –");
        if (string.Equals(desktop, DesktopId, StringComparison.OrdinalIgnoreCase)) return "LuxoraView";

        var friendly = ReadDesktopDisplayName(desktop);
        if (!string.IsNullOrWhiteSpace(friendly)) return friendly;
        return desktop.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) ? desktop[..^8] : desktop;
    }

    public static string PreviewHint(string ext)
    {
        var clean = ext.TrimStart('.').ToLowerInvariant();
        if (ThumbsExts.Contains(clean))
            return ThumbsProviderInstalled()
                ? Loc.T("Vorschau über LuxoraView-Thumbnailer")
                : Loc.T("Vorschau über System-Thumbnailer (optional)");

        return clean switch
        {
            "webm" => Loc.T("Videovorschau (System-Thumbnailer)"),
            _ => Loc.T("System-Vorschau (Dateimanager)")
        };
    }

    // ------------------------------------------------------------ Desktop-Dialoge
    public static void OpenDefaultAppsSettings()
    {
        if (OperatingSystem.IsWindows()) return;

        var candidates = new (string Exe, string[] Args)[]
        {
            ("gnome-control-center", new[] { "default-apps" }),
            ("systemsettings", new[] { "kcm_componentchooser" }),
            ("kcmshell6", new[] { "kcm_componentchooser" }),
            ("kcmshell5", new[] { "kcm_componentchooser" }),
            ("xfce4-mime-settings", Array.Empty<string>()),
            ("cinnamon-settings", new[] { "default" }),
            ("mate-default-applications-properties", Array.Empty<string>()),
        };

        foreach (var (exe, args) in candidates)
        {
            if (HostCommand.Exists(exe) && HostCommand.Start(exe, args))
                return;
        }
    }

    /// <summary>Öffnet den „Öffnen mit“-Dialog für eine Endung über das XDG-Desktop-Portal.</summary>
    public static void OpenWithDialog(string ext)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "LuxoraView");
            Directory.CreateDirectory(dir);
            var sample = Path.Combine(dir, "beispiel." + ext.TrimStart('.'));
            if (!File.Exists(sample)) File.WriteAllBytes(sample, Array.Empty<byte>());
            _ = DesktopIntegration.OpenWithDialogAsync(sample);
        }
        catch { }
    }

    // ------------------------------------------------------------ Hilfen für mimeapps.list & xdg-mime
    private static string? QueryDefaultForMime(string mime)
    {
        return MimeDefaultCache.GetOrAdd(mime, static m =>
        {
            // 1) Schneller direkter Blick in $XDG_CONFIG_HOME/mimeapps.list
            var sections = ReadMimeApps();
            if (sections.TryGetValue("Default Applications", out var defaults) &&
                defaults.TryGetValue(m, out var list) && list.Count > 0)
                return list[0];

            // 2) Fallback auf xdg-mime query default (berücksichtigt Systemstandards)
            if (!OperatingSystem.IsWindows() && HostCommand.Exists("xdg-mime"))
            {
                try
                {
                    var (code, stdout, _) = Task.Run(() => HostCommand.RunAsync(
                        "xdg-mime", new[] { "query", "default", m }, timeoutMs: 5000)).GetAwaiter().GetResult();
                    if (code == 0)
                    {
                        var val = stdout.Trim();
                        if (!string.IsNullOrEmpty(val)) return val;
                    }
                }
                catch { }
            }

            return null;
        });
    }

    private static Dictionary<string, Dictionary<string, List<string>>> ReadMimeApps()
    {
        var result = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal);
        try
        {
            if (!File.Exists(MimeAppsPath)) return result;
            string? current = null;
            foreach (var raw in File.ReadLines(MimeAppsPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    current = line[1..^1].Trim();
                    if (!result.ContainsKey(current))
                        result[current] = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }
                if (current == null) continue;
                var eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line[..eq].Trim();
                var vals = line[(eq + 1)..]
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();
                result[current][key] = vals;
            }
        }
        catch { }
        return result;
    }

    private static void UpdateMimeApps(IReadOnlyList<string> defaultMimes, IReadOnlyList<string> assocMimes, bool remove)
    {
        try
        {
            var sections = ReadMimeApps();
            if (!sections.TryGetValue("Default Applications", out var defaults))
                sections["Default Applications"] = defaults = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (!sections.TryGetValue("Added Associations", out var added))
                sections["Added Associations"] = added = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            if (!remove)
            {
                foreach (var m in defaultMimes)
                {
                    if (!defaults.TryGetValue(m, out var list)) list = new List<string>();
                    list.RemoveAll(x => string.Equals(x, DesktopId, StringComparison.OrdinalIgnoreCase));
                    list.Insert(0, DesktopId);
                    defaults[m] = list;
                }
                foreach (var m in assocMimes)
                {
                    if (!added.TryGetValue(m, out var list)) list = new List<string>();
                    if (!list.Contains(DesktopId, StringComparer.OrdinalIgnoreCase))
                        list.Add(DesktopId);
                    added[m] = list;
                }
                if (sections.TryGetValue("Removed Associations", out var removed))
                {
                    foreach (var m in assocMimes)
                    {
                        if (removed.TryGetValue(m, out var list))
                        {
                            list.RemoveAll(x => string.Equals(x, DesktopId, StringComparison.OrdinalIgnoreCase));
                            if (list.Count == 0) removed.Remove(m);
                        }
                    }
                }
            }
            else
            {
                foreach (var m in defaultMimes)
                {
                    if (defaults.TryGetValue(m, out var list))
                    {
                        list.RemoveAll(x => string.Equals(x, DesktopId, StringComparison.OrdinalIgnoreCase));
                        if (list.Count == 0) defaults.Remove(m);
                    }
                }
                foreach (var m in assocMimes)
                {
                    if (added.TryGetValue(m, out var list))
                    {
                        list.RemoveAll(x => string.Equals(x, DesktopId, StringComparison.OrdinalIgnoreCase));
                        if (list.Count == 0) added.Remove(m);
                    }
                }
            }

            var sb = new StringBuilder();
            foreach (var (sec, entries) in sections)
            {
                if (entries.Count == 0) continue;
                sb.Append('[').Append(sec).Append("]\n");
                foreach (var (k, vals) in entries)
                {
                    if (vals.Count == 0) continue;
                    sb.Append(k).Append('=').Append(string.Join(";", vals)).Append(";\n");
                }
                sb.Append('\n');
            }

            Directory.CreateDirectory(Path.GetDirectoryName(MimeAppsPath)!);
            var tmp = MimeAppsPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            File.Move(tmp, MimeAppsPath, true);
        }
        catch { }
    }

    private static string? ReadDesktopDisplayName(string desktopId)
    {
        var dirs = new[]
        {
            Path.Combine(PlatformPaths.DataHome, "applications"),
            "/usr/local/share/applications",
            "/usr/share/applications",
            "/var/lib/flatpak/exports/share/applications",
            Path.Combine(PlatformPaths.DataHome, "flatpak", "exports", "share", "applications"),
        };

        var localizedKey = $"Name[{Loc.Code}]=";
        foreach (var dir in dirs)
        {
            var path = Path.Combine(dir, desktopId);
            if (!File.Exists(path)) continue;
            try
            {
                bool inEntry = false;
                string? fallback = null;
                foreach (var raw in File.ReadLines(path))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('['))
                    {
                        if (inEntry) break;
                        inEntry = line == "[Desktop Entry]";
                        continue;
                    }
                    if (!inEntry) continue;
                    if (line.StartsWith(localizedKey, StringComparison.OrdinalIgnoreCase))
                        return line[localizedKey.Length..].Trim();
                    if (fallback == null && line.StartsWith("Name=", StringComparison.Ordinal))
                        fallback = line[5..].Trim();
                }
                if (!string.IsNullOrEmpty(fallback)) return fallback;
            }
            catch { }
        }
        return null;
    }
}
