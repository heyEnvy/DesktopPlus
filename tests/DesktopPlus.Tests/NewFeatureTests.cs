using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Themes;
using DesktopPlus.Widgets;
using Xunit;

namespace DesktopPlus.Tests;

public class NewFeatureTests
{
    [Theory]
    [InlineData(0, "Clear")]
    [InlineData(63, "Rain")]
    [InlineData(99, "Thunderstorm with hail")]
    [InlineData(1234, "Unknown")]
    public void WeatherCodesHaveNames(int code, string name) => Assert.Equal(name, WeatherWidget.Describe(code));

    [Theory]
    [InlineData(500, "500 B/s")]
    [InlineData(2048, "2 KB/s")]
    [InlineData(3 * 1024 * 1024, "3.0 MB/s")]
    public void NetworkRatesRead(double bytes, string text) => Assert.Equal(text, NetworkWidget.Rate(bytes).Replace(',', '.'));

    [Fact]
    public void RulesMatchProgramNamesWithOrWithoutExe()
    {
        AppRule[] rules = [new("Chrome.exe", AppRule.Hide), new("vlc", "Windows 7")];
        Assert.Equal(AppRule.Hide, AppRules.Match(rules, "chrome")?.Action);
        Assert.Equal("Windows 7", AppRules.Match(rules, "VLC")?.Action);
        Assert.Null(AppRules.Match(rules, "notepad"));
    }

    [Fact]
    public void BackupMovesPathsToTheNewProfile()
    {
        string json = """{ "StartIconFile": "C:\\Users\\old\\AppData\\Roaming\\DesktopPlus\\Icons\\start.png" }""";
        string moved = Backup.MovePaths(json, @"C:\Users\old\AppData\Roaming\DesktopPlus", @"C:\Users\new\AppData\Roaming\DesktopPlus");
        Assert.Contains(@"C:\\Users\\new\\AppData\\Roaming\\DesktopPlus\\Icons", moved);
    }

    [Fact]
    public void SettingsFromDuskBarStillLoad()
    {
        Settings? old = Settings.Parse("""{ "SearchAction": "DuskBarSearch", "LauncherPinned": ["duskbar:settings"] }""");
        Assert.Equal(SearchAction.DesktopPlusSearch, old!.SearchAction);
        Assert.Equal(["desktopplus:settings"], old.LauncherPinned);
    }

    [Fact]
    public void RestoredSettingsReplaceCurrentOnes()
    {
        var target = new Settings();
        var source = new Settings { WeatherCity = "Oslo", PomodoroMinutes = 40, AppRules = [new("vlc", AppRule.Hide)] };
        source.Pinned.Add("app");
        target.CopyFrom(source);
        Assert.Equal("Oslo", target.WeatherCity);
        Assert.Equal(40, target.PomodoroMinutes);
        Assert.Single(target.AppRules);
        Assert.Equal(["app"], target.Pinned);
    }

    [Fact]
    public void EditedThemeKeepsItsBase()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        string xaml = ThemeEditor.Write("Liquid Glass", new Dictionary<string, object>
        {
            ["BarCornerRadius"] = 12.0,
            ["Foreground"] = System.Windows.Media.Colors.Black,
            ["BarMaterial"] = "Glass",
        });
        Assert.Equal("Liquid Glass", ThemeEditor.BaseOf(xaml));
        Assert.Contains("<CornerRadius x:Key=\"BarCornerRadius\">12</CornerRadius>", xaml);
        Assert.Contains("<SolidColorBrush x:Key=\"Foreground\" Color=\"#FF000000\" />", xaml);
    }
}
