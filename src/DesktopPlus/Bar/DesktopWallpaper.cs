using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopPlus.Bar;

internal enum WallpaperFit { Center, Tile, Stretch, Fit, Fill, Span }

internal sealed record WallpaperInfo(string Path, Color Background, WallpaperFit Fit, Int32Rect Monitor);

internal static class DesktopWallpaper
{
    public static WallpaperInfo? For(Int32Rect? screen)
    {
        try
        {
            var wallpaper = (IDesktopWallpaper)new DesktopWallpaperClass();
            try
            {
                wallpaper.GetBackgroundColor(out uint colorRef);
                wallpaper.GetPosition(out WallpaperFit fit);
                var background = Color.FromRgb((byte)colorRef, (byte)(colorRef >> 8), (byte)(colorRef >> 16));
                wallpaper.GetMonitorDevicePathCount(out uint count);
                for (uint i = 0; i < count; i++)
                {
                    if (wallpaper.GetMonitorDevicePathAt(i, out string? id) != 0 || id == null
                        || wallpaper.GetMonitorRECT(id, out Rect32 rect) != 0)
                    {
                        continue;
                    }

                    var monitor = new Int32Rect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
                    if (screen == null ? monitor.X == 0 && monitor.Y == 0 : monitor.Equals(screen.Value))
                    {
                        wallpaper.GetWallpaper(id, out string? path);
                        return new WallpaperInfo(path ?? "", background, fit, monitor);
                    }
                }

                return new WallpaperInfo("", background, fit, screen ?? default);
            }
            finally
            {
                Marshal.ReleaseComObject(wallpaper);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Error("Reading the desktop wallpaper failed", ex);
            return null;
        }
    }

    public static Rect Placement(WallpaperFit fit, Size image, Int32Rect monitor)
    {
        double sx = monitor.Width / image.Width, sy = monitor.Height / image.Height;
        double scale = fit switch
        {
            WallpaperFit.Fit => Math.Min(sx, sy),
            WallpaperFit.Center => 1,
            WallpaperFit.Stretch => double.NaN,
            _ => Math.Max(sx, sy),
        };
        if (double.IsNaN(scale))
        {
            return new Rect(monitor.X, monitor.Y, monitor.Width, monitor.Height);
        }

        double w = image.Width * scale, h = image.Height * scale;
        return new Rect(monitor.X + (monitor.Width - w) / 2, monitor.Y + (monitor.Height - h) / 2, w, h);
    }

    public static (BitmapSource Image, Rect Bounds)? Slice(WallpaperInfo info, Int32Rect area, int pad)
    {
        if (!File.Exists(info.Path))
        {
            return null;
        }

        try
        {
            Size natural;
            using (var stream = File.OpenRead(info.Path))
            {
                var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                natural = new Size(frame.PixelWidth, frame.PixelHeight);
            }

            Rect placed = Placement(info.Fit, natural, info.Monitor);
            var target = new Rect(area.X - pad, area.Y - pad, area.Width + 2 * pad, area.Height + 2 * pad);
            Rect shown = pad > 0 ? target : Rect.Intersect(target, placed);
            if (shown.IsEmpty || shown.Width < 1 || shown.Height < 1)
            {
                return null;
            }

            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(info.Path);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = Math.Max(1, (int)Math.Round(placed.Width));
            image.EndInit();

            double k = image.PixelWidth / placed.Width;
            var source = new Rect((shown.X - placed.X) * k, (shown.Y - placed.Y) * k, shown.Width * k, shown.Height * k);
            source.Intersect(new Rect(0, 0, image.PixelWidth, image.PixelHeight));
            if (source.IsEmpty || source.Width < 1 || source.Height < 1)
            {
                return null;
            }

            var crop = new Int32Rect((int)source.X, (int)source.Y, Math.Max(1, (int)source.Width), Math.Max(1, (int)source.Height));
            var pixels = new FormatConvertedBitmap(new CroppedBitmap(image, crop), PixelFormats.Pbgra32, null, 0);
            int stride = crop.Width * 4;
            var buffer = new byte[stride * crop.Height];
            pixels.CopyPixels(buffer, stride, 0);
            var slice = BitmapSource.Create(crop.Width, crop.Height, 96, 96, PixelFormats.Pbgra32, null, buffer, stride);
            slice.Freeze();
            return (slice, shown);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException)
        {
            Log.Error($"Wallpaper {info.Path} could not be loaded", ex);
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
    private class DesktopWallpaperClass;

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] out string? wallpaper);
        [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string? monitorId);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Rect32 rect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(WallpaperFit position);
        [PreserveSig] int GetPosition(out WallpaperFit position);
    }
}
