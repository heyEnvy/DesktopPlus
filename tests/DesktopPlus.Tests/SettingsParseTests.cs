using DesktopPlus.Config;
using Xunit;

namespace DesktopPlus.Tests;

public class SettingsParseTests
{
    [Fact]
    public void UnknownKeysAreIgnored() => Assert.NotNull(Settings.Parse("{\"NoSuchSetting\":1}"));

    [Fact]
    public void NullJsonGivesNull() => Assert.Null(Settings.Parse("null"));

    [Fact]
    public void BrokenJsonThrows() => Assert.ThrowsAny<Exception>(() => Settings.Parse("{oops"));
}
