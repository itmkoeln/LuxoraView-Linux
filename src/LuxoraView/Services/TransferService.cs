using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using FluentFTP;
using Renci.SshNet;

namespace LuxoraView.Services;

/// <summary>Kopieren/Hochladen in konfigurierte Ziele: lokaler Ordner/Laufwerk/UNC (z. B. Sync-Ordner von Resilio, pCloud, OneDrive, Nextcloud), WebDAV, FTPS, SFTP.</summary>
public static class TransferService
{
    public static async Task UploadAsync(UploadTarget t, string localFile, IProgress<double>? progress, CancellationToken ct)
    {
        if (!File.Exists(localFile)) throw new FileNotFoundException(Loc.T("Quelldatei nicht gefunden."), localFile);
        switch (t.Kind)
        {
            case UploadKind.Folder: await CopyToFolderAsync(t, localFile, progress, ct); break;
            case UploadKind.WebDav: await WebDavAsync(t, localFile, progress, ct); break;
            case UploadKind.Ftps: await FtpsAsync(t, localFile, progress, ct); break;
            case UploadKind.Sftp: await Task.Run(() => Sftp(t, localFile, progress), ct); break;
        }
    }

    public static async Task<string> TestAsync(UploadTarget t, CancellationToken ct)
    {
        try
        {
            switch (t.Kind)
            {
                case UploadKind.Folder:
                    return Directory.Exists(t.Location) ? Loc.T("OK – Ordner erreichbar.") : Loc.T("Ordner nicht gefunden oder nicht erreichbar.");
                case UploadKind.WebDav:
                {
                    using var http = CreateHttp(t);
                    var req = new HttpRequestMessage(new HttpMethod("PROPFIND"), t.Location.TrimEnd('/') + "/");
                    req.Headers.Add("Depth", "0");
                    var resp = await http.SendAsync(req, ct);
                    return resp.IsSuccessStatusCode || (int)resp.StatusCode == 207 ? Loc.T("OK – WebDAV erreichbar.") : Loc.F("Fehler: HTTP {0} {1}", (int)resp.StatusCode, resp.ReasonPhrase);
                }
                case UploadKind.Ftps:
                {
                    using var c = MakeFtp(t);
                    await c.Connect(ct);
                    await c.Disconnect(ct);
                    return Loc.T("OK – FTPS-Verbindung hergestellt.");
                }
                case UploadKind.Sftp:
                    await Task.Run(() => { using var c = MakeSftp(t); c.Connect(); c.Disconnect(); }, ct);
                    return Loc.T("OK – SFTP-Verbindung hergestellt.");
            }
        }
        catch (Exception ex) { return Loc.T("Fehler: ") + ex.Message; }
        return "";
    }

    // ------------------------------------------------------------ Ordner
    private static async Task CopyToFolderAsync(UploadTarget t, string src, IProgress<double>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(t.Location)) throw new InvalidOperationException(Loc.T("Kein Zielordner angegeben."));
        Directory.CreateDirectory(t.Location);
        var dest = Path.Combine(t.Location, Path.GetFileName(src));
        if (!t.Overwrite) dest = UniquePath(dest);

