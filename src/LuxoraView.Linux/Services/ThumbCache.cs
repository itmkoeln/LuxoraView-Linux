using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using LuxoraView.Platform;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Miniaturen-Zwischenspeicher auf der Platte ($XDG_CACHE_HOME/LuxoraView/thumbs, JPEG).
/// Schlüssel = Pfad + Änderungszeit + Dateigröße + Kantenlänge; älteste Dateien werden bei Überschreitung des Limits entfernt.
/// </summary>
public static class ThumbCache
{
    private static readonly object Gate = new();
    public static string Dir => Path.Combine(PlatformPaths.CacheHome, "LuxoraView", "thumbs");

    private static long MaxBytes => Math.Max(0, SettingsStore.Current.ThumbCacheMb) * 1024L * 1024L;
    public static bool Enabled => SettingsStore.Current.ThumbCacheMb > 0;

    private static string FileFor(string path, int size)
    {
        long ticks = 0, len = 0;
        try { var fi = new FileInfo(path); ticks = fi.LastWriteTimeUtc.Ticks; len = fi.Length; } catch { }
        var normPath = OperatingSystem.IsWindows() ? path.ToLowerInvariant() : path;
        var key = $"{normPath}|{ticks}|{len}|{size}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32];
        return Path.Combine(Dir, hash + ".jpg");
    }

    public static Bitmap? TryGet(string path, int size)
    {
        if (!Enabled) return null;
        try
        {
            var file = FileFor(path, size);
            if (!File.Exists(file)) return null;
            Bitmap bmp;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                bmp = new Bitmap(fs);
            try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch { }   // zuletzt benutzt
            return bmp;
        }
        catch { return null; }
    }

    public static void Put(string path, int size, Bitmap bmp)
    {
        if (!Enabled) return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var file = FileFor(path, size);
                var tmp = file + ".tmp";
                using (var img = ImageOps.ToMagick(bmp))
                {
                    img.BackgroundColor = IM.MagickColors.Black;
                    img.Alpha(IM.AlphaOption.Remove);
                    img.Strip();
                    img.Quality = 88;
                    img.Write(tmp, IM.MagickFormat.Jpeg);
                }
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
                var dirInfo = new DirectoryInfo(Dir);
                var files = dirInfo.GetFiles("*.jpg").OrderBy(f => f.LastWriteTimeUtc).ToList();
                foreach (var t in dirInfo.GetFiles("*.tmp")) { try { t.Delete(); } catch { } }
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
