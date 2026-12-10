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

    /// <summary>
    /// APCA, the perceptual contrast model in the WCAG 3 draft: how readable text of one luminance is on another, as Lc (0 to about 106; negative for light on dark).
    /// The older WCAG 2 ratio overrates black on mid tones, so it turned text black on a grey that reads better in white.
    /// </summary>
    public static double Lc(double text, double background)
    {
        static double SoftClamp(double y) => y > 0.022 ? y : y + Math.Pow(0.022 - y, 1.414);
        text = SoftClamp(text);
        background = SoftClamp(background);
        if (Math.Abs(background - text) < 0.0005)
        {
            return 0;
        }

        double sapc = background > text
            ? (Math.Pow(background, 0.56) - Math.Pow(text, 0.57)) * 1.14
            : (Math.Pow(background, 0.65) - Math.Pow(text, 0.62)) * 1.14;
        return Math.Abs(sapc) < 0.1 ? 0 : (sapc - Math.Sign(sapc) * 0.027) * 100;
    }

    public static double Behind(Brush? card, double backdrop)
    {
        (Color color, double opacity) = Average(card);
        double alpha = color.A / 255.0 * opacity;
        return alpha * Luminance(color) + (1 - alpha) * backdrop;
    }

    public static (double Low, double Mid, double High) Behind(Brush? card, (double Low, double Mid, double High) backdrop) =>
        (Behind(card, backdrop.Low), Behind(card, backdrop.Mid), Behind(card, backdrop.High));

    // The worst contrast a text color gets anywhere behind it, from the darkest to the brightest part of the backdrop.
    private static double Worst(Color text, (double Low, double Mid, double High) back) =>
        Math.Min(Math.Abs(Lc(Luminance(text), back.Low)), Math.Abs(Lc(Luminance(text), back.High)));

    // Lc 60 reads comfortably at widget sizes; under 30 neither black nor white works across the whole backdrop.
    public static Color Pick(Color text, (double Low, double Mid, double High) background)
    {
        double own = Worst(text, background);
        if (own >= 60)
        {
            return text;
        }

        Color best = Worst(Light, background) >= Worst(Dark, background) ? Light : Dark;
        // Bright and dark parts both sit behind the widget and neither color reads on both: go by the typical brightness.
        if (Worst(best, background) < 30)
        {
            best = Math.Abs(Lc(Luminance(Light), background.Mid)) >= Math.Abs(Lc(Luminance(Dark), background.Mid)) ? Light : Dark;
        }

        // Where black and white read about equally well, keep the theme's own color, so widgets over the same backdrop agree.
        return own >= 45 && Worst(best, background) < own + 10 ? text : best;
    }

    // The darkest and brightest parts of the wallpaper behind a widget (15th and 85th percentile), so a bright patch counts.
    public static (double Low, double Mid, double High)? Wallpaper(Int32Rect area, Int32Rect monitor)
    {
        if (LiveFrame(area) is { } frame)
        {
            return Spread(frame);
        }

        if (DesktopWallpaper.For(monitor) is not { } info)
        {
            return null;
        }

        if (DesktopWallpaper.Slice(info, area, 0) is not { } slice)
        {
            double flat = Luminance(info.Background);
            return (flat, flat, flat);
        }

        return Spread(slice.Image);
    }

    // With a live wallpaper the still picture Windows reports isn't what is on screen, so look at the video itself.
    private static BitmapSource? LiveFrame(Int32Rect area)
    {
        var center = new System.Drawing.Point(area.X + area.Width / 2, area.Y + area.Height / 2);
        if (DesktopPlus.Wallpaper.LiveWallpaper.SurfaceAt(center) is not { } live || live.Root is not FrameworkElement surface || surface.ActualWidth <= 0)
        {
            return null;
        }

        double k = surface.ActualWidth / live.Bounds.Width;
        var region = new Rect((area.X - live.Bounds.X) * k, (area.Y - live.Bounds.Y) * k, Math.Max(1, area.Width * k), Math.Max(1, area.Height * k));
        int width = 48, height = Math.Clamp((int)(48 * region.Height / region.Width), 1, 96);
        var brush = new VisualBrush(surface) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = region, Stretch = Stretch.Fill };
        var drawing = new DrawingVisual();
        using (DrawingContext dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(brush, null, new Rect(0, 0, width, height));
        }

        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(drawing);
        return target;
    }

    private static (double Low, double Mid, double High) Spread(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight, stride = width * 4;
        var pixels = new byte[stride * height];
        image.CopyPixels(pixels, stride, 0);
        int step = Math.Max(1, (int)Math.Sqrt(width * (double)height / 4096));
        var lumas = new List<double>();
        for (int y = 0; y < height; y += step)
        {
            for (int x = 0; x < width; x += step)
            {
                int i = y * stride + x * 4;
                lumas.Add(Luminance(Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i])));
            }
        }

        if (lumas.Count == 0)
        {
            return (0, 0, 0);
        }

        lumas.Sort();
        return (lumas[(int)(lumas.Count * 0.15)], lumas[lumas.Count / 2], lumas[Math.Min(lumas.Count - 1, (int)(lumas.Count * 0.85))]);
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
