using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using DesktopPlus.Config;

namespace DesktopPlus.Widgets;

/// <summary>
/// The widget shadow: a soft black silhouette of the widget's content (its alpha only, so no second copy of the text) drawn behind it. An effect on the text itself would run the glyphs
/// through a low-quality bitmap and turn them blurry, so the real text stays effect-free and only the copy is blurred.
/// </summary>
internal static class TextShadow
{
    public static Rectangle Layer(FrameworkElement content)
    {
        var brush = new VisualBrush(content) { ViewboxUnits = BrushMappingMode.Absolute };
        var layer = new Rectangle { Fill = Brushes.Black, OpacityMask = brush, Opacity = 0.5, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        // Pin the copy to the content's layout box (the default is its drawn bounds, which move). The brush sees the content at its offset inside the card.
        content.SizeChanged += (_, e) =>
        {
            layer.Width = e.NewSize.Width;
            layer.Height = e.NewSize.Height;
            brush.Viewbox = new Rect(new Point(VisualTreeHelper.GetOffset(content).X, VisualTreeHelper.GetOffset(content).Y), e.NewSize);
        };

        void Apply()
        {
            Style(layer, Settings.Instance.WidgetTextShadow);
        }

        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Settings.WidgetTextShadow))
            {
                Apply();
            }
        }

        Apply();
        layer.Loaded += (_, _) => Settings.Instance.PropertyChanged += Changed;
        layer.Unloaded += (_, _) => Settings.Instance.PropertyChanged -= Changed;
        return layer;
    }

    // Thickness 0 is off; each step makes the shadow a little longer and wider.
    private static void Style(Rectangle layer, int thickness)
    {
        layer.Visibility = thickness <= 0 ? Visibility.Collapsed : Visibility.Visible;
        if (thickness <= 0)
        {
            return;
        }

        layer.Effect = new BlurEffect { Radius = 1 + thickness, RenderingBias = RenderingBias.Quality };
        layer.RenderTransform = new TranslateTransform(0, 0.5 + thickness * 0.6);
    }
}
