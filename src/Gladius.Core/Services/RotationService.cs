using Gladius.Core.Models;

namespace Gladius.Core.Services;

public sealed class RotationService
{
    private readonly Random _rng;
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    public RotationService(Random? rng = null)
    {
        _rng = rng ?? Random.Shared;
    }

    public WallpaperItem? PickNext(
        IReadOnlyList<WallpaperItem> items,
        RotationMode mode,
        string? currentWallpaperPath)
    {
        if (items.Count == 0)
            return null;

        if (items.Count == 1)
            return items[0];

        if (!string.IsNullOrWhiteSpace(currentWallpaperPath))
            _seen.Add(Normalize(currentWallpaperPath));

        return mode switch
        {
            RotationMode.InOrder => PickInOrder(items, currentWallpaperPath),
            RotationMode.NoRepeats => PickNoRepeats(items, currentWallpaperPath),
            RotationMode.Shuffle => PickShuffle(items, currentWallpaperPath),
            _ => PickShuffle(items, currentWallpaperPath)
        };
    }

    public void ResetHistory() => _seen.Clear();

    private static WallpaperItem PickInOrder(IReadOnlyList<WallpaperItem> items, string? currentPath)
    {
        int currentIndex = LibraryService.FindActiveWallpaperIndex(items, currentPath);
        bool matchesCurrent = !string.IsNullOrWhiteSpace(currentPath) &&
                              string.Equals(items[currentIndex].FullPath, Normalize(currentPath), StringComparison.OrdinalIgnoreCase);
        int nextIndex = matchesCurrent ? (currentIndex + 1) % items.Count : 0;
        return items[nextIndex];
    }

    private WallpaperItem PickNoRepeats(IReadOnlyList<WallpaperItem> items, string? currentPath)
    {
        string normalizedCurrent = Normalize(currentPath);
        List<WallpaperItem> unseen = items
            .Where(i => !_seen.Contains(i.FullPath) && !string.Equals(i.FullPath, normalizedCurrent, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (unseen.Count == 0)
        {
            _seen.Clear();
            if (!string.IsNullOrEmpty(normalizedCurrent))
                _seen.Add(normalizedCurrent);

            unseen = items
                .Where(i => !string.Equals(i.FullPath, normalizedCurrent, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        WallpaperItem chosen = unseen.Count > 0 ? unseen[_rng.Next(unseen.Count)] : items[0];
        _seen.Add(chosen.FullPath);
        return chosen;
    }

    private WallpaperItem PickShuffle(IReadOnlyList<WallpaperItem> items, string? currentPath)
    {
        string normalizedCurrent = Normalize(currentPath);
        List<WallpaperItem> pool = items
            .Where(i => !string.Equals(i.FullPath, normalizedCurrent, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return pool.Count > 0 ? pool[_rng.Next(pool.Count)] : items[0];
    }

    private static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        try { return Path.GetFullPath(path); }
        catch { return path; }
    }
}
