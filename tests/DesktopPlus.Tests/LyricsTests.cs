using DesktopPlus.Media;
using Xunit;

namespace DesktopPlus.Tests;

public class LyricsTests
{
    [Fact]
    public void Synced_lyrics_are_timed_and_sorted()
    {
        var lines = Lyrics.ParseSynced("[00:12.50] second\n[00:01.00]first\n[00:05.00][01:00.00]chorus\nno stamp");

        Assert.Equal(["first", "chorus", "second", "chorus"], lines.Select(l => l.Text));
        Assert.Equal(TimeSpan.FromSeconds(12.5), lines[2].Time);
        Assert.Equal(TimeSpan.FromMinutes(1), lines[3].Time);
    }

    [Fact]
    public void Text_without_stamps_has_no_synced_lines() => Assert.Empty(Lyrics.ParseSynced("just words\nmore words"));
}
