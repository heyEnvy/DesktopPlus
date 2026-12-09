using DesktopPlus.Launcher;

namespace DesktopPlus.Tests;

public class AppSearchTests
{
    private static readonly string[] Apps =
        ["Visual Studio Code", "Calculator", "Discord", "Riot Client", "League of Legends", "Notepad", "Steam", "Code Writer"];

    private static IReadOnlyList<string> Search(string q) => AppSearch.Rank(Apps, a => a, _ => [], q);

    [Fact]
    public void Empty_query_keeps_everything_in_order() => Assert.Equal(Apps, Search("  "));

    [Fact]
    public void Prefix_beats_word_prefix_beats_substring()
    {
        Assert.Equal(["Code Writer", "Visual Studio Code"], Search("code"));
        Assert.Equal(["Calculator"], Search("lcul"));
    }

    [Fact]
    public void Initials_match()
    {
        Assert.Equal("Visual Studio Code", Search("vsc")[0]);
        Assert.Equal("League of Legends", Search("lol")[0]);
    }

    [Fact]
    public void No_match_returns_nothing() => Assert.Empty(Search("zzz"));

    [Fact]
    public void Case_is_ignored() => Assert.Equal("Discord", Search("DIS")[0]);
}
