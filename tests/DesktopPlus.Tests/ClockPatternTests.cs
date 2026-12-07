using DesktopPlus.Bar;

namespace DesktopPlus.Tests;

public class ClockPatternTests
{
    [Theory]
    [InlineData("h:mm tt", "h:mm")]
    [InlineData("tt h:mm", "h:mm")]
    [InlineData("HH:mm", "HH:mm")]
    [InlineData("h:mm:ss tt", "h:mm:ss")]
    public void Drops_am_pm(string pattern, string expected) => Assert.Equal(expected, ClockButton.CompactTime(pattern));

    [Theory]
    [InlineData("M/d/yyyy", "M/d")]
    [InlineData("dd.MM.yyyy", "dd.MM")]
    [InlineData("yyyy-MM-dd", "MM-dd")]
    [InlineData("d/M/yy", "d/M")]
    public void Drops_the_year(string pattern, string expected) => Assert.Equal(expected, ClockButton.CompactDate(pattern));
}
