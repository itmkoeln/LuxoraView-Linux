using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LuxoraView.Services;

/// <summary>
/// Registriert LuxoraView pro Benutzer (HKCU, keine Adminrechte) als Programm für die unterstützten Bildformate.
/// Seit Windows 10 darf eine App den Standard nicht mehr selbst „still“ setzen (UserChoice ist geschützt) – daher registrieren wir
/// ProgIDs + Capabilities und öffnen anschließend Windows‑Einstellungen bzw. den „Öffnen mit“-Dialog.
/// Vorhandene Dateityp-Einträge und Vorschauhandler (Explorer-Miniaturen) werden nicht verändert; zusätzlich wird der
/// Windows-Foto-Vorschauhandler (WIC) in unsere ProgIDs eingetragen, damit Miniaturen in „Große/Mittlere Symbole“ erhalten bleiben.
/// </summary>
public static class FileAssociationService
{
    private const string AppKeyName = "LuxoraView";
    private const string ThumbHandlerKey = "{E357FCCD-A995-4576-B01F-234630154E96}";
    private const string WicThumbProvider = "{C7657C4A-9F68-40fa-A4DF-96BC08EB3551}";

    /// <summary>CLSID unseres eigenen Miniatur-Providers (LuxoraView.Thumbs) – für Formate, die Windows nicht selbst darstellen kann.</summary>
    public const string ThumbsClsid = "{7B1D4B2E-3C5A-4E0F-9A66-5D2F0E8C1A31}";
    public static readonly string[] ThumbsExts =
        { "psd", "afphoto", "af", "ao", "eps", "orf", "raf", "arw", "nef", "cr3", "cr2", "crw", "rw2", "pef", "x3f", "dng", "raw",
          "3fr", "ari", "dcr", "drf", "erf", "gpr", "iiq", "k25", "kdc", "mdc", "mef", "mrw", "nrw", "pxn", "rwl", "sr2", "srf", "srw" };

    public static string ThumbsDllPath => Path.Combine(AppContext.BaseDirectory, "LuxoraView.Thumbs.comhost.dll");
    public static bool ThumbsDllAvailable => File.Exists(ThumbsDllPath);

