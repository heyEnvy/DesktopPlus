using System.Windows.Media;
using DesktopPlus.Widgets;
using Xunit;

namespace DesktopPlus.Tests;

public class WidgetContrastTests
{
    private static (double, double, double) Flat(double luminance) => (luminance, luminance, luminance);

    [Fact]
    public void BrightWallpaperWithAMidTonePatchTurnsTextDark() =>
        Assert.Equal(WidgetContrast.Dark, WidgetContrast.Pick(Colors.White, (0.3, 0.6, 0.9)));

    [Fact]
    public void WhiteTextOnLightWallpaperTurnsDark() =>
        Assert.Equal(WidgetContrast.Dark, WidgetContrast.Pick(Colors.White, Flat(WidgetContrast.Luminance(Color.FromRgb(0xEE, 0xEE, 0xE8)))));

    [Fact]
    public void MixedBackdropGoesByTheTypicalBrightness() =>
        Assert.Equal(WidgetContrast.Light, WidgetContrast.Pick(Colors.White, (0.01, 0.03, 0.5)));

    [Fact]
    public void ReadableThemeColorIsKept() =>
        Assert.Equal(Colors.White, WidgetContrast.Pick(Colors.White, Flat(WidgetContrast.Luminance(Color.FromRgb(0x20, 0x20, 0x24)))));

    [Fact]
    public void DarkTextOnDarkBackgroundTurnsWhite() =>
        Assert.Equal(WidgetContrast.Light, WidgetContrast.Pick(Color.FromRgb(0x1A, 0x1A, 0x1E), Flat(0.01)));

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
