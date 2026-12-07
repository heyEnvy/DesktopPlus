using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopPlus.Bar;

internal static class CustomIcon
{
    public const string Filter = "Images (*.png;*.ico;*.jpg;*.jpeg;*.bmp)|*.png;*.ico;*.jpg;*.jpeg;*.bmp";
    private const int DecodeSize = 128;
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Load(string file)
    {
        if (file.Length == 0)
        {
            return null;
        }

        if (!Cache.TryGetValue(file, out ImageSource? image))
        {
            image = Decode(file);
            Cache[file] = image;
        }

        return image;
    }

    public static string? Import(string source, string name)
    {
        if (Decode(source) == null)
        {
            return null;
        }

        string target = Path.Combine(AppPaths.IconsDir, $"{name}-{DateTime.Now.Ticks}{Path.GetExtension(source).ToLowerInvariant()}");
        File.Copy(source, target, true);
        foreach (string old in Directory.EnumerateFiles(AppPaths.IconsDir, name + "-*").Where(f => !f.Equals(target, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
            }
        }

        return target;
    }

    private static ImageSource? Decode(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                Log.Info($"Custom icon missing: {file}");
                return null;
            }

            var uri = new Uri(file);
            BitmapSource image;
            if (file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
            {
                var decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                image = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
            }
            else
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = uri;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.DecodePixelWidth = DecodeSize;
                bitmap.EndInit();
                image = bitmap;
            }

            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Error($"Custom icon unreadable: {file}", ex);
            return null;
        }
    }
}
