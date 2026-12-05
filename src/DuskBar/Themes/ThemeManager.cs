using System.Windows;
using System.Windows.Markup;

namespace DuskBar.Themes;

/// <summary>
/// Applies a theme by name. "Black" is built in and always loaded first, so a user theme
/// only has to define the keys it changes. User themes live in %AppData%\DuskBar\Themes.
/// </summary>
internal static class ThemeManager
{
    public const string BuiltIn = "Black";

    private static readonly Uri ControlsUri = Pack("Controls");

    // Shipped themes, each layered over Black.
    private static readonly Dictionary<string, Uri> Shipped = new(StringComparer.OrdinalIgnoreCase)
    {
        [BuiltIn] = Pack("Black"),
        ["Liquid Glass"] = Pack("LiquidGlass"),
        ["Dock"] = Pack("Dock"),
    };

    public static IReadOnlyList<string> Available() =>
        Shipped.Keys
            .Concat(Directory.EnumerateFiles(AppPaths.UserThemesDir, "*.xaml").Select(Path.GetFileNameWithoutExtension).OfType<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static void Apply(string name)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        merged.Clear();
        merged.Add(new ResourceDictionary { Source = ControlsUri });
        merged.Add(new ResourceDictionary { Source = Shipped[BuiltIn] });

        if (Shipped.TryGetValue(name, out Uri? shipped))
        {
            if (!string.Equals(name, BuiltIn, StringComparison.OrdinalIgnoreCase))
            {
                merged.Add(new ResourceDictionary { Source = shipped });
            }

            return;
        }

        string file = Path.Combine(AppPaths.UserThemesDir, name + ".xaml");
        try
        {
            using FileStream stream = File.OpenRead(file);
            merged.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        catch (Exception ex)
        {
            // A broken theme file falls back to Black instead of taking the bar down.
            Log.Error($"Theme '{name}' failed to load", ex);
        }
    }

    private static Uri Pack(string file) => new($"pack://application:,,,/DuskBar;component/Themes/{file}.xaml");

    public static T Get<T>(string key, T fallback) => Application.Current.TryFindResource(key) is T value ? value : fallback;
}
