using System.IO;

namespace LuxoraView.Services;

/// <summary>Ersetzt eine Datei durch eine fertig geschriebene Temp-Datei und erhält dabei so viel wie möglich vom Original (Attribute, Rechte, Erstelldatum).</summary>
public static class FileSwap
{
    public static void Replace(string tmp, string target)
    {
        DateTime created = DateTime.MinValue;
        try { created = File.GetCreationTimeUtc(target); } catch { }
        try { File.Replace(tmp, target, null, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            File.Move(tmp, target, true);   // z. B. Netzlaufwerke ohne ReplaceFile-Unterstützung
        }
        try { if (created != DateTime.MinValue) File.SetCreationTimeUtc(target, created); } catch { }
    }
}
