using System.IO;
using System.Runtime.InteropServices;

namespace LuxoraView.Services;

/// <summary>
/// Liest die aktuelle Sortierreihenfolge eines geöffneten Windows-Explorer-Fensters für einen Ordner
/// (IFolderView). So entspricht „vorheriges/nächstes Foto“ exakt dem, was im Explorer zu sehen ist
/// (Änderungsdatum, Größe, Name … auf- oder absteigend). Muss auf dem UI-(STA-)Thread laufen.
/// </summary>
internal static class ExplorerOrder
{
    private static readonly Guid IID_IPersistFolder2 = new("1AC3D9F0-175C-11D1-95BE-00609797EA4F");
    private static readonly Guid CLSID_ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");

    /// <summary>Gibt die Dateipfade in Explorer-Reihenfolge zurück oder null, wenn kein passendes Fenster offen ist.</summary>
    public static List<string>? TryGetOrder(string directory)
    {
        try
        {
            var type = Type.GetTypeFromCLSID(CLSID_ShellWindows);
            if (type == null) return null;
            dynamic? windows = Activator.CreateInstance(type);
            if (windows == null) return null;

            int count = windows.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    dynamic w = windows.Item(i);
                    if (w == null) continue;
                    object? doc = w.Document;
                    if (doc is not IFolderView view) continue;

                    var iid = IID_IPersistFolder2;
                    if (view.GetFolder(ref iid, out object folderObj) != 0) continue;
                    if (folderObj is not IPersistFolder2 pf) continue;
                    if (pf.GetCurFolder(out IntPtr absPidl) != 0 || absPidl == IntPtr.Zero) continue;

                    try
                    {
                        var folderPath = PidlToPath(absPidl);
                        if (folderPath == null ||
                            !string.Equals(Path.TrimEndingDirectorySeparator(folderPath),
                                           Path.TrimEndingDirectorySeparator(directory), StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (view.ItemCount(2 /* SVGIO_ALLVIEW */, out int n) != 0) continue;
                        var result = new List<string>(n);
                        for (int k = 0; k < n; k++)
                        {
                            if (view.Item(k, out IntPtr rel) != 0 || rel == IntPtr.Zero) continue;
                            IntPtr full = Native.ILCombine(absPidl, rel);
                            try
                            {
                                var p = PidlToPath(full);
                                if (p != null) result.Add(p);
                            }
                            finally
                            {
                                if (full != IntPtr.Zero) Native.ILFree(full);
                                Marshal.FreeCoTaskMem(rel);
                            }
                        }
                        if (result.Count > 0) return result;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(absPidl);
                    }
                }
                catch { /* Fenster ohne Ordneransicht (z. B. Internet Explorer) überspringen */ }
            }
        }
        catch { }
        return null;
    }

    private static string? PidlToPath(IntPtr pidl)
    {
        if (Native.SHGetNameFromIDList(pidl, Native.SIGDN_FILESYSPATH, out IntPtr str) != 0 || str == IntPtr.Zero)
            return null;
        try { return Marshal.PtrToStringUni(str); }
        finally { Marshal.FreeCoTaskMem(str); }
    }
}
