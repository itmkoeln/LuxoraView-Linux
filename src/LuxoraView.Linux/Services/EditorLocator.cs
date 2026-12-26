using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// Sucht beim Erststart nach installierten Linux-Bildbearbeitungsprogrammen
/// (GIMP, Krita, Pinta, darktable, RawTherapee – nativ oder als Flatpak).
/// Ist nichts vorhanden, wird die Schaltfläche in der Oberfläche einfach nicht angezeigt.
/// </summary>
public static class EditorLocator
{
    private const string FlatpakPrefix = "flatpak:";

    private static readonly (string Command, string FlatpakId, string DisplayName)[] Candidates =
    {
        ("gimp",        "org.gimp.GIMP",                  "GIMP"),
        ("krita",       "org.kde.krita",                  "Krita"),
        ("pinta",       "com.github.PintaProject.Pinta",  "Pinta"),
        ("darktable",   "org.darktable.Darktable",        "darktable"),
        ("rawtherapee", "com.rawtherapee.RawTherapee",    "RawTherapee"),
    };

    public static void EnsureLookup(bool force = false)
    {
        var s = SettingsStore.Current;
        if (s.EditorLookupDone && !force) return;

        if (!string.IsNullOrEmpty(s.EditorPath) && IsStoredEditorValid(s.EditorPath) && !force)
        {
            s.EditorLookupDone = true;
            SettingsStore.Save();
            return;
        }

        var found = FindEditor();
        s.EditorPath = found?.path ?? "";
        s.EditorName = found?.name ?? "";
        s.EditorLookupDone = true;
        SettingsStore.Save();
    }

    public static bool HasEditor =>
        !string.IsNullOrEmpty(SettingsStore.Current.EditorPath) &&
        (SettingsStore.Current.EditorPath.StartsWith(FlatpakPrefix, StringComparison.Ordinal) ||
         !Path.IsPathRooted(SettingsStore.Current.EditorPath) ||
         File.Exists(SettingsStore.Current.EditorPath) ||
         PlatformPaths.IsFlatpak);

    /// <summary>Alias für <see cref="HasEditor"/>.</summary>
    public static bool IsAvailable => HasEditor;

    /// <summary>Anzeigename des gefundenen Bildbearbeitungsprogramms (oder leer).</summary>
    public static string Name => SettingsStore.Current.EditorName;

    public static void Open(string file)
    {
        var s = SettingsStore.Current;
        if (!HasEditor || string.IsNullOrWhiteSpace(file)) return;

        if (s.EditorPath.StartsWith(FlatpakPrefix, StringComparison.Ordinal))
        {
            var appId = s.EditorPath[FlatpakPrefix.Length..];
            HostCommand.Start("flatpak", "run", appId, file);
        }
        else
        {
            HostCommand.Start(s.EditorPath, file);
        }
    }

    private static bool IsStoredEditorValid(string editorPath)
    {
        if (editorPath.StartsWith(FlatpakPrefix, StringComparison.Ordinal))
            return IsFlatpakAppInstalled(editorPath[FlatpakPrefix.Length..]);
        return HostCommand.Exists(editorPath);
    }

    private static (string path, string name)? FindEditor()
    {
        // 1) Nativ installierte Programme im PATH (bzw. Host-PATH bei Flatpak)
        foreach (var (cmd, _, name) in Candidates)
        {
            if (PlatformPaths.Which(cmd) is { } localPath)
                return (localPath, name);
            if (HostCommand.Exists(cmd))
                return (cmd, name);
        }

        // 2) Als Flatpak installierte Programme
        if (HostCommand.Exists("flatpak"))
        {
            foreach (var (_, flatpakId, name) in Candidates)
            {
                if (IsFlatpakAppInstalled(flatpakId))
                    return (FlatpakPrefix + flatpakId, name);
            }
        }

        return null;
    }

    private static bool IsFlatpakAppInstalled(string appId)
    {
        try
        {
            var (code, _, _) = Task.Run(() => HostCommand.RunAsync(
                "flatpak",
                new[] { "info", appId },
                timeoutMs: 5000)).GetAwaiter().GetResult();
            return code == 0;
        }
        catch
        {
            return false;
        }
    }
}
