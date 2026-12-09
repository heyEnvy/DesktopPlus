using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using Microsoft.Win32;

namespace DesktopPlus.Themes;

internal static class AccentColor
{
    public static readonly string[] Keys = ["AccentBrush", "ActiveIndicatorBrush"];
    private static int _version;

    public static void Start()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General or UserPreferenceCategory.Color)
            {
                Application.Current.Dispatcher.BeginInvoke(Apply);
            }
        };
        Settings.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Settings.AccentSource))
            {
                Apply();
            }
        };
        Apply();
    }

    public static async void Apply()
    {
        int version = ++_version;
        Color? color = Settings.Instance.AccentSource switch
        {
            AccentSource.Windows => WindowsAccent(),
            AccentSource.Wallpaper => await Task.Run(FromWallpaper) ?? WindowsAccent(),
            _ => null,
        };
        if (version != _version)
        {
            return;
        }

        Log.Info($"Accent from {Settings.Instance.AccentSource}: {color?.ToString() ?? "theme"}");
        var resources = Application.Current.Resources;
        foreach (string key in Keys)
        {
            if (color is Color c)
            {
                var brush = new SolidColorBrush(c);
                brush.Freeze();
                resources[key] = brush;
            }
            else
            {
                resources.Remove(key);
            }
        }

        ShareWithCompanions();
    }

    // The companion apps (SnapSet, unLocked) read this one line to wear the same accent color. They never need Desktop+ to be running.
    private static void ShareWithCompanions()
    {
        try
        {
            Color accent = Application.Current.TryFindResource("AccentBrush") is SolidColorBrush { Color: var c } ? c : Color.FromRgb(0x5C, 0xB8, 0xFF);
            File.WriteAllText(Path.Combine(AppPaths.DataDir, "accent.txt"), $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}");
        }
        catch (IOException ex)
        {
            Log.Error("Could not share the accent color", ex);
        }
    }

    private static Color? WindowsAccent()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null) is int abgr)
        {
            return Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16));
        }

        return null;
    }

    private static Color? FromWallpaper()
    {
        WallpaperInfo? info = DesktopWallpaper.For(null);
        if (info == null || !File.Exists(info.Path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(info.Path);
            image.DecodePixelWidth = 64;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.EndInit();
            var pixels = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var buffer = new byte[pixels.PixelWidth * pixels.PixelHeight * 4];
            pixels.CopyPixels(buffer, pixels.PixelWidth * 4, 0);
            return Pick(buffer);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException)
        {
            Log.Error("Accent from wallpaper failed", ex);
            return null;
        }
    }

    internal static Color? Pick(byte[] bgra) => Pick(bgra, 0.2) ?? Pick(bgra, 0.06);

    private static Color? Pick(byte[] bgra, double minSaturation)
    {
        const int bins = 24;
        var weight = new double[bins];
        var sum = new double[bins, 3];
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            var (h, s, v) = ToHsv(bgra[i + 2], bgra[i + 1], bgra[i]);
            if (s < minSaturation || v < 0.2)
            {
                continue;
            }

            int bin = (int)(h / 360 * bins) % bins;
            double w = s * v;
            weight[bin] += w;
            sum[bin, 0] += bgra[i + 2] * w;
            sum[bin, 1] += bgra[i + 1] * w;
            sum[bin, 2] += bgra[i] * w;
        }

        int best = Array.IndexOf(weight, weight.Max());
        if (weight[best] <= 0)
        {
            return null;
        }

        var (hue, sat, val) = ToHsv(sum[best, 0] / weight[best], sum[best, 1] / weight[best], sum[best, 2] / weight[best]);
        return FromHsv(hue, Math.Clamp(sat, 0.45, 0.85), Math.Clamp(val, 0.8, 0.95));
    }

    private static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        r /= 255; g /= 255; b /= 255;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return (h < 0 ? h + 360 : h, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d), 1 => (x, c, 0d), 2 => (0d, c, x), 3 => (0d, x, c), 4 => (x, 0d, c), _ => (c, 0d, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}
