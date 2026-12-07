using DesktopPlus.Launcher;

namespace DesktopPlus.Tests;

public class SearchSourcesTests
{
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
    public void Categories_narrow_the_file_query()
    {
        Assert.Contains("System.ItemType = 'Directory'", SearchSources.FileQuery("x", SearchCategory.Folders));
        Assert.Contains("System.FileExtension = '.png'", SearchSources.FileQuery("x", SearchCategory.Images));
        Assert.Contains("NOT (", SearchSources.FileQuery("x", SearchCategory.Others));
        Assert.DoesNotContain("'Directory'", SearchSources.FileQuery("x"));
    }
}
