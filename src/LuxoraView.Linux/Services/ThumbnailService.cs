using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using LuxoraView.Platform;
using IM = ImageMagick;

namespace LuxoraView.Services;

/// <summary>
/// Liefert Vorschaubilder. Unter Linux wird zuerst der freedesktop-Thumbnail-Cache
/// (~/.cache/thumbnails/{normal,large,x-large}/&lt;md5(file-URI)&gt;.png) geprüft, danach der eigene
/// Platten-Cache (<see cref="ThumbCache"/>), sonst im Hintergrund erzeugt und gespeichert.
/// </summary>
public static class ThumbnailService
{
    private static readonly SemaphoreSlim Gate = new(3);
    private static readonly ConcurrentDictionary<string, Bitmap> Cache = new();

    public static async Task<Bitmap?> GetAsync(string path, int size, CancellationToken ct = default)
    {
        DateTime mtime;
        string key;
        try
        {
            mtime = File.GetLastWriteTimeUtc(path);
            key = path + "|" + mtime.Ticks + "|" + size;
        }
        catch { return null; }

        if (Cache.TryGetValue(key, out var hit)) return hit;

        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (Cache.TryGetValue(key, out hit)) return hit;

            Bitmap? bmp = await Task.Run(() => FromFreedesktopCache(path, size, mtime), ct).ConfigureAwait(false);
            if (bmp == null)
            {
                bmp = await Task.Run(() => ThumbCache.TryGet(path, size), ct).ConfigureAwait(false);
                if (bmp == null)
                {
                    bmp = await Task.Run(() => GenerateThumbnail(path, size, ct), ct).ConfigureAwait(false);
                    if (bmp != null) ThumbCache.Put(path, size, bmp);
                }
            }

            if (bmp != null)
            {
                if (Cache.Count > 600) Cache.Clear();
                Cache[key] = bmp;
            }
            return bmp;
        }
        finally { Gate.Release(); }
    }

    /// <summary>Prüft den freedesktop.org Thumbnail-Cache (~/.cache/thumbnails/{normal,large,x-large}).</summary>
    private static Bitmap? FromFreedesktopCache(string path, int size, DateTime fileMtimeUtc)
    {
        if (OperatingSystem.IsWindows()) return null;
        try
        {
            var uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            var hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(uri))).ToLowerInvariant();
            var root = Path.Combine(PlatformPaths.CacheHome, "thumbnails");
            int target = size * 2;
            string[] dirs = target <= 128
                ? new[] { "normal", "large", "x-large" }
                : target <= 256
                    ? new[] { "large", "x-large", "normal" }
                    : new[] { "x-large", "large", "normal" };

            foreach (var d in dirs)
            {
                var p = Path.Combine(root, d, hash + ".png");
                if (!File.Exists(p)) continue;
                // Veraltete Miniaturen überspringen
                if (File.GetLastWriteTimeUtc(p) < fileMtimeUtc) continue;
                using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return new Bitmap(fs);
            }
        }
        catch { }
        return null;
    }

    private static Bitmap? GenerateThumbnail(string path, int size, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var fi = FormatCatalog.Get(path);
        if (fi?.Kind == FormatKind.Video) return null;

        int target = Math.Max(64, size * 2);

        // RAW: die eingebettete Kamera-Vorschau reicht für Miniaturen und ist viel schneller als das volle Entwickeln
        if (fi?.Kind == FormatKind.Raw)
        {
            try
            {
                var quick = new LoadedImage { Path = path };
                if (EmbeddedPreview.TryRaw(path, quick) && quick.First != null)
                    return ImageOps.Downscale(quick.First, target);
            }
            catch (OperationCanceledException) { throw; }
            catch { /* Fallback auf ImageLoader */ }
        }

        // Schneller Weg über Magick Thumbnail für Standard-/Modern-Formate (liest bei JPEG/TIFF direkt kleinere Auflösungen)
        if (fi == null || fi.Kind is FormatKind.Standard or FormatKind.Modern or FormatKind.Photoshop or FormatKind.Other)
        {
            try
            {
                var settings = MagickSafety.Settings(path);
                var ext = FormatCatalog.NormalizeExt(Path.GetExtension(path));
                if (ext is "jpg" or "jpeg" or "jpe" or "jfif")
                    settings.SetDefine(IM.MagickFormat.Jpeg, "size", $"{target}x{target}");
                settings.FrameIndex = 0;
                settings.FrameCount = 1;

                using var img = new IM.MagickImage();
                img.Read(path, settings);
                ct.ThrowIfCancellationRequested();
                img.AutoOrient();
                img.Thumbnail(new IM.MagickGeometry((uint)target, (uint)target) { Greater = true });
                return ImageOps.FromMagick(img);
            }
            catch (OperationCanceledException) { throw; }
            catch { /* Fallback auf ImageLoader */ }
        }

        try
        {
            var loaded = ImageLoader.Load(path, ct);
            if (loaded.First != null) return ImageOps.Downscale(loaded.First, target);
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        return null;
    }
}
