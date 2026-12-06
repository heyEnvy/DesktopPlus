using DuskBar.Wallpaper;
using Xunit;

namespace DuskBar.Tests;

public class LiveWallpaperTests
{
    private static readonly Dictionary<string, string> Screens = new() { [@"\.\DISPLAY2"] = "b.mp4", [@"\.\DISPLAY3"] = "" };

    [Theory]
    [InlineData(@"\.\DISPLAY1", true, "a.mp4")]
    [InlineData(@"\.\DISPLAY2", false, "b.mp4")]
    [InlineData(@"\.\DISPLAY3", false, "")]
    [InlineData(@"\.\DISPLAY4", false, "a.mp4")]
    public void EachDisplayGetsItsVideo(string device, bool primary, string expected) =>
        Assert.Equal(expected, LiveWallpaper.VideoFor(device, primary, "a.mp4", Screens));

    [Fact]
    public void PrimaryIgnoresItsOwnEntry() =>
        Assert.Equal("a.mp4", LiveWallpaper.VideoFor(@"\.\DISPLAY2", true, "a.mp4", Screens));
}
