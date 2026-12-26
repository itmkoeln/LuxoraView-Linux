using System.IO;

namespace LuxoraView.Services;

/// <summary>Scannen über Windows Image Acquisition (WIA) – nutzt den Standard-Scandialog von Windows.</summary>
public static class ScanService
{
    // WIA-Konstanten
    private const int ScannerDeviceType = 1;
    private const int ColorIntent = 1;
    private const int MaximizeQuality = 0x20000;
    private const string FormatPng = "{B96B3CAF-0728-11D3-9D7B-0000F81EF32E}";

    /// <summary>Zeigt den WIA-Scandialog. Gibt den Pfad der gespeicherten PNG-Datei zurück oder null bei Abbruch.</summary>
    public static string? Acquire()
    {
        var type = Type.GetTypeFromProgID("WIA.CommonDialog")
                   ?? throw new InvalidOperationException(Loc.T("Windows Image Acquisition (WIA) ist nicht verfügbar."));
        dynamic dlg = Activator.CreateInstance(type)!;

        dynamic? image;
        try
        {
            image = dlg.ShowAcquireImage(ScannerDeviceType, ColorIntent, MaximizeQuality, FormatPng, false, true, false);
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            if ((uint)ex.HResult == 0x80210015)   // WIA_S_NO_DEVICE_AVAILABLE
                throw new InvalidOperationException(Loc.T("Es wurde kein Scanner gefunden."));
            throw;
        }
        if (image == null) return null;

        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "LuxoraView Scans");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"Scan_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        image.SaveFile(path);
        return path;
    }
}
