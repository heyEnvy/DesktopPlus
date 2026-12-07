using System.Windows.Media;
using DesktopPlus.Bar;
using DesktopPlus.Config;

namespace DesktopPlus.Tests;

public class BarColorTests
{
    [Theory]
    [InlineData("#1E1E2E", 0xFF, 0x1E, 0x1E, 0x2E)]
    [InlineData("1E1E2E", 0xFF, 0x1E, 0x1E, 0x2E)]
    [InlineData("#80000000", 0x80, 0, 0, 0)]
    public void Parses_hex(string text, byte a, byte r, byte g, byte b) =>
        Assert.Equal(Color.FromArgb(a, r, g, b), Taskbar.ParseColor(text));

    [Theory]
    [InlineData("")]
    [InlineData("#XYZ")]
    [InlineData("not a color")]
    public void Ignores_bad_colors(string text) => Assert.Null(Taskbar.ParseColor(text));

    [Fact]
    public void Offset_is_clamped() => Assert.Equal(600, new Settings { TaskOffset = 5000 }.TaskOffset);
}
