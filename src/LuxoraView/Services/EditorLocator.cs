using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace LuxoraView.Services;

/// <summary>
/// Sucht beim Erststart, ob Affinity (Photo 1/2 oder die neue Affinity-App) installiert ist:
/// Programme-und-Features-Einträge (Systemsteuerung), bekannte Installationspfade, App-Execution-Aliase (Store).
/// Ist nichts vorhanden, wird die Schaltfläche in der Oberfläche einfach nicht angezeigt.
/// </summary>
public static class EditorLocator
{
    public static void EnsureLookup(bool force = false)
    {
        var s = SettingsStore.Current;
        if (s.EditorLookupDone && !force) return;

        if (!string.IsNullOrEmpty(s.EditorPath) && File.Exists(s.EditorPath) && !force)
        {
            s.EditorLookupDone = true;
            SettingsStore.Save();
            return;
        }

        var found = FindAffinity();
        s.EditorPath = found?.path ?? "";
        s.EditorName = found?.name ?? "";
        s.EditorLookupDone = true;
        SettingsStore.Save();
    }

    public static bool HasEditor => !string.IsNullOrEmpty(SettingsStore.Current.EditorPath) && File.Exists(SettingsStore.Current.EditorPath);

    public static void Open(string file)
    {
        var s = SettingsStore.Current;
        if (!HasEditor) return;
        Process.Start(new ProcessStartInfo(s.EditorPath) { UseShellExecute = false, ArgumentList = { file } });
    }

    private static (string path, string name)? FindAffinity()
    {
        // 1) Systemsteuerung: Programme und Features
        foreach (var (hive, view) in new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Default)
        })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;
                foreach (var sub in uninstall.GetSubKeyNames())
                {
                    using var k = uninstall.OpenSubKey(sub);
                    var display = k?.GetValue("DisplayName") as string;
                    if (display == null || !display.StartsWith("Affinity", StringComparison.OrdinalIgnoreCase)) continue;
                    // Designer/Publisher allein sind kein Foto-Editor, aber als Übergabeziel brauchbar -> Photo bevorzugen
                    if (display.Contains("Designer", StringComparison.OrdinalIgnoreCase) ||
                        display.Contains("Publisher", StringComparison.OrdinalIgnoreCase)) continue;

                    var exe = ExeFromKey(k!);
                    if (exe != null) return (exe, display);
                }
            }
            catch { }
        }

        // 2) bekannte Pfade
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new (string, string)[]
        {
            (Path.Combine(pf, "Affinity", "Affinity", "Affinity.exe"), "Affinity"),
            (Path.Combine(pf, "Affinity", "Photo 2", "Photo.exe"), "Affinity Photo 2"),
            (Path.Combine(pf, "Affinity", "Photo", "Photo.exe"), "Affinity Photo"),
            (Path.Combine(pf, "Serif", "Affinity Photo 2", "Photo.exe"), "Affinity Photo 2"),
            (Path.Combine(local, "Programs", "Affinity", "Affinity", "Affinity.exe"), "Affinity"),
            (Path.Combine(local, "Programs", "Affinity", "Photo 2", "Photo.exe"), "Affinity Photo 2"),
        };
        foreach (var (p, n) in candidates)
            if (File.Exists(p)) return (p, n);

        // 3) Store-Aliase
        try
        {
            var apps = Path.Combine(local, "Microsoft", "WindowsApps");
            if (Directory.Exists(apps))
            {
                var alias = Directory.EnumerateFiles(apps, "*ffinity*.exe").FirstOrDefault();
                if (alias != null) return (alias, "Affinity (Store)");
            }
        }
        catch { }

        return null;
    }

    private static string? ExeFromKey(RegistryKey k)
    {
        var icon = (k.GetValue("DisplayIcon") as string)?.Trim('"');
        if (!string.IsNullOrEmpty(icon))
        {
            var comma = icon.LastIndexOf(',');
            if (comma > 3) icon = icon[..comma];
            icon = icon.Trim('"');
            if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon)) return icon;
        }
        var loc = k.GetValue("InstallLocation") as string;
        if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc))
        {
            foreach (var name in new[] { "Photo.exe", "Affinity.exe" })
            {
                var p = Path.Combine(loc, name);
                if (File.Exists(p)) return p;
            }
        }
        return null;
    }
}
