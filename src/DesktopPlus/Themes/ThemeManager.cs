using System.Windows;
using System.Windows.Markup;

namespace DesktopPlus.Themes;

internal static class ThemeManager
{
    public const string BuiltIn = "Black";

    private static readonly Uri ControlsUri = Pack("Controls");

    private static readonly Dictionary<string, Uri> Shipped = new(StringComparer.OrdinalIgnoreCase)
    {
        [BuiltIn] = Pack("Black"),
        ["Liquid Glass"] = Pack("LiquidGlass"),
        ["Prism Glass"] = Pack("PrismGlass"),
        ["MacDock"] = Pack("Dock"),
        ["Blur"] = Pack("Blur"),
        ["Acrylic"] = Pack("Acrylic"),
        ["Clear"] = Pack("Clear"),
        ["Bubbles"] = Pack("Bubbles"),
        ["Floating"] = Pack("Floating"),
        ["Windows XP"] = Pack("WindowsXP"),
        ["Windows Vista"] = Pack("WindowsVista"),
        ["Windows 7"] = Pack("Windows7"),
        ["Comics"] = Pack("Comics"),
    };

    public static IReadOnlyList<string> Available() =>
        Shipped.Keys
            .Concat(Directory.EnumerateFiles(AppPaths.UserThemesDir, "*.xaml").Select(Path.GetFileNameWithoutExtension).OfType<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static void Apply(string name)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        if (merged.Count == 0)
        {
            merged.Add(new ResourceDictionary { Source = ControlsUri });
        }

        while (merged.Count > 1)
        {
            merged.RemoveAt(merged.Count - 1);
        }

        foreach (ResourceDictionary dictionary in Load(name))
        {
            merged.Add(dictionary);
        }
    }

    public static ResourceDictionary ForWindow(string name)
    {
        var window = new ResourceDictionary();
        foreach (ResourceDictionary dictionary in Load(name))
        {
            foreach (string key in AccentColor.Keys)
            {
                dictionary.Remove(key);
            }

            window.MergedDictionaries.Add(dictionary);
        }

        return window;
    }

    private static List<ResourceDictionary> Load(string name)
    {
        var list = new List<ResourceDictionary> { new() { Source = Shipped[BuiltIn] } };
        if (Shipped.TryGetValue(name, out Uri? shipped))
        {
            if (!string.Equals(name, BuiltIn, StringComparison.OrdinalIgnoreCase))
            {
                list.Add(new ResourceDictionary { Source = shipped });
            }

            return list;
        }

        string file = Path.Combine(AppPaths.UserThemesDir, name + ".xaml");
        try
        {
            using FileStream stream = File.OpenRead(file);
            list.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        catch (Exception ex)
        {
            Log.Error($"Theme '{name}' failed to load", ex);
        }

        return list;
    }

    public static void PinDark(FrameworkElement element)
    {
        var dark = new ResourceDictionary { Source = Shipped[BuiltIn] };
        var pinned = new ResourceDictionary();
        foreach (string key in (string[])["Foreground", "SubtleForeground", "PopupBackground", "PopupBorderBrush", "PopupItemHover", "SearchBoxBackground", "BarFont", "BarFontSize", "GlyphSize", "ButtonRestBackground", "ButtonBorderBrush", "ButtonBorderThickness", "ButtonHoverBackground", "ButtonPressedBackground"])
        {
            pinned[key] = dark[key];
        }

        element.Resources.MergedDictionaries.Add(pinned);
    }

    public static IEnumerable<string> ShippedNames => Shipped.Keys;

    public static Uri PackOf(string name) => Shipped[name];

    public static string? NameOfPack(string uri) => Shipped.FirstOrDefault(p => p.Value.OriginalString.Equals(uri, StringComparison.OrdinalIgnoreCase)).Key;

    private static Uri Pack(string file) => new($"pack://application:,,,/DesktopPlus;component/Themes/{file}.xaml");

    public static T Get<T>(string key, T fallback) => Application.Current.TryFindResource(key) is T value ? value : fallback;
}
