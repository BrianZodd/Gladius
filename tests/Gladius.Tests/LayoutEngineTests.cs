using Gladius.Core.Models;
using Gladius.Core.Services;
using Xunit;

namespace Gladius.Tests;

public sealed class LayoutEngineTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ShearedStrip_WithFewWallpapers_IsAlwaysCentered(int count)
    {
        GladiusConfig cfg = new() { NumberOfPictures = 7 };
        const float viewportW = 1920f;
        const float viewportH = 1080f;

        LayoutViewportResult res = LayoutEngine.Compute(
            GalleryLayout.ShearedStrip, count, 0, viewportW, viewportH, 0f, 0f, cfg);

        Assert.Equal(count, res.Cards.Count);
        Assert.True(res.CenterOffsetX > 0f);
        Assert.Equal(0f, res.MaxScrollX);

        float avgCenterX = res.Cards.Average(c => c.CenterX);
        Assert.InRange(avgCenterX, viewportW * 0.5f - 1f, viewportW * 0.5f + 1f);
    }

    [Fact]
    public void CarouselDepthFan_CenterSelectedCardAtViewportMidpoint()
    {
        GladiusConfig cfg = new();
        const float viewportW = 1920f;
        const float viewportH = 1080f;

        foreach (GalleryLayout layout in new[] { GalleryLayout.Carousel, GalleryLayout.Depth, GalleryLayout.Fan })
        {
            LayoutViewportResult res = LayoutEngine.Compute(layout, 10, 4, viewportW, viewportH, 0f, 0f, cfg);
            LayoutCardFrame selected = res.Cards.Single(c => c.IsSelected);
            Assert.Equal(4, selected.Index);
            Assert.InRange(selected.CenterX, viewportW * 0.5f - 0.5f, viewportW * 0.5f + 0.5f);
        }
    }

    [Fact]
    public void Grid_WithTwoWallpapers_CentersHorizontally()
    {
        GladiusConfig cfg = new();
        const float viewportW = 1920f;
        const float viewportH = 1080f;

        LayoutViewportResult res = LayoutEngine.Compute(GalleryLayout.Grid, 2, 0, viewportW, viewportH, 0f, 0f, cfg);
        Assert.Equal(2, res.Cards.Count);
        float avgCenterX = res.Cards.Average(c => c.CenterX);
        Assert.InRange(avgCenterX, viewportW * 0.5f - 1f, viewportW * 0.5f + 1f);
    }

    [Fact]
    public void RandomLayout_DontRepeat_ExhaustsCandidatesBeforeRepeating()
    {
        LayoutEngine engine = new(new Random(42));
        GladiusConfig cfg = new()
        {
            GalleryLayout = GalleryLayout.Random,
            ExcludeGridFromRandom = true,
            DontRepeatLayouts = true
        };

        HashSet<GalleryLayout> seen = [];
        for (int i = 0; i < 4; i++)
        {
            GalleryLayout picked = engine.ResolveLayout(cfg);
            Assert.NotEqual(GalleryLayout.Grid, picked);
            Assert.True(seen.Add(picked));
        }
    }
}
