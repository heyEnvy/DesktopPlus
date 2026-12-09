using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DesktopPlus.Glass;

/// <summary>Drives one <see cref="GlassPanel"/> inside a popup window from the theme's BarMaterial, like the taskbar does.</summary>
internal sealed class WindowGlass : IDisposable
{
    private const int Pad = 48;

    private readonly Window _window;
    private readonly GlassPanel _panel;
    private ScreenBackdrop? _backdrop;

    public WindowGlass(Window window, GlassPanel panel)
    {
        _window = window;
        _panel = panel;
    }

    public bool Active => _panel.Visibility == Visibility.Visible;

    /// <summary>Shows glass when <paramref name="enabled"/> and the theme uses a glass or wallpaper material. Returns whether it did.</summary>
    public bool Apply(double radius, bool enabled)
    {
        string material = _window.TryFindResource("BarMaterial") as string ?? "Solid";
        if (!enabled || material is not ("Glass" or "Wallpaper"))
        {
            _panel.Visibility = Visibility.Collapsed;
            Update(false);
            return false;
        }

        _panel.Visibility = Visibility.Visible;
        _panel.CornerRadius = radius;
        if (material == "Glass")
        {
            _panel.UseThemeKeys();
        }
        else
        {
            _panel.Model = "Lenso";
            _panel.Refraction = 0;
            _panel.Bezel = 0.001;
            _panel.ColorSplit = 0;
            _panel.Highlight = 0;
            _panel.Tone = 0;
            _panel.Clarity = 0;
            _panel.Tint = Colors.Transparent;
            _panel.Frost = Math.Clamp((_window.TryFindResource("WallpaperBlur") is double blur ? blur : 0) / 2, 0, 20);
        }

        _backdrop ??= new ScreenBackdrop(() => _window.IsVisible);
        _panel.Backdrop = _backdrop;
        return true;
    }

    /// <summary>
    /// Re-aims the capture at the window's current spot; stops it when <paramref name="running"/> is false.
    /// <paramref name="maxHeight"/> (physical pixels) limits the capture to the top of a big window whose glass is only a strip.
    /// </summary>
    public void Update(bool running, int maxHeight = int.MaxValue)
    {
        if (_backdrop == null)
        {
            return;
        }

        IntPtr hwnd = new WindowInteropHelper(_window).Handle;
        bool active = running && Active && hwnd != IntPtr.Zero;
        if (active && GetWindowRect(hwnd, out Rect32 r))
        {
            _backdrop.SetArea(new Int32Rect(r.Left - Pad, r.Top - Pad, r.Right - r.Left + 2 * Pad, Math.Min(r.Bottom - r.Top, maxHeight) + 2 * Pad));
        }

        _backdrop.Running = active;
    }

    public void Dispose() => _backdrop?.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);
}
