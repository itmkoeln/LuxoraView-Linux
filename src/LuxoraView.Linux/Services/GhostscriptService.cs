using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// Erkennt Ghostscript (<c>gs</c>, für EPS/PS/PDF in voller Auflösung über ImageMagick) und
/// installiert es bei Bedarf über PackageKit (<c>pkcon</c>) bzw. nennt den passenden Befehl je Distribution.
/// </summary>
public static class GhostscriptService
{
    public static bool IsInstalled()
    {
        if (HostCommand.Exists("gs")) return true;
        if (OperatingSystem.IsWindows() && HostCommand.Exists("gswin64c")) return true;
        return false;
    }

    /// <summary>
    /// Installiert Ghostscript per PackageKit (<c>pkcon install -y ghostscript</c>), sofern verfügbar.
    /// Gibt null bei Erfolg oder eine verständliche Meldung (mit Paketbefehl je Distribution) zurück.
    /// </summary>
    public static async Task<string?> InstallAsync()
    {
        if (IsInstalled()) return null;

        if (PlatformPaths.IsFlatpak)
            return Loc.T("Ghostscript ist im Flatpak-Paket bereits enthalten.");

        if (!OperatingSystem.IsWindows() && HostCommand.Exists("pkcon"))
        {
            var (code, _, stderr) = await HostCommand.RunAsync(
                "pkcon",
                new[] { "install", "-y", "ghostscript" },
                timeoutMs: 10 * 60 * 1000).ConfigureAwait(false);

            if (IsInstalled()) return null;

            var cmd = DistroInstallCommand("ghostscript");
            var detail = string.IsNullOrWhiteSpace(stderr) ? $"Exitcode {code}" : stderr.Trim();
            return Loc.F("Automatische Installation fehlgeschlagen ({0}).\nBitte installieren Sie Ghostscript manuell:\n{1}", detail, cmd);
        }

        return Loc.F("Bitte installieren Sie Ghostscript über Ihre Paketverwaltung:\n{0}", DistroInstallCommand("ghostscript"));
    }

    public const string DownloadUrl = "https://ghostscript.com/releases/gsdnld.html";

    /// <summary>Ermittelt den passenden Installationsbefehl anhand von <c>/etc/os-release</c> (ID / ID_LIKE).</summary>
    internal static string DistroInstallCommand(params string[] packages)
    {
        var pkgs = string.Join(" ", packages);
        var tokens = ReadOsReleaseTokens();

        if (tokens.Contains("debian") || tokens.Contains("ubuntu") || tokens.Contains("linuxmint") || tokens.Contains("pop"))
            return $"sudo apt install {pkgs}";
        if (tokens.Contains("fedora") || tokens.Contains("rhel") || tokens.Contains("centos") || tokens.Contains("rocky") || tokens.Contains("almalinux"))
            return $"sudo dnf install {pkgs}";
        if (tokens.Contains("opensuse") || tokens.Contains("opensuse-tumbleweed") || tokens.Contains("opensuse-leap") || tokens.Contains("suse") || tokens.Contains("sles"))
            return $"sudo zypper install {pkgs}";
        if (tokens.Contains("arch") || tokens.Contains("manjaro") || tokens.Contains("endeavouros") || tokens.Contains("cachyos"))
            return $"sudo pacman -S {pkgs}";
        if (tokens.Contains("alpine"))
            return $"sudo apk add {pkgs}";

        return $"sudo apt install {pkgs}   # bzw. dnf / zypper / pacman";
    }

    private static HashSet<string> ReadOsReleaseTokens()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists("/etc/os-release")) return set;
            foreach (var raw in File.ReadLines("/etc/os-release"))
            {
                var line = raw.Trim();
                if (line.StartsWith("ID=", StringComparison.OrdinalIgnoreCase))
                    AddTokens(set, line[3..]);
                else if (line.StartsWith("ID_LIKE=", StringComparison.OrdinalIgnoreCase))
                    AddTokens(set, line[8..]);
            }
        }
        catch { }
        return set;
    }

    private static void AddTokens(HashSet<string> set, string value)
    {
        var cleaned = value.Trim().Trim('"', '\'');
        foreach (var part in cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            set.Add(part);
    }
}
