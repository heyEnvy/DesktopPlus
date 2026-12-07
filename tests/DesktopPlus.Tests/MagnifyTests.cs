using DesktopPlus.Bar;
using DesktopPlus.Config;

namespace DesktopPlus.Tests;

public class MagnifyTests
{
    [Fact]
    public void Hovered_icon_grows_most_and_only_its_neighbors_grow_a_little()
    {
        double[] scales = Enumerable.Range(0, 6).Select(i => Taskbar.MagnifyScale(i, 2, MagnifyStrength.Medium)).ToArray();
        Assert.Equal([1, 1.08, 1.3, 1.08, 1, 1], scales);
    }

    [Theory]
    [InlineData(MagnifyStrength.Subtle)]
    [InlineData(MagnifyStrength.Medium)]
    [InlineData(MagnifyStrength.Strong)]
    public void Neighbors_never_outgrow_the_hovered_icon(MagnifyStrength strength) =>
        Assert.True(Taskbar.MagnifyScale(3, 3, strength) > Taskbar.MagnifyScale(4, 3, strength));

    [Fact]
    public void Nothing_grows_without_a_hovered_icon() => Assert.Equal(1, Taskbar.MagnifyScale(0, -1, MagnifyStrength.Strong));
}
