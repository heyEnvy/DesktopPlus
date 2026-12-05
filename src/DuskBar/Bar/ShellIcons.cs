using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;
using Shape = System.Windows.Shapes.Shape;
using DuskBar.Config;

namespace DuskBar.Bar;

internal static class ShellIcons
{
    private static readonly Geometry WindowsLogo = Frozen(Geometry.Parse("M0,0 H9.5 V9.5 H0 Z M10.5,0 H20 V9.5 H10.5 Z M0,10.5 H9.5 V20 H0 Z M10.5,10.5 H20 V20 H10.5 Z"));

    private static readonly Geometry Moon = Frozen(new CombinedGeometry(GeometryCombineMode.Exclude,
        new EllipseGeometry(new Point(10, 10), 9, 9), new EllipseGeometry(new Point(15, 6), 7.5, 7.5)));

    private static readonly Geometry Dots = Frozen(Grid3x3());

    private static readonly Geometry Orb = Frozen(new GeometryGroup
    {
        Children =
        {
            new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(new Point(10, 10), 9.5, 9.5), new EllipseGeometry(new Point(10, 10), 7.5, 7.5)),
            new EllipseGeometry(new Point(10, 10), 3.5, 3.5),
        },
    });

    private static readonly Geometry Sparkle = Frozen(Geometry.Parse(
        "M10,0 C10.8,6 14,9.2 20,10 C14,10.8 10.8,14 10,20 C9.2,14 6,10.8 0,10 C6,9.2 9.2,6 10,0 Z"));

    private static readonly Brush WindowsBlue = Frozen(new LinearGradientBrush(Color.FromRgb(0x3C, 0xCB, 0xFF), Color.FromRgb(0x00, 0x67, 0xC0), 45));

    public static Geometry Start(StartIcon icon) => icon switch
    {
        StartIcon.Moon => Moon,
        StartIcon.Dots => Dots,
        StartIcon.Orb => Orb,
        _ => WindowsLogo,
    };

    public static void StyleStart(Path path, StartIcon icon)
    {
        path.Data = Start(icon);
        if (icon == StartIcon.WindowsColor)
        {
            path.Fill = WindowsBlue;
        }
        else
        {
            path.SetResourceReference(Shape.FillProperty, "StartLogoBrush");
        }
    }

    public static Geometry SparkleGeometry => Sparkle;

    public static FrameworkElement Preview(object value)
    {
        var path = new Path();
        switch (value)
        {
            case StartIcon start:
                StyleStart(path, start);
                break;
            case SearchIcon.Sparkle:
                path.Data = Sparkle;
                path.SetResourceReference(Shape.FillProperty, "Foreground");
                break;
            case SearchIcon.SearchBox:
                var box = new Border { Width = 28, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1) };
                box.SetResourceReference(Border.BorderBrushProperty, "SubtleForeground");
                return box;
            default:
                var glyph = new TextBlock { Text = "", FontSize = 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                glyph.SetResourceReference(TextBlock.FontFamilyProperty, "GlyphFont");
                return glyph;
        }

        return new Viewbox { Width = 14, Height = 14, Child = new Grid { Width = 20, Height = 20, Children = { path } } };
    }

    private static Geometry Grid3x3()
    {
        var group = new GeometryGroup();
        foreach (double y in (double[])[2.5, 10, 17.5])
        {
            foreach (double x in (double[])[2.5, 10, 17.5])
            {
                group.Children.Add(new EllipseGeometry(new Point(x, y), 2.4, 2.4));
            }
        }

        return group;
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
