using System.Windows.Media;
using DesktopPlus.Themes;

namespace DesktopPlus.Tests;

public class AccentColorTests
{
    private static byte[] Image(params (Color Color, int Count)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(new[] { p.Color.B, p.Color.G, p.Color.R, (byte)255 }, p.Count)).SelectMany(x => x).ToArray();

    [Fact]
    public void Picks_the_dominant_colorful_hue()
    {
        Color picked = AccentColor.Pick(Image((Color.FromRgb(20, 60, 200), 70), (Color.FromRgb(200, 40, 40), 30)))!.Value;
        Assert.True(picked.B > picked.R && picked.B > picked.G);
    }

    [Fact]
    public void Ignores_gray_and_dark_pixels()
    {
        Color picked = AccentColor.Pick(Image((Color.FromRgb(128, 128, 128), 900), (Color.FromRgb(5, 5, 5), 900), (Color.FromRgb(40, 180, 60), 20)))!.Value;
        Assert.True(picked.G > picked.R && picked.G > picked.B);
    }

    [Fact]
    public void Gray_only_gives_nothing() => Assert.Null(AccentColor.Pick(Image((Color.FromRgb(90, 90, 90), 100))));

    [Fact]
    public void Result_is_bright_enough_for_a_dark_bar()
    {
        Color picked = AccentColor.Pick(Image((Color.FromRgb(60, 10, 10), 100)))!.Value;
        Assert.True(Math.Max(picked.R, Math.Max(picked.G, picked.B)) >= 200);
    }

    [Fact]
    public void Muted_wallpapers_still_give_a_tint()
    {
        Color picked = AccentColor.Pick(Image((Color.FromRgb(100, 112, 96), 100)))!.Value;
        Assert.True(picked.G > picked.R && picked.G > picked.B);
    }
}
