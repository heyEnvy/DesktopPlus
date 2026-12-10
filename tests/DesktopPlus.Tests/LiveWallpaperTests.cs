using System.IO;
using System.Windows;
using System.Windows.Media;
using DesktopPlus.Wallpaper;
using Xunit;

namespace DesktopPlus.Tests;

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

    // A 16:9 video on a 4:3 screen: Fit letterboxes, Fill crops the sides, Stretch distorts.
    [Theory]
    [InlineData(Stretch.Uniform, 0, 60, 640, 360)]
    [InlineData(Stretch.UniformToFill, -106.67, 0, 853.33, 480)]
    [InlineData(Stretch.Fill, 0, 0, 640, 480)]
    public void VideoIsFittedAndCentred(Stretch stretch, double x, double y, double width, double height)
    {
        Rect r = LiveWallpaper.Fit(new Size(1920, 1080), new Size(640, 480), stretch);
        Assert.Equal(new[] { x, y, width, height }, new[] { r.X, r.Y, r.Width, r.Height }.Select(v => Math.Round(v, 2)));
    }
}

public class WallpaperEngineTests
{
    private static string Folder(string projectJson, string? file)
    {
        string dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "project.json"), projectJson);
        if (file != null)
        {
            File.WriteAllText(Path.Combine(dir, file), "x");
        }

        return dir;
    }

    [Fact]
    public void VideoProjectIsListed()
    {
        var video = WallpaperEngine.ReadVideo(Folder("""{"type":"Video","file":"a.mp4","title":"Cool"}""", "a.mp4"));
        Assert.Equal("Cool", video?.Title);
    }

    [Theory]
    [InlineData("""{"type":"scene","file":"scene.pkg","title":"S"}""", "scene.pkg")]
    [InlineData("""{"type":"video","file":"gone.mp4","title":"V"}""", null)]
    [InlineData("not json", null)]
    public void NonVideoOrBrokenIsSkipped(string json, string? file) =>
        Assert.Null(WallpaperEngine.ReadVideo(Folder(json, file)));
}