        if (string.Equals(Path.GetFullPath(dest), Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("Quelle und Ziel sind dieselbe Datei."));

        // erst in eine Teildatei schreiben und am Ende umbenennen: Sync-Ordner sehen nie eine halbe Datei, ein Abbruch hinterlässt nichts
        var part = dest + ".lvpart";
        const int buf = 1 << 20;
        try
        {
            await using (var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, buf, true))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, buf, true))
            {
                var b = new byte[buf];
                long total = input.Length, done = 0;
                int n;
                while ((n = await input.ReadAsync(b, ct)) > 0)
                {
                    await output.WriteAsync(b.AsMemory(0, n), ct);
                    done += n;
                    progress?.Report(total == 0 ? 1 : (double)done / total);
                }
            }
            File.Move(part, dest, t.Overwrite);
        }
        catch
        {
            try { if (File.Exists(part)) File.Delete(part); } catch { }
            throw;
        }
    }

    private static string UniquePath(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 2; i < 1000; i++)
        {
            var p = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(p)) return p;
        }
        return path;
    }

    // ------------------------------------------------------------ WebDAV
    private static HttpClient CreateHttp(UploadTarget t)
    {
        // Basic-Auth schickt Benutzer und Passwort nur Base64-kodiert – über http:// wäre das Klartext
        if (!string.IsNullOrEmpty(t.User) && Uri.TryCreate(t.Location, UriKind.Absolute, out var u) &&
            string.Equals(u.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("WebDAV mit Anmeldung nur über https:// – sonst würde das Passwort unverschlüsselt gesendet."));
        var handler = new HttpClientHandler();
        if (t.AcceptAnyCertificate) handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(30) };
        if (!string.IsNullOrEmpty(t.User))
        {
            var cred = Convert.ToBase64String(Encoding.UTF8.GetBytes(t.User + ":" + t.Password));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", cred);
        }
        return http;
    }

    private static async Task WebDavAsync(UploadTarget t, string src, IProgress<double>? progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(t.Location)) throw new InvalidOperationException(Loc.T("Keine WebDAV-URL angegeben."));
        using var http = CreateHttp(t);
        var baseUrl = t.Location.TrimEnd('/');

        // Unterordner anlegen (MKCOL), vorhandene ignorieren
        var segments = (t.RemoteDir ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        var url = baseUrl;
        foreach (var seg in segments)
        {
            url += "/" + Uri.EscapeDataString(seg);
            var mk = await http.SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), url), ct);
            // 201 erstellt, 405 existiert bereits – alles andere ignorieren wir hier, der PUT meldet echte Fehler
        }

        var name = Path.GetFileName(src);
        var target = url + "/" + Uri.EscapeDataString(name);
        if (!t.Overwrite)
        {
            var stem = Path.GetFileNameWithoutExtension(src);
            var ext = Path.GetExtension(src);
            for (int i = 2; i < 100; i++)
            {
                var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, target), ct);
                // nur ein Erfolg heißt „Datei gibt es schon“; 404, 405, 401 usw. → Name verwenden, der PUT meldet echte Fehler
                if (!head.IsSuccessStatusCode) break;
                target = url + "/" + Uri.EscapeDataString($"{stem} ({i}){ext}");
            }
        }

        progress?.Report(0.05);
        await using var fs = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var content = new StreamContent(fs);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var resp = await http.PutAsync(target, content, ct);
        if (!resp.IsSuccessStatusCode) throw new IOException(Loc.F("WebDAV-Upload fehlgeschlagen: HTTP {0} {1}", (int)resp.StatusCode, resp.ReasonPhrase));
        progress?.Report(1);
    }

    // ------------------------------------------------------------ FTPS
    private static AsyncFtpClient MakeFtp(UploadTarget t)
    {
        var port = t.Port > 0 ? t.Port : (t.ImplicitFtps ? 990 : 21);
        var c = new AsyncFtpClient(t.Location, t.User, t.Password, port);
        c.Config.EncryptionMode = t.ImplicitFtps ? FtpEncryptionMode.Implicit : FtpEncryptionMode.Explicit;
        c.Config.DataConnectionEncryption = true;
        if (t.AcceptAnyCertificate) c.Config.ValidateAnyCertificate = true;
        return c;
    }

    private static async Task FtpsAsync(UploadTarget t, string src, IProgress<double>? progress, CancellationToken ct)
    {
        using var c = MakeFtp(t);
        await c.Connect(ct);
        var dir = "/" + (t.RemoteDir ?? "").Trim('/');
        var name = Path.GetFileName(src);
        var remote = (dir == "/" ? "" : dir) + "/" + name;
        if (!t.Overwrite)
        {
            var stem = Path.GetFileNameWithoutExtension(src);
            var ext = Path.GetExtension(src);
            for (int i = 2; i < 100 && await c.FileExists(remote, ct); i++)
                remote = (dir == "/" ? "" : dir) + $"/{stem} ({i}){ext}";
        }
        var prog = new Progress<FtpProgress>(p => progress?.Report(Math.Clamp(p.Progress / 100.0, 0, 1)));
        var status = await c.UploadFile(src, remote, FtpRemoteExists.Overwrite, true, FtpVerify.None, prog, ct);
        await c.Disconnect(ct);
        if (status == FtpStatus.Failed) throw new IOException(Loc.T("FTPS-Upload fehlgeschlagen."));
        progress?.Report(1);
    }

    // ------------------------------------------------------------ SFTP
    /// <summary>Wird bei unbekanntem Hostkey aufgerufen (Host, Schlüsseltyp, Fingerprint) → true = vertrauen und merken. Setzt die UI.</summary>
    public static Func<string, string, string, bool>? ConfirmNewHostKey { get; set; }

    /// <summary>Wird bei GEÄNDERTEM Hostkey aufgerufen (möglicher Man-in-the-Middle). Verbindung wird immer abgelehnt.</summary>
    public static Action<string, string, string>? HostKeyChanged { get; set; }

    private static SftpClient MakeSftp(UploadTarget t)
    {
        var port = t.Port > 0 ? t.Port : 22;
        var methods = new List<AuthenticationMethod>();
        if (!string.IsNullOrWhiteSpace(t.KeyFile) && File.Exists(t.KeyFile))
        {
            var key = string.IsNullOrEmpty(t.Password) ? new PrivateKeyFile(t.KeyFile) : new PrivateKeyFile(t.KeyFile, t.Password);
            methods.Add(new PrivateKeyAuthenticationMethod(t.User, key));
        }
        else
        {
            methods.Add(new PasswordAuthenticationMethod(t.User, t.Password));
        }
        var client = new SftpClient(new ConnectionInfo(t.Location, port, t.User, methods.ToArray()));
        client.HostKeyReceived += (_, e) =>
        {
            var id = $"{t.Location}:{port}";
            var fp = e.FingerPrintSHA256;
            var pins = SettingsStore.Current.PinnedHostKeys;
            string? known;
            lock (SettingsStore.Sync) { pins.TryGetValue(id, out known); }
            if (known != null)
            {
                e.CanTrust = string.Equals(known, fp, StringComparison.Ordinal);
                if (!e.CanTrust) HostKeyChanged?.Invoke(id, e.HostKeyName, fp);
                return;
            }
            bool ok = ConfirmNewHostKey?.Invoke(id, e.HostKeyName, fp) ?? false;
            e.CanTrust = ok;
            if (ok) { lock (SettingsStore.Sync) { pins[id] = fp; } SettingsStore.Save(); }
        };
        return client;
    }

    private static void Sftp(UploadTarget t, string src, IProgress<double>? progress)
    {
        using var c = MakeSftp(t);
        c.Connect();

        var dir = "/" + (t.RemoteDir ?? "").Trim('/');
        // Verzeichnis rekursiv anlegen
        var cur = "";
        foreach (var seg in dir.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            cur += "/" + seg;
            if (!c.Exists(cur)) c.CreateDirectory(cur);
        }
        var prefix = dir == "/" ? "" : dir;
        var remote = prefix + "/" + Path.GetFileName(src);
        if (!t.Overwrite)
        {
            var stem = Path.GetFileNameWithoutExtension(src);
            var ext = Path.GetExtension(src);
            for (int i = 2; i < 100 && c.Exists(remote); i++) remote = prefix + $"/{stem} ({i}){ext}";
        }

        using var fs = File.OpenRead(src);
        long total = fs.Length;
        c.UploadFile(fs, remote, true, done => progress?.Report(total == 0 ? 1 : (double)done / total));
        c.Disconnect();
    }
}
