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

    // Grey reads better with white text than the old WCAG 2 ratio claimed (it turned such text black).
    [Theory]
    [InlineData(0x80)]
    [InlineData(0x94)]
    public void MidGreyKeepsWhiteText(byte grey) =>
        Assert.Equal(Colors.White, WidgetContrast.Pick(Colors.White, Flat(WidgetContrast.Luminance(Color.FromRgb(grey, grey, grey)))));

    [Fact]
    public void LightGreyTurnsTextDark() =>
        Assert.Equal(WidgetContrast.Dark, WidgetContrast.Pick(Colors.White, Flat(WidgetContrast.Luminance(Color.FromRgb(0xD0, 0xD0, 0xD0)))));

    // Measured behind the clock and the weather widget over the same video: they must agree.
    [Fact]
    public void NeighboursOverTheSameGreyAgree()
    {
        Assert.Equal(Colors.White, WidgetContrast.Pick(Colors.White, (0.259, 0.284, 0.305)));
        Assert.Equal(Colors.White, WidgetContrast.Pick(Colors.White, (0.28, 0.30, 0.315)));
    }

    [Theory]
    [InlineData(1.0, 0.0, -100, -110)]
    [InlineData(0.0, 1.0, 100, 110)]
    [InlineData(0.5, 0.5, 0, 0)]
    public void LcHasAPCAsRangeAndSign(double text, double background, double min, double max)
    {
        double lc = WidgetContrast.Lc(text, background);
        Assert.InRange(lc, Math.Min(min, max), Math.Max(min, max));
    }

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
