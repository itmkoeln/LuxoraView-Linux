using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// Nur eine LuxoraView-Instanz pro Benutzer: Weitere Starts schicken ihren Dateipfad an die laufende Instanz
/// (Linux: Unix-Domain-Socket in $XDG_RUNTIME_DIR, Windows: Named Pipe) und beenden sich.
/// </summary>
public static class SingleInstance
{
    private const int MaxPayloadChars = 4096;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(3);

    private static Mutex? _mutex;
    private static Socket? _unixListener;
    private static string? _socketPath;

    private static string WinId => Environment.UserDomainName + "." + Environment.UserName;
    private static string PipeName => "LuxoraView.Pipe." + WinId + "." + System.Diagnostics.Process.GetCurrentProcess().SessionId;

    private static string UnixSocketPath
    {
        get
        {
            var user = Sanitize(Environment.UserName);
            return Path.Combine(PlatformPaths.RuntimeDir, $"luxoraview-{user}.sock");
        }
    }

    private static string Sanitize(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s) sb.Append(char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_');
        return sb.Length > 0 ? sb.ToString() : "user";
    }

    /// <summary>true = diese Instanz ist die erste (Primärinstanz).</summary>
    public static bool BecomePrimary()
    {
        if (OperatingSystem.IsWindows())
        {
            _mutex = new Mutex(true, @"Local\LuxoraView.Single." + WinId, out bool created);
            return created;
        }

        var path = UnixSocketPath;
        // Prüfen, ob bereits eine lebende Instanz auf dem Socket hört
        if (File.Exists(path))
        {
            if (CanConnectUnix(path)) return false;
            try { File.Delete(path); } catch { }
        }

        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            sock.Bind(new UnixDomainSocketEndPoint(path));
            sock.Listen(8);
            PlatformPaths.RestrictToOwner(path);
            _unixListener = sock;
            _socketPath = path;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupUnix();
            return true;
        }
        catch
        {
            // Parallel gestartete Instanz hat den Socket womöglich gerade gebunden
            return !CanConnectUnix(path);
        }
    }

    /// <summary>Pfad (oder leer = nur in den Vordergrund holen) an die laufende Instanz senden. false = nicht erreichbar.</summary>
    public static bool SendToPrimary(string? path)
    {
        var payload = string.IsNullOrEmpty(path) ? "" : Path.GetFullPath(path);

        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                c.Connect(6000);
                using var w = new StreamWriter(c, new UTF8Encoding(false));
                w.Write(payload);
                w.Flush();
                return true;
            }
            catch { return false; }
        }

        try
        {
            using var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            sock.Connect(new UnixDomainSocketEndPoint(UnixSocketPath));
            var bytes = Encoding.UTF8.GetBytes(payload);
            if (bytes.Length > 0) sock.Send(bytes);
            try { sock.Shutdown(SocketShutdown.Both); } catch { }
            return true;
        }
        catch { return false; }
    }

    /// <summary>Hört auf Pfade weiterer Instanzen; <paramref name="onPath"/> wird im Hintergrund-Thread aufgerufen (Leerstring = nur aktivieren).</summary>
    public static void StartServer(Action<string> onPath)
    {
        if (OperatingSystem.IsWindows())
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    try
                    {
                        await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                        await server.WaitForConnectionAsync();
                        var text = await ReadBoundedAsync(server);
                        if (text != null) onPath(text);
                    }
                    catch { await Task.Delay(200); }
                }
            });
            return;
        }

        var listener = _unixListener;
        if (listener == null) return;

        Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var client = await listener.AcceptAsync();
                    using var ns = new NetworkStream(client, ownsSocket: false);
                    var text = await ReadBoundedAsync(ns);
                    if (text != null) onPath(text);
                }
                catch (ObjectDisposedException) { break; }
                catch { await Task.Delay(200); }
            }
        });
    }

    /// <summary>Liest mit Timeout und Längenbegrenzung, damit ein hängender oder übergroßer Client den Server nicht blockiert.</summary>
    private static async Task<string?> ReadBoundedAsync(Stream stream)
    {
        using var r = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var cts = new CancellationTokenSource(ReadTimeout);
        var sb = new StringBuilder();
        var buf = new char[512];
        int n;
        while (sb.Length <= MaxPayloadChars && (n = await r.ReadAsync(buf.AsMemory(), cts.Token)) > 0)
            sb.Append(buf, 0, n);
        return sb.Length <= MaxPayloadChars ? sb.ToString().Trim() : null;
    }

    private static bool CanConnectUnix(string path)
    {
        try
        {
            using var sock = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            sock.Connect(new UnixDomainSocketEndPoint(path));
            return true;
        }
        catch { return false; }
    }

    private static void CleanupUnix()
    {
        try { _unixListener?.Dispose(); } catch { }
        _unixListener = null;
        if (_socketPath != null)
        {
            try { if (File.Exists(_socketPath)) File.Delete(_socketPath); } catch { }
            _socketPath = null;
        }
    }
}
