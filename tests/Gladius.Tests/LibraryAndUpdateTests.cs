using Gladius.Core.Models;
using Gladius.Core.Services;
using Xunit;

namespace Gladius.Tests;

public sealed class LibraryAndUpdateTests
{
    [Fact]
    public void ComputeCacheKey_SubfoldersWithSameFileName_DoNotCollide()
    {
        string k1 = LibraryService.ComputeCacheKey(@"C:\Walls\A\sunset.jpg", 1000, 5000);
        string k2 = LibraryService.ComputeCacheKey(@"C:\Walls\B\sunset.jpg", 1000, 5000);
        Assert.NotEqual(k1, k2);
    }

    [Fact]
    public void Scan_RespectsRecursiveFlag()
    {
        string root = Path.Combine(Path.GetTempPath(), $"gladius-lib-{Guid.NewGuid():N}");
        string sub = Path.Combine(root, "nested");
        Directory.CreateDirectory(sub);

        try
        {
            File.WriteAllBytes(Path.Combine(root, "top.png"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(sub, "deep.webp"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(root, "notes.txt"), [1, 2, 3]);

            LibraryService svc = new();
            IReadOnlyList<WallpaperItem> flat = svc.Scan(root, recursive: false);
            IReadOnlyList<WallpaperItem> deep = svc.Scan(root, recursive: true);

            Assert.Single(flat);
            Assert.Equal(2, deep.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("v2.1.0", "2.0.0", true)]
    [InlineData("v2.0.0", "2.0.0", false)]
    [InlineData("v1.9.9", "2.0.0", false)]
    [InlineData("not-a-version", "2.0.0", false)]
    public void UpdateService_IsNewer_ComparesVersionsSafely(string candidate, string current, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsNewer(candidate, current));
    }
}
