using Gladius.Core.Models;
using Gladius.Core.Services;
using Xunit;

namespace Gladius.Tests;

public sealed class RotationServiceTests
{
    private static List<WallpaperItem> SampleItems(int count) =>
        Enumerable.Range(0, count)
            .Select(i => new WallpaperItem($@"C:\Walls\w{i}.jpg", $"w{i}.jpg", 100 + i, 1024, $"k{i}"))
            .ToList();

    [Fact]
    public void InOrder_AdvancesSequentiallyAndWraps()
    {
        RotationService svc = new(new Random(1));
        List<WallpaperItem> items = SampleItems(3);

        WallpaperItem? next0 = svc.PickNext(items, RotationMode.InOrder, items[0].FullPath);
        WallpaperItem? next2 = svc.PickNext(items, RotationMode.InOrder, items[2].FullPath);

        Assert.Equal(items[1].FullPath, next0?.FullPath);
        Assert.Equal(items[0].FullPath, next2?.FullPath);
    }

    [Fact]
    public void NoRepeats_VisitsEveryWallpaperBeforeRepeating()
    {
        RotationService svc = new(new Random(7));
        List<WallpaperItem> items = SampleItems(5);
        string current = items[0].FullPath;
        HashSet<string> visited = new(StringComparer.OrdinalIgnoreCase) { current };

        for (int i = 0; i < 4; i++)
        {
            WallpaperItem? next = svc.PickNext(items, RotationMode.NoRepeats, current);
            Assert.NotNull(next);
            Assert.True(visited.Add(next!.FullPath));
            current = next.FullPath;
        }

        Assert.Equal(5, visited.Count);
    }
}
