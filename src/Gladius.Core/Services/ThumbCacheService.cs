using Gladius.Core.Models;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Gladius.Core.Services;

public sealed class ThumbCacheService
{
    private readonly string _thumbsDir;
    private readonly SemaphoreSlim _gate;

    public ThumbCacheService(string? thumbsDir = null, int maxConcurrency = 8)
    {
        _thumbsDir = thumbsDir ?? AppInfo.ThumbsDir;
        _gate = new SemaphoreSlim(Math.Clamp(maxConcurrency, 1, 16));
    }

    public string ThumbsDirectory => _thumbsDir;

    public string GetThumbnailPath(WallpaperItem item) =>
        Path.Combine(_thumbsDir, $"{item.CacheKey}.jpg");

    public async Task<string?> EnsureThumbnailAsync(WallpaperItem item, CancellationToken cancellationToken = default)
    {
        string dest = GetThumbnailPath(item);
        if (File.Exists(dest))
        {
            TouchQuietly(dest);
            return dest;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (File.Exists(dest))
                return dest;

            Directory.CreateDirectory(_thumbsDir);
            string temp = $"{dest}.{Guid.NewGuid():N}.tmp";

            using FileStream inputStream = new(item.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using IRandomAccessStream rasIn = inputStream.AsRandomAccessStream();
            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(rasIn).AsTask(cancellationToken).ConfigureAwait(false);

            uint srcW = decoder.OrientedPixelWidth;
            uint srcH = decoder.OrientedPixelHeight;
            if (srcW == 0 || srcH == 0)
                return null;

            double scale = srcW > AppInfo.ThumbnailMaxWidth
                ? (double)AppInfo.ThumbnailMaxWidth / srcW
                : 1.0;

            uint dstW = Math.Max(1u, (uint)Math.Round(srcW * scale));
            uint dstH = Math.Max(1u, (uint)Math.Round(srcH * scale));

            BitmapTransform transform = new()
            {
                ScaledWidth = dstW,
                ScaledHeight = dstH,
                InterpolationMode = BitmapInterpolationMode.Fant
            };

            PixelDataProvider pixelData = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Ignore,
                transform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage).AsTask(cancellationToken).ConfigureAwait(false);

            byte[] pixels = pixelData.DetachPixelData();

            using (FileStream outputStream = new(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (IRandomAccessStream rasOut = outputStream.AsRandomAccessStream())
            {
                BitmapPropertySet props = new()
                {
                    { "ImageQuality", new BitmapTypedValue(0.86f, Windows.Foundation.PropertyType.Single) }
                };
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, rasOut, props)
                    .AsTask(cancellationToken).ConfigureAwait(false);
                encoder.SetPixelData(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Ignore,
                    dstW,
                    dstH,
                    96,
                    96,
                    pixels);
                await encoder.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);
            }

            File.Move(temp, dest, overwrite: true);
            return dest;
        }
        catch
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public int PruneExpired(DateTimeOffset? nowUtc = null)
    {
        if (!Directory.Exists(_thumbsDir))
            return 0;

        DateTime cutoff = (nowUtc ?? DateTimeOffset.UtcNow).UtcDateTime.AddDays(-AppInfo.ThumbnailPruneDays);
        int removed = 0;

        try
        {
            foreach (string file in Directory.EnumerateFiles(_thumbsDir, "*.jpg"))
            {
                try
                {
                    DateTime lastTouched = File.GetLastWriteTimeUtc(file);
                    if (lastTouched < cutoff)
                    {
                        File.Delete(file);
                        removed++;
                    }
                }
                catch
                {
                    // Ignore locked or already-deleted files.
                }
            }
        }
        catch
        {
            // Ignore directory enumeration failures.
        }

        return removed;
    }

    private static void TouchQuietly(string path)
    {
        try
        {
            DateTime now = DateTime.UtcNow;
            if ((now - File.GetLastWriteTimeUtc(path)).TotalHours >= 24)
                File.SetLastWriteTimeUtc(path, now);
        }
        catch
        {
            // Touch is only for 60-day LRU pruning.
        }
    }
}
