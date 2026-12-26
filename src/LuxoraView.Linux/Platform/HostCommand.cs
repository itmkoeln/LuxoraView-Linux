using System.Diagnostics;

namespace LuxoraView.Platform;

/// <summary>
/// Startet externe Programme. In einer Flatpak-Sandbox wird automatisch <c>flatpak-spawn --host</c>
/// vorangestellt, sofern das Programm nicht bereits innerhalb der Sandbox im PATH liegt.
/// Baut auf <see cref="Proc"/> und <see cref="PlatformPaths"/> auf.
/// </summary>
public static class HostCommand
{
    /// <summary>
    /// Löst ein Programm auf: liegt es lokal im PATH, wird es direkt zurückgegeben;
    /// unter Flatpak wird ansonsten <c>flatpak-spawn --host &lt;name&gt;</c> verwendet.
    /// </summary>
    public static (string Exe, string[] PrefixArgs)? Resolve(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;

        if (PlatformPaths.Which(name) is { } local)
            return (local, Array.Empty<string>());

        if (PlatformPaths.IsFlatpak && PlatformPaths.Which("flatpak-spawn") is { } spawn)
            return (spawn, new[] { "--host", name });

        return null;
    }

    /// <summary>Prüft, ob das Programm lokal oder (unter Flatpak) auf dem Host verfügbar ist.</summary>
    public static bool Exists(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        if (PlatformPaths.Which(name) != null) return true;

        if (PlatformPaths.IsFlatpak && PlatformPaths.Which("flatpak-spawn") is { } spawn)
        {
            try
            {
                var (code, _, _) = Task.Run(() => Proc.RunAsync(
                    spawn,
                    new[] { "--host", "sh", "-c", "command -v \"$1\" >/dev/null 2>&1", "_", name },
                    timeoutMs: 5000)).GetAwaiter().GetResult();
                return code == 0;
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Startet ein Programm ohne auf das Ende zu warten. Gibt false zurück, wenn es nicht gestartet werden konnte.</summary>
    public static bool Start(string name, params string[] args)
    {
        var resolved = Resolve(name);
        if (resolved == null) return false;
        var (exe, prefix) = resolved.Value;
        var fullArgs = prefix.Length == 0 ? args : prefix.Concat(args).ToArray();
        return Proc.Start(exe, fullArgs);
    }

    /// <summary>Führt ein Programm aus und liefert Exit-Code, Standardausgabe und Fehlerausgabe.</summary>
    public static async Task<(int Code, string StdOut, string StdErr)> RunAsync(
        string name,
        IEnumerable<string> args,
        string? stdin = null,
        CancellationToken ct = default,
        int timeoutMs = 120_000)
    {
        var resolved = Resolve(name);
        if (resolved == null)
            return (-1, "", $"Programm nicht gefunden: {name}");

        var (exe, prefix) = resolved.Value;
        var fullArgs = prefix.Length == 0 ? args : prefix.Concat(args);
        try
        {
            return await Proc.RunAsync(exe, fullArgs, stdin, ct, timeoutMs).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (-1, "", ex.Message);
        }
    }

    /// <summary>Führt ein Programm aus und schreibt dessen binäre Standardausgabe direkt in eine Datei (z. B. <c>scanimage --format=png</c>).</summary>
    public static async Task<(int Code, string StdErr)> RunToFileAsync(
        string name,
        IEnumerable<string> args,
        string outputPath,
        CancellationToken ct = default,
        int timeoutMs = 180_000)
    {
        var resolved = Resolve(name);
        if (resolved == null)
            return (-1, $"Programm nicht gefunden: {name}");

        var (exe, prefix) = resolved.Value;
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var a in prefix) psi.ArgumentList.Add(a);
        foreach (var a in args) psi.ArgumentList.Add(a);

        try
        {
            using var p = Process.Start(psi);
            if (p == null) return (-1, $"Programm konnte nicht gestartet werden: {name}");

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);

            var errTask = p.StandardError.ReadToEndAsync(cts.Token);
            await using (var fs = File.Create(outputPath))
            {
                await p.StandardOutput.BaseStream.CopyToAsync(fs, cts.Token).ConfigureAwait(false);
            }

            try
            {
                await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                throw;
            }

            return (p.ExitCode, await errTask.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
