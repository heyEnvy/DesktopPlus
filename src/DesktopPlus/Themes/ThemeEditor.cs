using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Markup;

namespace DesktopPlus.Themes;

internal enum ThemeValue { Brush, Color, Corner, Gap, Number, Material }

internal sealed record ThemeField(string Key, string Label, ThemeValue Kind, double Max = 0);

internal static partial class ThemeEditor
{
    public static readonly ThemeField[] Fields =
    [
        new("BarMaterial", "Material", ThemeValue.Material),
        new("BarBackground", "Bar color", ThemeValue.Brush),
        new("Foreground", "Text", ThemeValue.Brush),
        new("SubtleForeground", "Dim text", ThemeValue.Brush),
        new("ButtonHoverBackground", "Hovered button", ThemeValue.Brush),
        new("ButtonActiveBackground", "Open app button", ThemeValue.Brush),
        new("PopupBackground", "Menus and popups", ThemeValue.Brush),
        new("BarCornerRadius", "Bar corners", ThemeValue.Corner, 40),
        new("ButtonCornerRadius", "Button corners", ThemeValue.Corner, 24),
        new("BarMargin", "Gap from the screen edge", ThemeValue.Gap, 24),
        new("GlassTint", "Glass tint", ThemeValue.Color),
        new("GlassFrost", "Glass blur", ThemeValue.Number, 30),
        new("GlassRefraction", "Glass edge bend", ThemeValue.Number, 40),
    ];

    public static event Action? Previewed;

    public static event Action? Reverted;

    public static void Start(string baseName)
    {
        ThemeManager.Apply(baseName);
        Previewed?.Invoke();
    }

    public static void Revert() => Reverted?.Invoke();

    public static IEnumerable<string> Bases => ThemeManager.ShippedNames;

    public static object? Read(string key) => Application.Current.TryFindResource(key) switch
    {
        SolidColorBrush brush => brush.Color,
        CornerRadius corner => corner.TopLeft,
        Thickness gap => gap.Top,
        var other => other,
    };

    public static void Preview(ThemeField field, object value)
    {
        if (Application.Current.Resources.MergedDictionaries.LastOrDefault() is not { } theme)
        {
            return;
        }

        theme[field.Key] = Resource(field, value);
        Previewed?.Invoke();
    }

    public static (string Base, Dictionary<string, object> Values)? Open(string theme)
    {
        if (ThemeManager.ShippedNames.Contains(theme, StringComparer.OrdinalIgnoreCase))
        {
            return (theme, new());
        }

        string file = Path.Combine(AppPaths.UserThemesDir, theme + ".xaml");
        if (!File.Exists(file) || BaseOf(File.ReadAllText(file)) is not { } baseName)
        {
            return null;
        }

        try
        {
            using FileStream stream = File.OpenRead(file);
            var saved = (ResourceDictionary)XamlReader.Load(stream);
            var values = new Dictionary<string, object>();
            foreach (ThemeField field in Fields)
            {
                if (saved.Contains(field.Key))
                {
                    values[field.Key] = saved[field.Key] switch
                    {
                        SolidColorBrush b => b.Color,
                        CornerRadius c => c.TopLeft,
                        Thickness t => t.Top,
                        var v => v,
                    };
                }
            }

            return (baseName, values);
        }
        catch (Exception ex) when (ex is IOException or XamlParseException)
        {
            Log.Error($"Theme '{theme}' can't be edited", ex);
            return null;
        }
    }

    public static string? BaseOf(string xaml) =>
        BaseSource().Match(xaml) is { Success: true } m ? ThemeManager.NameOfPack(m.Groups[1].Value) : null;

    public static string Write(string baseName, IReadOnlyDictionary<string, object> values)
    {
        var xaml = new StringBuilder();
        xaml.AppendLine("<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"");
        xaml.AppendLine("                    xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"");
        xaml.AppendLine("                    xmlns:sys=\"clr-namespace:System;assembly=System.Runtime\">");
        xaml.AppendLine("    <ResourceDictionary.MergedDictionaries>");
        xaml.AppendLine($"        <ResourceDictionary Source=\"{ThemeManager.PackOf(baseName)}\" />");
        xaml.AppendLine("    </ResourceDictionary.MergedDictionaries>");
        foreach (ThemeField field in Fields)
        {
            if (values.TryGetValue(field.Key, out object? value))
            {
                xaml.AppendLine("    " + Element(field, value));
            }
        }

        xaml.AppendLine("</ResourceDictionary>");
        return xaml.ToString();
    }

    public static string Save(string name, string baseName, IReadOnlyDictionary<string, object> values)
    {
        string clean = string.Concat(name.Trim().Where(c => !Path.GetInvalidFileNameChars().Contains(c)));
        if (clean.Length == 0 || ThemeManager.ShippedNames.Contains(clean, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Pick a name that isn't one of the built-in themes.");
        }

        File.WriteAllText(Path.Combine(AppPaths.UserThemesDir, clean + ".xaml"), Write(baseName, values));
        return clean;
    }

    private static object Resource(ThemeField field, object value) => field.Kind switch
    {
        ThemeValue.Brush => Frozen(new SolidColorBrush((Color)value)),
        ThemeValue.Corner => new CornerRadius((double)value),
        ThemeValue.Gap => new Thickness((double)value * 2, (double)value, (double)value * 2, (double)value),
        _ => value,
    };

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static string Element(ThemeField field, object value)
    {
        string key = $"x:Key=\"{field.Key}\"";
        string Num(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);
        return field.Kind switch
        {
            ThemeValue.Brush => $"<SolidColorBrush {key} Color=\"{(Color)value}\" />",
            ThemeValue.Color => $"<Color {key}>{(Color)value}</Color>",
            ThemeValue.Corner => $"<CornerRadius {key}>{Num((double)value)}</CornerRadius>",
            ThemeValue.Gap => $"<Thickness {key}>{Num((double)value * 2)},{Num((double)value)},{Num((double)value * 2)},{Num((double)value)}</Thickness>",
            ThemeValue.Number => $"<sys:Double {key}>{Num((double)value)}</sys:Double>",
            _ => $"<sys:String {key}>{SecurityElement.Escape(value.ToString())}</sys:String>",
        };
    }

    [GeneratedRegex("<ResourceDictionary Source=\"([^\"]+)\"")]
    private static partial Regex BaseSource();
}
