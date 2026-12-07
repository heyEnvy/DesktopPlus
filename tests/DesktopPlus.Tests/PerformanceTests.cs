using DesktopPlus.Config;

namespace DesktopPlus.Tests;

public class PerformanceTests
{
    private static readonly Settings Choices = new()
    {
        PerformancePluggedIn = PerformanceMode.Off,
        PerformanceOnBattery = PerformanceMode.Minimal,
        PerformanceOnSaver = PerformanceMode.Extreme,
    };

    [Theory]
    [InlineData(false, false, true, false, PerformanceMode.Off)]
    [InlineData(false, true, true, false, PerformanceMode.Off)]
    [InlineData(false, true, false, false, PerformanceMode.Minimal)]
    [InlineData(false, true, false, true, PerformanceMode.Extreme)]
    [InlineData(false, false, false, false, PerformanceMode.Off)]
    [InlineData(true, false, true, false, PerformanceMode.Extreme)]
    public void Picks_the_mode(bool fullScreen, bool hasBattery, bool onAc, bool saver, PerformanceMode expected) =>
        Assert.Equal(expected, Performance.Resolve(fullScreen, hasBattery, onAc, saver, Choices));
}
