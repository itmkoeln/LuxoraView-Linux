using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Miniaturen-Zwischenspeicher auf der Platte (%AppData%\LuxoraView\thumbs, JPEG). Nur für Bilder, die LuxoraView selbst dekodieren musste
/// (RAW ohne Windows-Codec, WebP, PSD …); die Windows-Miniaturen kommen weiter aus dem Explorer-Cache.
/// Schlüssel = Pfad + Änderungszeit + Dateigröße + Kantenlänge; älteste Dateien werden bei Überschreitung des Limits entfernt.
/// </summary>
internal static class ThumbCache
{
    private static readonly object Gate = new();
    private static string Dir => Path.Combine(SettingsStore.Dir, "thumbs");

    private static long MaxBytes => Math.Max(0, SettingsStore.Current.ThumbCacheMb) * 1024L * 1024L;
    public static bool Enabled => SettingsStore.Current.ThumbCacheMb > 0;

    private static string FileFor(string path, int size)
    {
        long ticks = 0, len = 0;
        try { var fi = new FileInfo(path); ticks = fi.LastWriteTimeUtc.Ticks; len = fi.Length; } catch { }
        var key = $"{path.ToLowerInvariant()}|{ticks}|{len}|{size}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
        return Path.Combine(Dir, hash + ".jpg");
    }

    public static BitmapSource? TryGet(string path, int size)
    {
        if (!Enabled) return null;
        try
        {
            var file = FileFor(path, size);
            if (!File.Exists(file)) return null;
            BitmapSource bmp;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                bmp = dec.Frames[0];
                bmp.Freeze();
            }
            try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch { }   // zuletzt benutzt
            return bmp;
        }
        catch { return null; }
    }

    public static void Put(string path, int size, BitmapSource bmp)
    {
        if (!Enabled) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var file = FileFor(path, size);
                BitmapSource src = bmp.Format == PixelFormats.Bgr24 ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);
                var enc = new JpegBitmapEncoder { QualityLevel = 88 };
                enc.Frames.Add(BitmapFrame.Create(src));
                var tmp = file + ".tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)) enc.Save(fs);
                File.Move(tmp, file, overwrite: true);
            }
        }
        catch { }
    }

    /// <summary>Entfernt die ältesten Miniaturen, bis das Limit (auf 80 %) eingehalten ist.</summary>
    public static void Trim()
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            lock (Gate)
            {
                long max = MaxBytes;
                var files = new DirectoryInfo(Dir).GetFiles("*.jpg").OrderBy(f => f.LastWriteTimeUtc).ToList();
                foreach (var t in new DirectoryInfo(Dir).GetFiles("*.tmp")) { try { t.Delete(); } catch { } }
                long total = files.Sum(f => f.Length);
                if (max <= 0) { foreach (var f in files) { try { f.Delete(); } catch { } } return; }
                if (total <= max) return;
                long target = (long)(max * 0.8);
                foreach (var f in files)
                {
                    if (total <= target) break;
                    try { f.Delete(); total -= f.Length; } catch { }
                }
            }
        }
        catch { }
    }

    public static long SizeBytes()
    {
        try { return Directory.Exists(Dir) ? new DirectoryInfo(Dir).GetFiles("*.jpg").Sum(f => f.Length) : 0; }
        catch { return 0; }
    }

    public static void Clear()
    {
        try
        {
            lock (Gate)
            {
                if (!Directory.Exists(Dir)) return;
                foreach (var f in new DirectoryInfo(Dir).GetFiles()) { try { f.Delete(); } catch { } }
            }
        }
        catch { }
    }
}
