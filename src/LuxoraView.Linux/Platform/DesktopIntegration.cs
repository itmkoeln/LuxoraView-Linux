using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace LuxoraView.Platform;

/// <summary>
/// Linux-Desktop-Integration über D-Bus (FileManager1, XDG-Desktop-Portal) und <c>xdg-open</c>.
/// </summary>
public static class DesktopIntegration
{
    /// <summary>
    /// Zeigt eine Datei (oder einen Ordner) im Dateimanager an und hebt sie nach Möglichkeit hervor.
    /// Nutzt D-Bus <c>org.freedesktop.FileManager1.ShowItems</c>, im Flatpak ggf. das Portal
    /// <c>org.freedesktop.portal.OpenURI.OpenDirectory</c>, und fällt ansonsten auf das Öffnen des Ordners zurück.
    /// </summary>
    public static async Task ShowInFileManagerAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var full = Path.GetFullPath(path);

        if (OperatingSystem.IsWindows())
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{full}\"") { UseShellExecute = true }); } catch { }
            return;
        }

        // 1) D-Bus org.freedesktop.FileManager1.ShowItems
        if (await TryFileManager1ShowItemsAsync(full).ConfigureAwait(false))
            return;

        // 2) XDG-Portal OpenDirectory (funktioniert auch in Flatpak-Sandboxen mit Dateihandle)
        if (File.Exists(full) && await TryPortalOpenDirectoryAsync(full).ConfigureAwait(false))
            return;

        // 3) Fallback: übergeordneten Ordner mit xdg-open öffnen
        var dir = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            OpenWithDefault(dir);
    }

    /// <summary>Öffnet eine Datei, einen Ordner oder eine URL mit dem Standardprogramm des Systems.</summary>
    public static bool OpenWithDefault(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (Proc.Open(path)) return true;
        if (!OperatingSystem.IsWindows() && HostCommand.Start("xdg-open", path)) return true;
        return false;
    }

    /// <summary>
    /// Öffnet den systemeigenen „Öffnen mit“-Dialog über das XDG-Desktop-Portal
    /// (<c>org.freedesktop.portal.OpenURI.OpenFile</c> mit <c>ask=true</c>).
    /// Gibt false zurück, wenn kein Portal verfügbar ist.
    /// </summary>
    public static async Task<bool> OpenWithDialogAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || OperatingSystem.IsWindows())
            return false;

        try
        {
            using var fs = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var conn = await GetSessionConnectionAsync().ConfigureAwait(false);
            if (conn == null) return false;

            var msg = BuildPortalOpenFileMessage(conn, fs.SafeFileHandle, ask: true);
            await conn.CallMethodAsync(msg).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TryFileManager1ShowItemsAsync(string fullPath)
    {
        try
        {
            using var conn = await GetSessionConnectionAsync().ConfigureAwait(false);
            if (conn == null) return false;

            var uri = new Uri(fullPath).AbsoluteUri;
            var msg = BuildShowItemsMessage(conn, uri);
            await conn.CallMethodAsync(msg).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TryPortalOpenDirectoryAsync(string fullPath)
    {
        try
        {
            using var fs = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var conn = await GetSessionConnectionAsync().ConfigureAwait(false);
            if (conn == null) return false;

            var msg = BuildPortalOpenDirectoryMessage(conn, fs.SafeFileHandle);
            await conn.CallMethodAsync(msg).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static MessageBuffer BuildShowItemsMessage(DBusConnection conn, string uri)
    {
        using var writer = conn.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.FileManager1",
            path: "/org/freedesktop/FileManager1",
            @interface: "org.freedesktop.FileManager1",
            signature: "ass",
            member: "ShowItems");
        writer.WriteArray(new[] { uri });
        writer.WriteString("");
        return writer.CreateMessage();
    }

    private static MessageBuffer BuildPortalOpenFileMessage(DBusConnection conn, Microsoft.Win32.SafeHandles.SafeFileHandle handle, bool ask)
    {
        using var writer = conn.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.portal.Desktop",
            path: "/org/freedesktop/portal/desktop",
            @interface: "org.freedesktop.portal.OpenURI",
            signature: "sha{sv}",
            member: "OpenFile");
        writer.WriteString("");
        writer.WriteHandle(handle);
        var dict = writer.WriteDictionaryStart();
        writer.WriteDictionaryEntryStart();
        writer.WriteString("ask");
        writer.WriteVariantBool(ask);
        writer.WriteDictionaryEnd(dict);
        return writer.CreateMessage();
    }

    private static MessageBuffer BuildPortalOpenDirectoryMessage(DBusConnection conn, Microsoft.Win32.SafeHandles.SafeFileHandle handle)
    {
        using var writer = conn.GetMessageWriter();
        writer.WriteMethodCallHeader(
            destination: "org.freedesktop.portal.Desktop",
            path: "/org/freedesktop/portal/desktop",
            @interface: "org.freedesktop.portal.OpenURI",
            signature: "sha{sv}",
            member: "OpenDirectory");
        writer.WriteString("");
        writer.WriteHandle(handle);
        var dict = writer.WriteDictionaryStart();
        writer.WriteDictionaryEnd(dict);
        return writer.CreateMessage();
    }

    private static async Task<DBusConnection?> GetSessionConnectionAsync()
    {
        var addr = DBusAddress.Session;
        if (string.IsNullOrEmpty(addr)) return null;
        var conn = new DBusConnection(addr);
        await conn.ConnectAsync().ConfigureAwait(false);
        return conn;
    }
}
