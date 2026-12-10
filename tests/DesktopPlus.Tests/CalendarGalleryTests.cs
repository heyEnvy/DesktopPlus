using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopPlus.Config;
using DesktopPlus.Widgets;
using Xunit;

namespace DesktopPlus.Tests;

public class CalendarEntryTests
{
    [Fact]
    public void EntriesSurviveSaveAndLoad()
    {
        var saved = new Settings { CalendarEntries = [new(new DateOnly(2026, 12, 24), CalendarMark.Goal, "Finish the book", "#FF5C5C")] };
        string json = JsonSerializer.Serialize(saved, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } });
        CalendarEntry entry = Assert.Single(Settings.Parse(json)!.CalendarEntries);
        Assert.Equal(saved.CalendarEntries[0], entry);
    }

    [Fact]
    public void OldSettingsHaveNoEntries() => Assert.Empty(Settings.Parse("{}")!.CalendarEntries);
}

public class GalleryTests
{
    private static string Picture(int width, int height, BitmapEncoder encoder, ushort? orientation = null)
    {
        var pixels = new byte[width * height * 4];
        BitmapSource source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        BitmapMetadata? metadata = null;
        if (orientation is { } o)
        {
            metadata = new BitmapMetadata("jpg");
            metadata.SetQuery("System.Photo.Orientation", o);
        }

        encoder.Frames.Add(BitmapFrame.Create(source, null, metadata, null));
        string file = Path.Combine(Directory.CreateTempSubdirectory().FullName, encoder is JpegBitmapEncoder ? "p.jpg" : "p.png");
        using (FileStream stream = File.Create(file))
        {
            encoder.Save(stream);
        }

        return file;
    }

    [Fact]
    public void BigPhotoIsDecodedAtTheShownSizeAndLeftUnlocked()
    {
        string file = Picture(2000, 1000, new PngBitmapEncoder());
        BitmapSource bitmap = GalleryWidget.Load(file, 300)!;
        Assert.Equal((300, 150), (bitmap.PixelWidth, bitmap.PixelHeight));
        File.Delete(file);
    }

    [Fact]
    public void SmallPhotoIsNotBlownUp()
    {
        BitmapSource bitmap = GalleryWidget.Load(Picture(200, 100, new PngBitmapEncoder()), 600)!;
        Assert.Equal((200, 100), (bitmap.PixelWidth, bitmap.PixelHeight));
    }

    [Fact]
    public void SidewaysPhoneshotIsTurnedUpright()
    {
        BitmapSource bitmap = GalleryWidget.Load(Picture(400, 200, new JpegBitmapEncoder(), orientation: 6), 1000)!;
        Assert.Equal((200, 400), (bitmap.PixelWidth, bitmap.PixelHeight));
    }

    [Fact]
    public void UnreadableFileGivesNothing()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "broken.jpg");
        File.WriteAllText(file, "not a picture");
        Assert.Null(GalleryWidget.Load(file, 300));
    }

    [Theory]
    [InlineData(@"C:\a\clip.MP4", true)]
    [InlineData(@"C:\a\photo.jpg", false)]
    public void VideosAreToldApart(string path, bool video) => Assert.Equal(video, GalleryWidget.IsVideo(path));
}
