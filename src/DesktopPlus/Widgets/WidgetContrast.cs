using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopPlus.Bar;

namespace DesktopPlus.Widgets;

internal static class WidgetContrast
{
    public static readonly Color Dark = Color.FromRgb(0x14, 0x14, 0x18);
    public static readonly Color Light = Colors.White;

    public static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            double s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    public static double Ratio(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    public static double Behind(Brush? card, double backdrop)
    {
        (Color color, double opacity) = Average(card);
        double alpha = color.A / 255.0 * opacity;
        return alpha * Luminance(color) + (1 - alpha) * backdrop;
    }

    public static Color Pick(Color text, double background)
    {
        if (Ratio(Luminance(text), background) >= 4.5)
        {
            return text;
        }

        return Ratio(Luminance(Light), background) >= Ratio(Luminance(Dark), background) ? Light : Dark;
    }

    public static double? Wallpaper(Int32Rect area, Int32Rect monitor)
    {
        if (DesktopWallpaper.For(monitor) is not { } info)
        {
            return null;
        }

        if (DesktopWallpaper.Slice(info, area, 0) is not { } slice)
        {
            return Luminance(info.Background);
        }

        return Average(slice.Image);
    }

    private static double Average(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        image.CopyPixels(pixels, stride, 0);
        int step = Math.Max(1, (int)Math.Sqrt(width * (double)height / 4096));
        double sum = 0;
        int count = 0;
        for (int y = 0; y < height; y += step)
        {
            for (int x = 0; x < width; x += step)
            {
                int i = y * stride + x * 4;
                sum += Luminance(Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]));
                count++;
            }
        }

        return count == 0 ? 0 : sum / count;
    }

    private static (Color Color, double Opacity) Average(Brush? brush) => brush switch
    {
        SolidColorBrush solid => (solid.Color, solid.Opacity),
        GradientBrush { GradientStops.Count: > 0 } gradient => (Mix(gradient.GradientStops.Select(s => s.Color)), gradient.Opacity),
        _ => (Colors.Transparent, 1),
    };

    private static Color Mix(IEnumerable<Color> colors)
    {
        var list = colors.ToList();
        return Color.FromArgb(
            (byte)list.Average(c => c.A), (byte)list.Average(c => c.R), (byte)list.Average(c => c.G), (byte)list.Average(c => c.B));
    }
}
