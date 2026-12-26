using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace LuxoraView.Services;

/// <summary>
/// Nur eine LuxoraView-Instanz pro Benutzer: Weitere Starts (z. B. 7 markierte Bilder im Explorer öffnen) schicken ihren Dateipfad
/// per Named Pipe an die laufende Instanz und beenden sich; angezeigt wird immer die zuletzt geöffnete Datei.
/// </summary>
public static class SingleInstance
{
    private static Mutex? _mutex;
    private static string Id => Environment.UserDomainName + "." + Environment.UserName;
    private static string PipeName => "LuxoraView.Pipe." + Id + "." + System.Diagnostics.Process.GetCurrentProcess().SessionId;

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int dwProcessId);

    /// <summary>true = diese Instanz ist die erste (Primärinstanz).</summary>
    public static bool BecomePrimary()
    {
        _mutex = new Mutex(true, @"Local\LuxoraView.Single." + Id, out bool created);
        return created;
    }

    /// <summary>Pfad (oder leer = nur in den Vordergrund holen) an die laufende Instanz senden. false = nicht erreichbar.</summary>
    public static bool SendToPrimary(string? path)
    {
        try
        {
            AllowSetForegroundWindow(-1);   // ASFW_ANY: die Primärinstanz darf sich in den Vordergrund holen
            using var c = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            c.Connect(6000);                // Primärinstanz startet evtl. noch
            using var w = new StreamWriter(c, new UTF8Encoding(false));
            w.Write(string.IsNullOrEmpty(path) ? "" : Path.GetFullPath(path));
            w.Flush();
            return true;
        }
        catch { return false; }
    }

    /// <summary>Hört auf Pfade weiterer Instanzen; <paramref name="onPath"/> wird im Hintergrund-Thread aufgerufen (Leerstring = nur aktivieren).</summary>
    public static void StartServer(Action<string> onPath)
    {
        Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync();
                    using var r = new StreamReader(server, new UTF8Encoding(false));
                    // ein Client, der sich verbindet und nichts sendet, darf den Server nicht blockieren
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    var sb = new StringBuilder();
                    var buf = new char[512];
                    int n;
                    while (sb.Length <= 4096 && (n = await r.ReadAsync(buf.AsMemory(), cts.Token)) > 0)
                        sb.Append(buf, 0, n);
                    if (sb.Length <= 4096) onPath(sb.ToString().Trim());
                }
                catch { await Task.Delay(200); }
            }
        });
    }
}
