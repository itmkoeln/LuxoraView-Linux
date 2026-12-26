using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace LuxoraView.Services;

/// <summary>
/// Liefert Vorschaubilder. Zuerst über den Windows-Thumbnail-Cache (IShellItemImageFactory, nutzt installierte
/// Codecs/Vorschauhandler, ist sehr schnell), sonst über den eigenen Lader.
/// </summary>
public static class ThumbnailService
{
    private static readonly SemaphoreSlim Gate = new(3);
    private static readonly ConcurrentDictionary<string, BitmapSource> Cache = new();

    private const int SIIGBF_BIGGERSIZEOK = 0x1;
    private const int SIIGBF_THUMBNAILONLY = 0x8;

    public static async Task<BitmapSource?> GetAsync(string path, int size, CancellationToken ct = default)
    {
        string key;
        try { key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks + "|" + size; }
        catch { return null; }
        if (Cache.TryGetValue(key, out var hit)) return hit;

        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            BitmapSource? bmp = await Task.Run(() => FromShell(path, size), ct).ConfigureAwait(false);
            if (bmp == null)
            {
                bmp = await Task.Run(() => ThumbCache.TryGet(path, size), ct).ConfigureAwait(false);
                if (bmp == null)
                {
                    try
                    {
                        // RAW: die eingebettete Kamera-Vorschau reicht für Miniaturen und ist viel schneller als das volle Entwickeln
                        if (FormatCatalog.Get(path)?.Kind == FormatKind.Raw)
                        {
                            var quick = new LoadedImage { Path = path };
                            if (await Task.Run(() => EmbeddedPreview.TryRaw(path, quick), ct).ConfigureAwait(false) && quick.First != null)
                                bmp = ImageOps.Downscale(quick.First, size * 2);
                        }
                        if (bmp == null)
                        {
                            var loaded = await ImageLoader.LoadAsync(path, ct).ConfigureAwait(false);
                            if (loaded.First != null) bmp = ImageOps.Downscale(loaded.First, size * 2);
                        }
                        if (bmp != null) ThumbCache.Put(path, size, bmp);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { bmp = null; }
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

    private static BitmapSource? FromShell(string path, int size)
    {
        IntPtr hbm = IntPtr.Zero;
        try
        {
            var iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
            if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null)
                return null;
            int hr = factory.GetImage(new SIZE(size * 2, size * 2), SIIGBF_BIGGERSIZEOK | SIIGBF_THUMBNAILONLY, out hbm);
            Marshal.ReleaseComObject(factory);
            if (hr != 0 || hbm == IntPtr.Zero) return null;

            var src = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { if (hbm != IntPtr.Zero) Native.DeleteObject(hbm); }
    }
}