    /// <summary>Ist der COM-Provider systemweit registriert (HKLM/HKCR CLSID vorhanden)?</summary>
    public static bool ThumbsProviderInstalled()
    {
        try { using var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + ThumbsClsid); return k != null; }
        catch { return false; }
    }

    /// <summary>Registriert/entfernt den COM-Provider per regsvr32 (erfordert Administratorrechte → UAC-Abfrage). Gibt Fehlertext oder null zurück.</summary>
    public static string? InstallThumbsProvider(bool install)
    {
        if (!ThumbsDllAvailable) return Loc.T("LuxoraView.Thumbs.comhost.dll wurde neben der Anwendung nicht gefunden (Projekt LuxoraView.Thumbs mitbauen).");
        try
        {
            var psi = new ProcessStartInfo("regsvr32.exe", (install ? "/s " : "/s /u ") + $"\"{ThumbsDllPath}\"")
            { UseShellExecute = true, Verb = "runas" };
            using var p = Process.Start(psi);
            if (p != null && !p.WaitForExit(30000)) return Loc.T("regsvr32 hat nicht rechtzeitig geantwortet.");
            if (p != null && p.ExitCode != 0) return Loc.F("regsvr32 meldete Fehlercode {0}.", p.ExitCode);
            SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
            return null;
        }
        catch (Exception ex) { return ex.Message; }   // z. B. UAC abgebrochen
    }

    /// <summary>Trägt den Provider pro Benutzer für die genannten Endungen ein (HKCU\SystemFileAssociations) oder entfernt ihn wieder.</summary>
    public static void SetThumbsHandlers(bool enable)
    {
        foreach (var e in ThumbsExts)
        {
            var path = $@"Software\Classes\SystemFileAssociations\.{e}\ShellEx\{ThumbHandlerKey}";
            try
            {
                if (enable) { using var k = Registry.CurrentUser.CreateSubKey(path); k!.SetValue("", ThumbsClsid); }
                else
                {
                    // nur unseren eigenen Eintrag entfernen, fremde Miniatur-Handler bleiben
                    using var k = Registry.CurrentUser.OpenSubKey(path);
                    if (string.Equals(k?.GetValue("") as string, ThumbsClsid, StringComparison.OrdinalIgnoreCase))
                        Registry.CurrentUser.DeleteSubKeyTree(path, false);
                }
            }
            catch { }
        }
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    private static string ExePath => Environment.ProcessPath ?? "LuxoraView.exe";
    public static string ProgId(string ext) => "LuxoraView." + ext.TrimStart('.').ToLowerInvariant();

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
    private const int SHCNE_ASSOCCHANGED = 0x08000000;

    // ------------------------------------------------------------ Registrierung
    public static void Register(IEnumerable<string> extensions, bool claimUnassigned = false)
    {
        var exts = extensions.Select(e => e.TrimStart('.').ToLowerInvariant()).Distinct().ToList();
        var exe = ExePath;
        var cmd = $"\"{exe}\" \"%1\"";

        using (var app = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{Path.GetFileName(exe)}"))
        {
            app!.SetValue("FriendlyAppName", "LuxoraView");
            using var c = app.CreateSubKey(@"shell\open\command");
            c!.SetValue("", cmd);
            using var st = app.CreateSubKey("SupportedTypes");
            foreach (var e in exts) st!.SetValue("." + e, "");
        }

        using (var cap = Registry.CurrentUser.CreateSubKey($@"Software\{AppKeyName}\Capabilities"))
        {
            cap!.SetValue("ApplicationName", "LuxoraView");
            cap.SetValue("ApplicationDescription", "Schneller, moderner Fotoviewer");
            using var fa = cap.CreateSubKey("FileAssociations");
            foreach (var e in exts) fa!.SetValue("." + e, ProgId(e));
        }
        using (var reg = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            reg!.SetValue(AppKeyName, $@"Software\{AppKeyName}\Capabilities");

        foreach (var e in exts)
        {
            var info = FormatCatalog.Formats.FirstOrDefault(f => f.Ext == e);
            using (var pk = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId(e)}"))
            {
                pk!.SetValue("", (info?.DisplayName ?? e.ToUpperInvariant()) + "-Datei");
                using (var di = pk.CreateSubKey("DefaultIcon")) di!.SetValue("", $"\"{exe}\",0");
                using (var oc = pk.CreateSubKey(@"shell\open\command")) oc!.SetValue("", cmd);
                using (var ow = pk.CreateSubKey(@"shell\open")) ow!.SetValue("FriendlyAppName", "LuxoraView");

                // Explorer-Miniaturen (Große/Mittlere Symbole) beibehalten: Windows-Foto-Vorschauhandler (WIC)
                if (info?.Kind != FormatKind.Video)
                {
                    using var th = pk.CreateSubKey(@"ShellEx\" + ThumbHandlerKey);
                    th!.SetValue("", ThumbsExts.Contains(e) && ThumbsProviderInstalled() ? ThumbsClsid : WicThumbProvider);
                }
            }
            using (var owp = Registry.CurrentUser.CreateSubKey($@"Software\Classes\.{e}\OpenWithProgids"))
                owp!.SetValue(ProgId(e), Array.Empty<byte>(), RegistryValueKind.None);

            // Endung hat noch gar keine Zuordnung → LuxoraView kann sie ohne UserChoice direkt übernehmen
            if (claimUnassigned && string.IsNullOrEmpty(CurrentProgId(e)))
            {
                using var ek = Registry.CurrentUser.CreateSubKey($@"Software\Classes\.{e}");
                ek!.SetValue("", ProgId(e));
            }
        }
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Unregister(IEnumerable<string> extensions)
    {
        foreach (var raw in extensions)
        {
            var e = raw.TrimStart('.').ToLowerInvariant();
            try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\{ProgId(e)}", false); } catch { }
            try
            {
                using var ek = Registry.CurrentUser.OpenSubKey($@"Software\Classes\.{e}", true);
                if (string.Equals(ek?.GetValue("") as string, ProgId(e), StringComparison.OrdinalIgnoreCase)) ek!.SetValue("", "");
            }
            catch { }
            try
            {
                using var owp = Registry.CurrentUser.OpenSubKey($@"Software\Classes\.{e}\OpenWithProgids", true);
                owp?.DeleteValue(ProgId(e), false);
            }
            catch { }
            try
            {
                using var fa = Registry.CurrentUser.OpenSubKey($@"Software\{AppKeyName}\Capabilities\FileAssociations", true);
                fa?.DeleteValue("." + e, false);
            }
            catch { }
        }
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void UnregisterEverything()
    {
        Unregister(FormatCatalog.Formats.Select(f => f.Ext));
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\{AppKeyName}", false); } catch { }
        try { using var r = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true); r?.DeleteValue(AppKeyName, false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\Applications\{Path.GetFileName(ExePath)}", false); } catch { }
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
    }

    // ------------------------------------------------------------ Status
    public static bool IsRegistered(string ext)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey($@"Software\Classes\.{ext.TrimStart('.')}\OpenWithProgids");
            return k?.GetValueNames().Contains(ProgId(ext), StringComparer.OrdinalIgnoreCase) == true;
        }
        catch { return false; }
    }

    /// <summary>ProgID, die Windows derzeit für die Endung verwendet (Benutzerwahl, sonst Systemstandard).</summary>
    public static string? CurrentProgId(string ext)
    {
        ext = "." + ext.TrimStart('.');
        try
        {
            using var uc = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{ext}\UserChoice");
            var v = uc?.GetValue("ProgId") as string;
            if (!string.IsNullOrEmpty(v)) return v;
        }
        catch { }
        try
        {
            using var k = Registry.ClassesRoot.OpenSubKey(ext);
            return k?.GetValue("") as string;
        }
        catch { return null; }
    }

    public static bool IsDefault(string ext) =>
        CurrentProgId(ext)?.StartsWith("LuxoraView.", StringComparison.OrdinalIgnoreCase) == true;

    public static string DescribeCurrent(string ext)
    {
        var prog = CurrentProgId(ext);
        if (string.IsNullOrEmpty(prog)) return Loc.T("– nicht zugeordnet –");
        if (prog.StartsWith("LuxoraView.", StringComparison.OrdinalIgnoreCase)) return "LuxoraView";
        try
        {
            using var k = Registry.ClassesRoot.OpenSubKey(prog);
            var friendly = k?.GetValue("") as string;
            if (!string.IsNullOrWhiteSpace(friendly)) return friendly!;
        }
        catch { }
        return prog;
    }

    public static string PreviewHint(string ext)
    {
        var info = FormatCatalog.Formats.FirstOrDefault(f => f.Ext == ext);
        if (info?.Kind == FormatKind.Raw) return Loc.T("Vorschau über „RAW-Bilderweiterung“");
        return ext switch
        {
            "jpg" or "jpeg" or "jpe" or "jfif" or "png" or "bmp" or "gif" or "tif" or "tiff" or "ico" => Loc.T("Windows-Vorschau integriert"),
            "webp" or "avif" or "heic" or "heif" or "jxl" => Loc.T("Vorschau über Windows-Codec (Store-Erweiterung)"),
            "webm" => Loc.T("Videovorschau (Windows-Codec)"),
            _ => info?.Kind is FormatKind.Affinity or FormatKind.Photoshop or FormatKind.Vector or FormatKind.Other
                ? Loc.T("Keine Windows-Vorschau ohne Zusatz-Handler (Symbol)") : ""
        };
    }

    // ------------------------------------------------------------ Windows-Dialoge
    public static void OpenDefaultAppsSettings()
    {
        try { Process.Start(new ProcessStartInfo($"ms-settings:defaultapps?registeredAppUser={AppKeyName}") { UseShellExecute = true }); }
        catch { try { Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true }); } catch { } }
    }

    /// <summary>Klassischer „Öffnen mit“-Dialog für eine Endung (mit „Immer diese App verwenden“).</summary>
    public static void OpenWithDialog(string ext)
    {
        var dir = Path.Combine(Path.GetTempPath(), "LuxoraView");
        Directory.CreateDirectory(dir);
        var sample = Path.Combine(dir, "beispiel." + ext.TrimStart('.'));
        if (!File.Exists(sample)) File.WriteAllBytes(sample, Array.Empty<byte>());
        Process.Start(new ProcessStartInfo("rundll32.exe", $"shell32.dll,OpenAs_RunDLL \"{sample}\"") { UseShellExecute = true });
    }
}
