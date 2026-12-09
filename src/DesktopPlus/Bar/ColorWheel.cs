using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopPlus.Bar;

/// <summary>Pick any colour by eye: hue around the wheel, saturation toward the middle, brightness on the bar below.</summary>
internal sealed class ColorWheel : FrameworkElement
{
    private const double Diameter = 190, BarHeight = 18, Gap = 14;
    private double _hue, _saturation, _value = 1;
    private int _dragging; // 0 none, 1 wheel, 2 brightness bar
    private BitmapSource _disc;

    public event Action<Color>? Changed;

    public ColorWheel(Color start)
    {
        Width = Diameter;
        Height = Diameter + Gap + BarHeight;
        Cursor = Cursors.Hand;
        (_hue, _saturation, _value) = ToHsv(start);
        _disc = Disc((int)Diameter, _value);
    }

    public Color Current => FromHsv(_hue, _saturation, _value);

    /// <summary>A wheel image at one brightness. The outside is transparent, with a soft edge.</summary>
    public static BitmapSource Disc(int size, double value)
    {
        var bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[size * size * 4];
        double radius = size / 2.0;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double dx = x + 0.5 - radius, dy = y + 0.5 - radius, distance = Math.Sqrt(dx * dx + dy * dy);
                double edge = Math.Clamp(radius - distance, 0, 1);
                if (edge <= 0)
                {
                    continue;
                }

                double hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
                Color c = FromHsv(hue, Math.Min(1, distance / radius), value);
                int at = (y * size + x) * 4;
                pixels[at] = (byte)(c.B * edge);
                pixels[at + 1] = (byte)(c.G * edge);
                pixels[at + 2] = (byte)(c.R * edge);
                pixels[at + 3] = (byte)(255 * edge);
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    public static Color FromHsv(double hue, double saturation, double value)
    {
        double chroma = value * saturation, x = chroma * (1 - Math.Abs(hue / 60 % 2 - 1)), m = value - chroma;
        int sector = (int)(hue / 60) % 6;
        (double r, double g, double b) = sector switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), delta = max - Math.Min(r, Math.Min(g, b));
        double hue = delta == 0 ? 0 : max == r ? 60 * ((g - b) / delta % 6) : max == g ? 60 * ((b - r) / delta + 2) : 60 * ((r - g) / delta + 4);
        return ((hue + 360) % 360, max == 0 ? 0 : delta / max, max);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawImage(_disc, new Rect(0, 0, Diameter, Diameter));
        double radius = Diameter / 2, angle = _hue * Math.PI / 180;
        var spot = new Point(radius + Math.Cos(angle) * _saturation * radius, radius + Math.Sin(angle) * _saturation * radius);
        dc.DrawEllipse(new SolidColorBrush(Current), new Pen(Brushes.White, 2.5), spot, 8, 8);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0, 0, 0)), 1), spot, 10.2, 10.2);

        var bar = new Rect(0, Diameter + Gap, Diameter, BarHeight);
        var ramp = new LinearGradientBrush(Colors.Black, FromHsv(_hue, _saturation, 1), 0);
        dc.DrawRoundedRectangle(ramp, new Pen(new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), 1), bar, 9, 9);
        var thumb = new Point(9 + _value * (Diameter - 18), bar.Y + BarHeight / 2);
        dc.DrawEllipse(new SolidColorBrush(Current), new Pen(Brushes.White, 2.5), thumb, 8, 8);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Point at = e.GetPosition(this);
        _dragging = at.Y < Diameter + Gap / 2 ? 1 : 2;
        CaptureMouse();
        Drag(at);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging != 0)
        {
            Drag(e.GetPosition(this));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = 0;
        ReleaseMouseCapture();
    }

    private void Drag(Point at)
    {
        if (_dragging == 1)
        {
            double radius = Diameter / 2, dx = at.X - radius, dy = at.Y - radius;
            _hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
            _saturation = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius);
        }
        else
        {
            _value = Math.Clamp((at.X - 9) / (Diameter - 18), 0, 1);
            _disc = Disc((int)Diameter, _value);
        }

        InvalidateVisual();
        Changed?.Invoke(Current);
    }
}
