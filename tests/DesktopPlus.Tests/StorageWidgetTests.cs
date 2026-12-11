using DesktopPlus.Widgets;

namespace DesktopPlus.Tests;

public class StorageWidgetTests
{
    [Theory]
    [InlineData(500L << 20, "500 MB")]
    [InlineData(5L << 30, "5.0 GB")]
    [InlineData(37L << 29, "18.5 GB")]
    [InlineData(476L << 30, "476 GB")]
    [InlineData(3L << 39, "1.5 TB")]
    public void Formats_sizes(long bytes, string expected)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(expected, StorageWidget.Size(bytes));
    }
}
