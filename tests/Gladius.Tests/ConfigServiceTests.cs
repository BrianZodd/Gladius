using Gladius.Core.Models;
using Gladius.Core.Services;
using Xunit;

namespace Gladius.Tests;

public sealed class ConfigServiceTests
{
    [Fact]
    public void FreshConfig_NeedsFirstRunSetup()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gladius-test-{Guid.NewGuid():N}", "config.json");
        ConfigService svc = new(path);
        GladiusConfig cfg = svc.Load();

        Assert.True(svc.NeedsFirstRunSetup(cfg));
        Assert.Equal("#CD0000", cfg.BorderColor);
        Assert.Equal(GalleryLayout.ShearedStrip, cfg.GalleryLayout);
        Assert.True(cfg.ShowHints);
    }

    [Fact]
    public void LegacyV1Config_MigratesCleanly()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"gladius-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        string wallDir = Path.Combine(dir, "walls");
        Directory.CreateDirectory(wallDir);
        string cfgPath = Path.Combine(dir, "config.json");

        try
        {
            string escaped = wallDir.Replace("\\", "\\\\");
            File.WriteAllText(cfgPath, $$"""
            {
              "wallpaper_path": "{{escaped}}",
              "recursive": false,
              "number_of_pictures": 99,
              "backdrop": "dim",
              "fit_mode": "span",
              "hotkey": null
            }
            """);

            ConfigService svc = new(cfgPath);
            GladiusConfig cfg = svc.Load();

            Assert.Equal(wallDir, cfg.WallpaperPath);
            Assert.False(cfg.Recursive);
            Assert.Equal(15, cfg.NumberOfPictures); // clamped to [3, 15]
            Assert.Equal(OverlayBackdrop.Dim, cfg.Backdrop);
            Assert.Equal(WallpaperFitMode.Span, cfg.FitMode);
            Assert.Equal("Alt+W", cfg.Hotkey);
            Assert.True(cfg.HasCompletedSetup);
            Assert.False(svc.NeedsFirstRunSetup(cfg));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
