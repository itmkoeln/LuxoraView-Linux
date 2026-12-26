using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// Scannen unter Linux über SANE (<c>scanimage --format=png</c>).
/// Ist <c>scanimage</c> nicht installiert, wird alternativ <c>simple-scan</c> oder <c>skanlite</c> gestartet.
/// </summary>
public static class ScanService
{
    /// <summary>
    /// Scannt über das erste von SANE gefundene Gerät in eine PNG-Datei und liefert deren Pfad zurück.
    /// Wird stattdessen eine externe Scan-Oberfläche gestartet, wird null zurückgegeben.
    /// </summary>
    public static string? Acquire() =>
        Task.Run(() => AcquireAsync()).GetAwaiter().GetResult();

    /// <summary>Asynchrone Variante von <see cref="Acquire"/>.</summary>
    public static async Task<string?> AcquireAsync(CancellationToken ct = default)
    {
        if (HostCommand.Exists("scanimage"))
        {
            var (listCode, listOut, _) = await HostCommand.RunAsync(
                "scanimage", new[] { "-L" }, ct: ct, timeoutMs: 20_000).ConfigureAwait(false);

            if (listCode != 0 || !HasSaneDevice(listOut))
                throw new InvalidOperationException(Loc.T("Es wurde kein Scanner gefunden."));

            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            var dir = string.IsNullOrWhiteSpace(baseDir)
                ? Path.Combine(Path.GetTempPath(), "LuxoraView", "Scans")
                : Path.Combine(baseDir, "LuxoraView Scans");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}.png");

            var (scanCode, scanErr) = await HostCommand.RunToFileAsync(
                "scanimage", new[] { "--format=png" }, path, ct, timeoutMs: 180_000).ConfigureAwait(false);

            if (scanCode == 0 && File.Exists(path) && new FileInfo(path).Length > 0)
                return path;

            try { if (File.Exists(path)) File.Delete(path); } catch { }
            var msg = string.IsNullOrWhiteSpace(scanErr) ? $"Exitcode {scanCode}" : scanErr.Trim();
            throw new InvalidOperationException(Loc.F("Scan fehlgeschlagen: {0}", msg));
        }

        // Alternative: grafische Scan-Anwendung starten
        foreach (var gui in new[] { "simple-scan", "skanlite" })
        {
            if (HostCommand.Exists(gui) && HostCommand.Start(gui))
                return null;
        }

        throw new InvalidOperationException(
            Loc.T("SANE (scanimage) ist nicht installiert. Bitte installieren Sie „sane-utils“ oder „simple-scan“."));
    }

    private static bool HasSaneDevice(string output)
    {
        if (string.IsNullOrWhiteSpace(output)) return false;
        foreach (var line in output.Split('\n'))
        {
            if (line.TrimStart().StartsWith("device `", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
