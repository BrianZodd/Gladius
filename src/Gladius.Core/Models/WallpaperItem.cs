namespace Gladius.Core.Models;

public sealed record WallpaperItem(
    string FullPath,
    string FileName,
    long LastWriteUtcTicks,
    long FileSizeBytes,
    string CacheKey);
