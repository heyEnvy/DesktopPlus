using System.Windows;
using System.Windows.Interop;
using DesktopPlus.Bar;
using DesktopPlus.Input;
using DesktopPlus.Tasks;
using ManagedShell.ShellFolders;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Launcher;

internal static class AppIndex
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private static ShellFolder? _folder;
    private static DateTime _indexedAt = DateTime.MinValue;

    public static IReadOnlyList<LauncherApp> Apps { get; private set; } = [];

    public static bool IsStale => DateTime.Now - _indexedAt > MaxAge;

    public static void Load()
    {
        try
        {
            _folder?.Dispose();
            _folder = new ShellFolder("shell:AppsFolder", IntPtr.Zero, false, false);
            Apps = _folder.Files
                .Where(f => !string.IsNullOrWhiteSpace(f.DisplayName))
                .Select(f => new LauncherApp(f.DisplayName, Tasks.Apps.AppsFolderPrefix + f.Path, f))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _indexedAt = DateTime.Now;
        }
        catch (Exception ex)
        {
            Log.Error("App index failed", ex);
        }
    }

    public static IReadOnlyList<LauncherApp> Search(string query) =>
        AppSearch.Rank(Apps.Concat(SettingsCatalog.Pages), a => a.Name, a => a.Keywords, query);

    public static void Launch(LauncherApp app, bool asAdmin)
    {
        if (app.LaunchPath == SettingsCatalog.DesktopPlusSettings)
        {
            SettingsWindow.Open();
            return;
        }

        Tasks.Apps.Launch(app.LaunchPath, asAdmin: asAdmin);
    }

    public static void BringToForeground(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (!SetForegroundWindow(hwnd))
        {
            ShellKeys.Tap(ShellKeys.MaskKey);
            SetForegroundWindow(hwnd);
        }

        window.Activate();
    }
}
