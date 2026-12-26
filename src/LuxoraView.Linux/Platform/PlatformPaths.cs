using System.Diagnostics;
using System.Security.Cryptography;

namespace LuxoraView.Platform;

/// <summary>XDG-Verzeichnisse und Datei-Rechte.</summary>
public static class PlatformPaths
{
    public static string ConfigHome => Xdg("XDG_CONFIG_HOME", ".config", Environment.SpecialFolder.ApplicationData);
    public static string CacheHome => Xdg("XDG_CACHE_HOME", ".cache", Environment.SpecialFolder.LocalApplicationData);
    public static string DataHome => Xdg("XDG_DATA_HOME", Path.Combine(".local", "share"), Environment.SpecialFolder.LocalApplicationData);
    public static string RuntimeDir => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } r ? r : Path.GetTempPath();

    /// <summary>Läuft die App in einer Flatpak-Sandbox?</summary>
    public static bool IsFlatpak => File.Exists("/.flatpak-info") || Environment.GetEnvironmentVariable("FLATPAK_ID") != null;
    /// <summary>Läuft die App als Snap?</summary>
    public static bool IsSnap => Environment.GetEnvironmentVariable("SNAP") != null;

    /// <summary>Verzeichnis der ausführbaren Datei bzw. der mitgelieferten Dateien (Lizenzen, Thumbnailer).</summary>
    public static string AppDir => AppContext.BaseDirectory;

    private static string Xdg(string env, string homeRel, Environment.SpecialFolder fallback)
    {
        var v = Environment.GetEnvironmentVariable(env);
        if (!string.IsNullOrEmpty(v) && Path.IsPathRooted(v)) return v;
        if (OperatingSystem.IsWindows()) return Environment.GetFolderPath(fallback);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), homeRel);
    }

    public static void RestrictToOwner(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
    }

    /// <summary>Sucht ein Programm im PATH (wie <c>which</c>).</summary>
    public static string? Which(string exe)
    {
        if (Path.IsPathRooted(exe)) return File.Exists(exe) ? exe : null;
        var path = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var p = Path.Combine(dir, exe);
            if (File.Exists(p)) return p;
            if (OperatingSystem.IsWindows() && File.Exists(p + ".exe")) return p + ".exe";
        }
        return null;
    }
}

/// <summary>Kleiner Helfer, um externe Programme zu starten.</summary>
public static class Proc
{
    /// <summary>Startet ein Programm ohne auf das Ende zu warten. Gibt false zurück, wenn es nicht gestartet werden konnte.</summary>
    public static bool Start(string exe, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            return p != null;
        }
        catch { return false; }
    }

    /// <summary>Führt ein Programm aus und liefert Exit-Code, Standardausgabe und Fehlerausgabe.</summary>
    public static async Task<(int Code, string StdOut, string StdErr)> RunAsync(string exe, IEnumerable<string> args,
        string? stdin = null, CancellationToken ct = default, int timeoutMs = 120_000)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin != null
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException(exe);
        if (stdin != null) { await p.StandardInput.WriteAsync(stdin); p.StandardInput.Close(); }
        var o = p.StandardOutput.ReadToEndAsync(ct);
        var e = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        return (p.ExitCode, await o, await e);
    }

    /// <summary>Öffnet eine Datei, einen Ordner oder eine URL mit dem Standardprogramm (xdg-open bzw. Portal).</summary>
    public static bool Open(string target)
    {
        if (OperatingSystem.IsWindows())
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return true; } catch { return false; }
        }
        if (PlatformPaths.Which("xdg-open") is { } xo && Start(xo, target)) return true;
        if (PlatformPaths.Which("gio") is { } gio && Start(gio, "open", target)) return true;
        return false;
    }
}

/// <summary>Schlüssel für <see cref="Services.SecretProtector"/>: libsecret (secret-tool) oder Datei mit Rechten 0600.</summary>
internal static class SecretKeyStore
{
    private const string Attr1 = "application", Val1 = "io.luxoraview.LuxoraView", Attr2 = "purpose", Val2 = "settings-key";

    public static byte[] LoadOrCreate()
    {
        // 1) Schlüsselbund
        var st = PlatformPaths.Which("secret-tool");
        if (st != null)
        {
            try
            {
                var (code, outp, _) = Proc.RunAsync(st, new[] { "lookup", Attr1, Val1, Attr2, Val2 }, timeoutMs: 8000).GetAwaiter().GetResult();
                if (code == 0 && TryKey(outp.Trim(), out var k)) return k;
                var nk = RandomNumberGenerator.GetBytes(32);
                var (c2, _, _) = Proc.RunAsync(st, new[] { "store", "--label=LuxoraView", Attr1, Val1, Attr2, Val2 },
                    Convert.ToBase64String(nk), timeoutMs: 30000).GetAwaiter().GetResult();
                if (c2 == 0) return nk;
            }
            catch { }
        }

        // 2) Schlüsseldatei
        var dir = Path.Combine(PlatformPaths.ConfigHome, "LuxoraView");
        var file = Path.Combine(dir, ".key");
        try
        {
            if (File.Exists(file) && TryKey(File.ReadAllText(file).Trim(), out var fk)) return fk;
            Directory.CreateDirectory(dir);
            var key = RandomNumberGenerator.GetBytes(32);
            File.WriteAllText(file, Convert.ToBase64String(key));
            PlatformPaths.RestrictToOwner(file);
            return key;
        }
        catch
        {
            return SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName + Environment.MachineName + "LuxoraView"));
        }
    }

    private static bool TryKey(string b64, out byte[] key)
    {
        key = Array.Empty<byte>();
        try { key = Convert.FromBase64String(b64); return key.Length == 32; } catch { return false; }
    }
}
