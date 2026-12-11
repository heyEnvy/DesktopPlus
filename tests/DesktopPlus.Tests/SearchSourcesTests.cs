using DesktopPlus.Launcher;

namespace DesktopPlus.Tests;

public class SearchSourcesTests
{
    // Commands list the themes, whose pack:// addresses only parse once WPF has registered that scheme.
    static SearchSourcesTests() => _ = System.IO.Packaging.PackUriHelper.UriSchemePack;

    [Theory]
    [InlineData("12*4", "48")]
    [InlineData("(1+2)/4", "0.75")]
    [InlineData("10 % 4", "2")]
    [InlineData("0.1+0.2", "0.3")]
    public void Calculates(string expression, string expected) => Assert.Equal(expected, SearchSources.Calculate(expression));

    [Theory]
    [InlineData("")]
    [InlineData("1/0")]
    [InlineData("abs(2)")]
    [InlineData("1+")]
    public void Rejects_bad_math(string expression) => Assert.Null(SearchSources.Calculate(expression));

    [Fact]
    public void File_query_keeps_only_safe_words()
    {
        string sql = SearchSources.FileQuery("tax' OR 1=1; notes")!;
        Assert.DoesNotContain("'tax'", sql);
        Assert.Contains("CONTAINS(System.FileName, '\"tax*\"')", sql);
        Assert.Contains("CONTAINS(System.FileName, '\"notes*\"')", sql);
        Assert.DoesNotContain(";", sql);
    }

    [Fact]
    public void No_words_no_query() => Assert.Null(SearchSources.FileQuery("'\";"));

    [Fact]
    public void Commands_match_every_word()
    {
        Assert.Equal("Next track", Commands.Search("next")[0].Name);
        var clock = Commands.Search("widget clock");
        Assert.NotEmpty(clock);
        Assert.All(clock, h => Assert.Contains("clock", h.Name, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Commands.Search("zzqx"));
    }

    [Fact]
    public void Settings_command_carries_its_search() => Assert.Contains("“dock”", Commands.Search("settings dock")[0].Name);

    [Fact]
    public void Commands_list_all_and_skip_files()
    {
        Assert.True(SearchSources.Instant(">", SearchCategory.All).Count > 20);
        Assert.False(SearchSources.WantsFiles(">next", SearchCategory.All));
    }

    [Fact]
    public void Categories_narrow_the_file_query()
    {
        Assert.Contains("System.ItemType = 'Directory'", SearchSources.FileQuery("x", SearchCategory.Folders));
        Assert.Contains("System.FileExtension = '.png'", SearchSources.FileQuery("x", SearchCategory.Images));
        Assert.Contains("NOT (", SearchSources.FileQuery("x", SearchCategory.Others));
        Assert.DoesNotContain("'Directory'", SearchSources.FileQuery("x"));
    }
}
