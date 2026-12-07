using System.Windows.Media;

namespace DesktopPlus.Widgets;

internal sealed record WidgetLook(Brush Background, Brush Border, double BorderWidth, double Radius, Brush Foreground, Brush Subtle, Brush Track, FontFamily? Font = null, Color? Glow = null)
{
    public static readonly string[] Names = ["Dark", "Light", "Neon", "Retro"];

    public static WidgetLook? For(string theme) => theme switch
    {
        "Light" => new(Hex("#F2F7F7FA"), Hex("#1F000000"), 1, 16, Hex("#FF1A1A1E"), Hex("#FF5E5E66"), Hex("#1A000000")),
        "Neon" => new(Hex("#F00A0A14"), Hex("#FF00E5FF"), 1.5, 14, Hex("#FFE6FCFF"), Hex("#FFFF4FD8"), Hex("#2600E5FF"), null, Color.FromRgb(0x00, 0xE5, 0xFF)),
        "Retro" => new(new LinearGradientBrush(Color.FromRgb(0x3A, 0x6E, 0xE0), Color.FromRgb(0x1C, 0x3F, 0x9E), 90), Hex("#FF0B2A78"), 2, 8, Hex("#FFFFFFFF"), Hex("#FFC8DBFF"), Hex("#40000000"), new FontFamily("Tahoma")),
        "Dark" => new(Hex("#CC0E0E12"), Hex("#1FFFFFFF"), 1, 16, Hex("#FFFFFFFF"), Hex("#FFA0A0AA"), Hex("#26FFFFFF")),
        _ => null,
    };

    private static Brush Hex(string value)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        brush.Freeze();
        return brush;
    }
}
