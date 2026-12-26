using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using LuxoraView.Dialogs;
using LuxoraView.Platform;

namespace LuxoraView.Services;

/// <summary>
/// E-Mail mit Bild als Anhang unter Linux. Reihenfolge:
/// 1) <c>xdg-email --attach &lt;file&gt; --subject &lt;name&gt;</c> (Standard-Mailprogramm),
/// 2) Thunderbird direkt (<c>thunderbird -compose</c>),
/// 3) Evolution direkt (<c>evolution mailto:?attach=…</c>),
/// 4) E-Mail-Entwurf als <c>.eml</c>-Datei mit Anhang (<c>X-Unsent: 1</c>),
/// 5) Datei in die Zwischenablage + <c>mailto:</c>.
/// </summary>
public static class MailService
{
    public static string Send(string file)
    {
        if (!File.Exists(file)) return Loc.T("Datei nicht gefunden: ") + file;

        var full = Path.GetFullPath(file);
        var name = Path.GetFileName(full);

        if (TryXdgEmail(full, name)) return Loc.T("E-Mail wird vorbereitet …");
        if (TryThunderbird(full, name)) return Loc.T("E-Mail wird vorbereitet …");
        if (TryEvolution(full, name)) return Loc.T("E-Mail wird vorbereitet …");
        if (TryEmlDraft(full, name, out var emlError)) return Loc.T("E-Mail-Entwurf mit Anhang geöffnet");
        return Fallback(full, name, emlError);
    }

    // ---------------------------------------------------------------- 1) xdg-email
    private static bool TryXdgEmail(string fullPath, string name)
    {
        if (OperatingSystem.IsWindows() || !HostCommand.Exists("xdg-email")) return false;
        return HostCommand.Start("xdg-email", "--subject", name, "--attach", fullPath);
    }

    // ---------------------------------------------------------------- 2) Thunderbird direkt
    private static bool TryThunderbird(string fullPath, string name)
    {
        if (OperatingSystem.IsWindows() || !HostCommand.Exists("thunderbird")) return false;
        var uri = new Uri(fullPath).AbsoluteUri;
        var safeSubject = name.Replace("'", "\\'");
        var compose = $"attachment='{uri}',subject='{safeSubject}'";
        return HostCommand.Start("thunderbird", "-compose", compose);
    }

    // ---------------------------------------------------------------- 3) Evolution direkt
    private static bool TryEvolution(string fullPath, string name)
    {
        if (OperatingSystem.IsWindows() || !HostCommand.Exists("evolution")) return false;
        var mailto = $"mailto:?subject={Uri.EscapeDataString(name)}&attach={Uri.EscapeDataString(fullPath)}";
        return HostCommand.Start("evolution", mailto);
    }

    // ---------------------------------------------------------------- 4) .eml-Entwurf
    private static bool TryEmlDraft(string fullPath, string name, out string error)
    {
        error = "";
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "LuxoraView", "Mail");
            Directory.CreateDirectory(dir);
            CleanOld(dir);

            var emlPath = Path.Combine(dir, SafeName(Path.GetFileNameWithoutExtension(fullPath)) + "_" + DateTime.Now.ToString("HHmmss") + ".eml");
            File.WriteAllBytes(emlPath, BuildEml(fullPath, name));

            if (DesktopIntegration.OpenWithDefault(emlPath))
                return true;

            error = Loc.T("Kein E-Mail-Programm für .eml-Dateien gefunden.");
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static byte[] BuildEml(string file, string name)
    {
        var boundary = "----=_LuxoraView_" + Guid.NewGuid().ToString("N");
        var ct = ContentType(Path.GetExtension(file));
        var asciiName = ToAscii(name);
        var encodedName = Uri.EscapeDataString(name);

        var sb = new StringBuilder();
        sb.Append("X-Unsent: 1\r\n");
        sb.Append("Subject: =?UTF-8?B?").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(name))).Append("?=\r\n");
        sb.Append("MIME-Version: 1.0\r\n");
        sb.Append("Content-Type: multipart/mixed; boundary=\"").Append(boundary).Append("\"\r\n\r\n");

        sb.Append("--").Append(boundary).Append("\r\n");
        sb.Append("Content-Type: text/plain; charset=\"utf-8\"\r\n");
        sb.Append("Content-Transfer-Encoding: 7bit\r\n\r\n\r\n");

        sb.Append("--").Append(boundary).Append("\r\n");
        sb.Append("Content-Type: ").Append(ct).Append("; name=\"").Append(asciiName).Append("\"\r\n");
        sb.Append("Content-Transfer-Encoding: base64\r\n");
        sb.Append("Content-Disposition: attachment; filename=\"").Append(asciiName).Append("\"; filename*=UTF-8''").Append(encodedName).Append("\r\n\r\n");

        var b64 = Convert.ToBase64String(File.ReadAllBytes(file));
        for (int i = 0; i < b64.Length; i += 76)
            sb.Append(b64, i, Math.Min(76, b64.Length - i)).Append("\r\n");

        sb.Append("\r\n--").Append(boundary).Append("--\r\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static string ContentType(string ext) => ext.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".jfif" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".tif" or ".tiff" => "image/tiff",
        ".webp" => "image/webp",
        ".avif" => "image/avif",
        ".heic" or ".heif" => "image/heic",
        ".jxl" => "image/jxl",
        ".svg" => "image/svg+xml",
        ".webm" => "video/webm",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream"
    };

    private static string ToAscii(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s)
            sb.Append(c < 128 && c >= 32 && c != '"' && c != '\\' ? c : '_');
        return sb.ToString();
    }

    private static string SafeName(string s)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Length > 60 ? s[..60] : s;
    }

    private static void CleanOld(string dir)
    {
        try
        {
            foreach (var f in Directory.GetFiles(dir, "*.eml"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-1)) File.Delete(f);
        }
        catch { }
    }

    // ---------------------------------------------------------------- 5) Zwischenablage + mailto
    private static string Fallback(string fullPath, string name, string emlError)
    {
        try
        {
            CopyFileToClipboard(fullPath);
            if (DesktopIntegration.OpenWithDefault("mailto:?subject=" + Uri.EscapeDataString(name)))
                return Loc.T("Anhang nicht automatisch möglich – Datei liegt in der Zwischenablage (in die neue Mail einfügen: Strg+V)");

            return Loc.T("E-Mail-Versand nicht möglich: ") +
                   (string.IsNullOrEmpty(emlError) ? Loc.T("Kein E-Mail-Programm gefunden.") : emlError);
        }
        catch (Exception ex)
        {
            return Loc.T("E-Mail-Versand nicht möglich: ") + (string.IsNullOrEmpty(emlError) ? ex.Message : emlError);
        }
    }

    private static void CopyFileToClipboard(string fullPath)
    {
        var uriList = new Uri(fullPath).AbsoluteUri + "\r\n";
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                var win = Msg.ActiveWindow();
                var clipboard = win != null ? TopLevel.GetTopLevel(win)?.Clipboard : null;
                if (clipboard != null)
                {
#pragma warning disable CS0618 // DataObject gemäß PORTING.md für Avalonia 11.3
                    var data = new DataObject();
                    data.Set("text/uri-list", uriList);
                    data.Set(DataFormats.Text, fullPath);
                    await clipboard.SetDataObjectAsync(data);
#pragma warning restore CS0618
                }
            }
            catch { }
        });
    }
}
