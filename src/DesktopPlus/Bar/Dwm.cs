using System.Windows;
using System.Windows.Interop;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Bar;

internal static class Dwm
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWA_CAPTION_COLOR = 35;

    public static void RoundCorners(IntPtr hwnd) => Set(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);

    public static void DarkTitleBar(Window window) => Set(new WindowInteropHelper(window).Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, 1);

    public static void CaptionColor(Window window, System.Windows.Media.Color color) =>
        Set(new WindowInteropHelper(window).Handle, DWMWA_CAPTION_COLOR, color.R | color.G << 8 | color.B << 16);

    private static void Set(IntPtr hwnd, int attribute, int value) =>
        DwmSetWindowAttribute(hwnd, (DWMWINDOWATTRIBUTE)attribute, ref value, sizeof(int));
}
