using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;

namespace LuxoraView.Services;

/// <summary>
/// E-Mail mit Bild als Anhang. Reihenfolge:
/// 1) klassisches Outlook per COM (zuverlässiger Anhang),
/// 2) E-Mail-Entwurf als .eml-Datei mit Anhang (X-Unsent) – öffnet sich im Standard-Mailprogramm (auch neues Outlook, Thunderbird),
/// 3) Datei in die Zwischenablage + leere neue Mail.
/// Simple MAPI wird nicht mehr genutzt: Das neue Outlook und manche Mailprogramme öffnen die Mail, ignorieren aber den Anhang.
/// </summary>
public static class MailService
{
    public static string Send(string file)
    {
        if (!File.Exists(file)) return Loc.T("Datei nicht gefunden: ") + file;

        if (TryOutlookCom(file)) return Loc.T("E-Mail wird vorbereitet …");
        if (TryEmlDraft(file, out var emlError)) return Loc.T("E-Mail-Entwurf mit Anhang geöffnet");
        return Fallback(file, emlError);
    }

    // ---------------------------------------------------------------- 1) Outlook (klassisch) per COM
    private static bool TryOutlookCom(string file)
    {
        try
        {
            var type = Type.GetTypeFromProgID("Outlook.Application");
            if (type == null) return false;
            dynamic app = Activator.CreateInstance(type)!;
            dynamic mail = app.CreateItem(0);            // olMailItem
            mail.Subject = Path.GetFileName(file);
            mail.Attachments.Add(file);
            mail.Display(false);
            return true;
        }
        catch
        {
            return false;   // z. B. nur neues Outlook installiert -> nächster Weg
        }
    }

    // ---------------------------------------------------------------- 2) .eml-Entwurf
    private static bool TryEmlDraft(string file, out string error)
    {
        error = "";
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "LuxoraView", "Mail");
            Directory.CreateDirectory(dir);
            CleanOld(dir);

            var name = Path.GetFileName(file);
            var emlPath = Path.Combine(dir, SafeName(Path.GetFileNameWithoutExtension(file)) + "_" + DateTime.Now.ToString("HHmmss") + ".eml");
            File.WriteAllBytes(emlPath, BuildEml(file, name));

            Process.Start(new ProcessStartInfo(emlPath) { UseShellExecute = true });
            return true;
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

    // ---------------------------------------------------------------- 3) Zwischenablage
    private static string Fallback(string file, string emlError)
    {
        try
        {
            var list = new StringCollection { file };
            Clipboard.SetFileDropList(list);
            Process.Start(new ProcessStartInfo("mailto:?subject=" + Uri.EscapeDataString(Path.GetFileName(file))) { UseShellExecute = true });
            return Loc.T("Anhang nicht automatisch möglich – Datei liegt in der Zwischenablage (in die neue Mail einfügen: Strg+V)");
        }
        catch (Exception ex)
        {
            return Loc.T("E-Mail-Versand nicht möglich: ") + (string.IsNullOrEmpty(emlError) ? ex.Message : emlError);
        }
    }
}
