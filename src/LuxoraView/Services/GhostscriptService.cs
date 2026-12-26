using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace LuxoraView.Services;

/// <summary>Erkennt Ghostscript (für EPS in voller Auflösung) und installiert es bei Bedarf über winget.</summary>
public static class GhostscriptService
{
    public static bool IsInstalled()
    {
        try
        {
            foreach (var root in new[] { @"SOFTWARE\GPL Ghostscript", @"SOFTWARE\Artifex Ghostscript", @"SOFTWARE\AFPL Ghostscript" })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var k = b.OpenSubKey(root);
                    if (k != null && k.GetSubKeyNames().Length > 0) return true;
                }
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramW6432") })
            {
                if (string.IsNullOrEmpty(pf)) continue;
                var gs = Path.Combine(pf, "gs");
                if (Directory.Exists(gs) && Directory.EnumerateFiles(gs, "gswin64c.exe", SearchOption.AllDirectories).Any()) return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>Startet „winget install ArtifexSoftware.GhostScript“ (mit UAC) und wartet. Gibt Fehlertext oder null zurück.</summary>
    public static async Task<string?> InstallAsync()
    {
        return await Task.Run<string?>(() =>
        {
            try
            {
                var psi = new ProcessStartInfo("winget.exe",
                    "install --id ArtifexSoftware.GhostScript -e --accept-package-agreements --accept-source-agreements")
                { UseShellExecute = true };
                using var p = Process.Start(psi);
                if (p == null) return Loc.T("winget konnte nicht gestartet werden.");
                if (!p.WaitForExit(10 * 60 * 1000)) return Loc.T("Installation nicht abgeschlossen (Zeitüberschreitung).");
                return IsInstalled() ? null : Loc.F("Installation nicht abgeschlossen (Exitcode {0}).", p.ExitCode);
            }
            catch (Exception ex)
            {
                return Loc.T("winget nicht verfügbar: ") + ex.Message;
            }
        });
    }

    public const string DownloadUrl = "https://ghostscript.com/releases/gsdnld.html";
}
