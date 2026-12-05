using System.Windows;
using System.Windows.Interop;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Bar;

/// <summary>Windows 11 window chrome that ManagedShell's DWM enum doesn't cover.</summary>
internal static class Dwm
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    /// <summary>Rounded corners for an opaque window or popup.</summary>
    public static void RoundCorners(IntPtr hwnd) => Set(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND);

    /// <summary>Dark title bar, to match the dark themes.</summary>
    public static void DarkTitleBar(Window window) => Set(new WindowInteropHelper(window).Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, 1);

    private static void Set(IntPtr hwnd, int attribute, int value) =>
        DwmSetWindowAttribute(hwnd, (DWMWINDOWATTRIBUTE)attribute, ref value, sizeof(int));
}
