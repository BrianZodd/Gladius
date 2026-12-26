using System.Security.Cryptography;
using System.Text;
using Gladius.Core.Models;

namespace Gladius.Core.Services;

public sealed class LibraryService
{
    public IReadOnlyList<WallpaperItem> Scan(string wallpaperPath, bool recursive)
    {
        if (string.IsNullOrWhiteSpace(wallpaperPath) || !Directory.Exists(wallpaperPath))
            return [];

        List<WallpaperItem> items = [];
        EnumerationOptions options = new()
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System | FileAttributes.Hidden
        };

        try
        {
            foreach (string path in Directory.EnumerateFiles(wallpaperPath, "*", options))
            {
                string ext = Path.GetExtension(path);
                if (!AppInfo.SupportedExtensions.Contains(ext))
                    continue;

                try
                {
                    FileInfo fi = new(path);
                    if (!fi.Exists || fi.Length == 0)
                        continue;

                    string full = fi.FullName;
                    long ticks = fi.LastWriteTimeUtc.Ticks;
                    long size = fi.Length;
                    string key = ComputeCacheKey(full, ticks, size);
                    items.Add(new WallpaperItem(full, fi.Name, ticks, size, key));
                }
                catch
                {
                    // Skip unreadable files without breaking the scan.
                }
            }
        }
        catch
        {
            return [];
        }

        items.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.FullPath, b.FullPath));
        return items;
    }

    public static string ComputeCacheKey(string fullPath, long lastWriteUtcTicks, long fileSizeBytes)
    {
        string normalized = Path.GetFullPath(fullPath).ToLowerInvariant();
        string payload = $"{normalized}|{lastWriteUtcTicks}|{fileSizeBytes}|{AppInfo.ThumbnailMaxWidth}";
        byte[] hash = SHA1.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static int FindActiveWallpaperIndex(IReadOnlyList<WallpaperItem> items, string? activeWallpaperPath)
    {
        if (items.Count == 0 || string.IsNullOrWhiteSpace(activeWallpaperPath))
            return 0;

        string normalizedActive;
        try
        {
            normalizedActive = Path.GetFullPath(activeWallpaperPath);
        }
        catch
        {
            return 0;
        }

        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].FullPath, normalizedActive, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return 0;
    }
}
