using System.IO;
using System.Linq;
using System.Threading;
using DesktopPlus.Explorer;

namespace DesktopPlus.Tests;

public class ExplorerTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "2 KB")]
    [InlineData(5L * 1024 * 1024, "5 MB")]
    [InlineData(150L * 1024 * 1024, "150 MB")]
    [InlineData(3L * 1024 * 1024 * 1024, "3 GB")]
    public void Formats_sizes(long bytes, string expected) => Assert.Equal(expected, ExplorerPath.FormatSize(bytes));

    [Theory]
    [InlineData(@"C:\Users\x", @"C:\Users")]
    [InlineData(@"C:\Users\", @"C:\")]
    [InlineData(@"C:\Users", @"C:\")]
    [InlineData(@"C:\", "")]
    public void Finds_parent(string path, string parent) => Assert.Equal(parent, ExplorerPath.Parent(path));

    [Fact]
    public void This_pc_has_no_parent() => Assert.Null(ExplorerPath.Parent(ExplorerPath.ThisPc));

    [Theory]
    [InlineData("shell:Downloads")]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}")]
    [InlineData("https://example.com")]
    public void Spots_shell_addresses(string address)
    {
        Assert.True(ExplorerPath.IsShell(address));
        Assert.Null(ExplorerPath.Resolve(address));
    }

    [Fact]
    public void Resolves_only_folders_that_exist()
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        Assert.Equal(Path.TrimEndingDirectorySeparator(temp), Path.TrimEndingDirectorySeparator(ExplorerPath.Resolve($"\"{temp}\"")!));
        Assert.Null(ExplorerPath.Resolve(Path.Combine(temp, Guid.NewGuid().ToString("N"))));
        Assert.Null(ExplorerPath.Resolve(""));
        Assert.Null(ExplorerPath.Resolve("bad|name"));
    }

    [Fact]
    public void Bare_drive_letter_means_the_drive_root()
    {
        string drive = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Equal(drive, ExplorerPath.Resolve(drive[..2]));
    }

    [Fact]
    public void Sorts_numbers_naturally() =>
        Assert.Equal(["file2", "file10"], new[] { "file10", "file2" }.OrderBy(n => n, NaturalComparer.Instance));

    [Fact]
    public void Lists_with_folders_first_and_skips_hidden_until_asked()
    {
        string dir = Directory.CreateTempSubdirectory("dplus-explorer").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "b.txt"), "12345");
            File.WriteAllText(Path.Combine(dir, "a10.txt"), "");
            File.WriteAllText(Path.Combine(dir, "a2.txt"), "");
            Directory.CreateDirectory(Path.Combine(dir, "zfolder"));
            string hidden = Path.Combine(dir, "secret.txt");
            File.WriteAllText(hidden, "");
            File.SetAttributes(hidden, FileAttributes.Hidden);

            var visible = ExplorerEntry.List(dir, showHidden: false, CancellationToken.None);
            visible.Sort(ExplorerEntry.Order(SortColumn.Name, descending: false));
            Assert.Equal(["zfolder", "a2.txt", "a10.txt", "b.txt"], visible.Select(e => e.Name));

            visible.Sort(ExplorerEntry.Order(SortColumn.Size, descending: true));
            Assert.Equal(["zfolder", "b.txt"], visible.Select(e => e.Name).Where(n => n is "zfolder" or "b.txt"));
            Assert.Equal("5 B", visible.Single(e => e.Name == "b.txt").SizeText);

            Assert.Contains(ExplorerEntry.List(dir, showHidden: true, CancellationToken.None), e => e.Name == "secret.txt");
            Assert.Equal("New folder", ExplorerPath.UniqueName(dir, "New folder"));
            Assert.Equal("zfolder (2)", ExplorerPath.UniqueName(dir, "zfolder"));
        }
        finally
        {
            foreach (string file in Directory.GetFiles(dir))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(dir, recursive: true);
        }
    }
}
