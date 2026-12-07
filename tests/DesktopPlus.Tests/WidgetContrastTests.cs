using System.Windows.Media;
using DesktopPlus.Widgets;
using Xunit;

namespace DesktopPlus.Tests;

public class WidgetContrastTests
{
    [Fact]
    public void WhiteTextOnLightWallpaperTurnsDark() =>
        Assert.Equal(WidgetContrast.Dark, WidgetContrast.Pick(Colors.White, WidgetContrast.Luminance(Color.FromRgb(0xEE, 0xEE, 0xE8))));

    [Fact]
    public void ReadableThemeColorIsKept() =>
        Assert.Equal(Colors.White, WidgetContrast.Pick(Colors.White, WidgetContrast.Luminance(Color.FromRgb(0x20, 0x20, 0x24))));

    [Fact]
    public void DarkTextOnDarkBackgroundTurnsWhite() =>
        Assert.Equal(WidgetContrast.Light, WidgetContrast.Pick(Color.FromRgb(0x1A, 0x1A, 0x1E), 0.01));

    [Fact]
    public void OpaqueCardHidesTheWallpaper() =>
        Assert.Equal(0, WidgetContrast.Behind(new SolidColorBrush(Colors.Black), 1), 6);

    [Fact]
    public void SeeThroughCardBlends()
    {
        double behind = WidgetContrast.Behind(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), 1);
        Assert.InRange(behind, 0.49, 0.51);
    }
}
