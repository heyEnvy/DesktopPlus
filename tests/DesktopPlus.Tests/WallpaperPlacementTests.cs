using System.Windows;
using DesktopPlus.Bar;

namespace DesktopPlus.Tests;

public class WallpaperPlacementTests
{
    private static readonly Int32Rect Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void Fill_covers_the_monitor_and_crops_the_long_side() =>
        Assert.Equal(new Rect(0, -540, 1920, 2160), DesktopWallpaper.Placement(WallpaperFit.Fill, new Size(1000, 1125), Monitor));

    [Fact]
    public void Fit_letterboxes() =>
        Assert.Equal(new Rect(480, 0, 960, 1080), DesktopWallpaper.Placement(WallpaperFit.Fit, new Size(1000, 1125), Monitor));

    [Fact]
    public void Stretch_matches_the_monitor() =>
        Assert.Equal(new Rect(0, 0, 1920, 1080), DesktopWallpaper.Placement(WallpaperFit.Stretch, new Size(10, 10), Monitor));

    [Fact]
    public void Center_keeps_pixel_size() =>
        Assert.Equal(new Rect(860, 440, 200, 200), DesktopWallpaper.Placement(WallpaperFit.Center, new Size(200, 200), new Int32Rect(0, 0, 1920, 1080)));

    [Fact]
    public void Follows_the_monitor_offset() =>
        Assert.Equal(new Rect(1920, 0, 1920, 1080), DesktopWallpaper.Placement(WallpaperFit.Fill, new Size(1920, 1080), new Int32Rect(1920, 0, 1920, 1080)));
}
