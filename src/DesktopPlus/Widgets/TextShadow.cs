using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DesktopPlus.Config;

namespace DesktopPlus.Widgets;

/// <summary>
/// The widget text shadow, as implicit styles on every widget window. An effect forces text through a grayscale bitmap,
/// which turns small or gray text into mush, so only text that is big or bold gets one; icons always do.
/// </summary>
internal static class TextShadow
{
    private static readonly Dictionary<int, DropShadowEffect> Cache = [];

    public static void Install(ResourceDictionary resources)
    {
        var text = new Style(typeof(TextBlock));
        var binding = new MultiBinding { Converter = new TextConverter() };
        binding.Bindings.Add(new Binding(nameof(TextBlock.FontSize)) { RelativeSource = RelativeSource.Self });
        binding.Bindings.Add(new Binding(nameof(TextBlock.FontWeight)) { RelativeSource = RelativeSource.Self });
        binding.Bindings.Add(new Binding(nameof(Settings.WidgetTextShadow)) { Source = Settings.Instance });
        text.Setters.Add(new Setter(UIElement.EffectProperty, binding));
        resources[typeof(TextBlock)] = text;

        var icon = new Style(typeof(Image));
        icon.Setters.Add(new Setter(UIElement.EffectProperty, new Binding(nameof(Settings.WidgetTextShadow)) { Source = Settings.Instance, Converter = new IconConverter() }));
        resources[typeof(Image)] = icon;
    }

    // Thickness 0 is off; each step makes the shadow a little longer and wider.
    private static Effect? For(int thickness)
    {
        if (thickness <= 0)
        {
            return null;
        }

        if (!Cache.TryGetValue(thickness, out DropShadowEffect? effect))
        {
            effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 1 + thickness, ShadowDepth = 0.5 + thickness * 0.6, Opacity = 0.4 };
            effect.Freeze();
            Cache[thickness] = effect;
        }

        return effect;
    }

    private sealed class TextConverter : IMultiValueConverter
    {
        public object? Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values is [double size, FontWeight weight, int thickness] && (size >= 14 || (size >= 13 && weight >= FontWeights.SemiBold)))
            {
                return For(thickness);
            }

            return null;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    private sealed class IconConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object? parameter, CultureInfo culture) => For(value is int thickness ? thickness : 0);

        public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
