using System.Windows;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Input;
using DesktopPlus.Tasks;
using ManagedShell.Common.Helpers;

namespace DesktopPlus.Launcher;

/// <summary>Things Desktop+ can do, typed after ">" in search, so most of it works without the mouse.</summary>
internal static class Commands
{
    private sealed record Command(string Name, string Detail, string Glyph, Action Run, string Keywords = "");

    public const char Prefix = '>';

    public static IReadOnlyList<SearchHit> Search(string query)
    {
        string text = query.Trim();
        var hits = new List<SearchHit>();

        // "settings dock" opens Desktop+ settings already searching for "dock".
        string[] parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && parts[0].Equals("settings", StringComparison.OrdinalIgnoreCase))
        {
            string terms = parts[1].Trim();
            hits.Add(new SearchHit($"Desktop+ settings: “{terms}”", "Opens settings searching for it", "", () => SettingsWindow.Open(terms)));
        }

        string[] words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        hits.AddRange(All()
            .Where(c => words.All(w => $"{c.Name} {c.Keywords}".Contains(w, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => words.Length > 0 && c.Name.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .Select(c => new SearchHit(c.Name, c.Detail, c.Glyph, c.Run)));
        return hits;
    }

    private static IEnumerable<Command> All()
    {
        Settings s = Settings.Instance;

        yield return new("Desktop+ settings", "Type more after “settings” to search them", "", () => SettingsWindow.Open(), "options preferences");
        yield return new("Files", "Your file manager", "", Apps.OpenFileManager, "explorer arke folders");
        yield return new("Downloads", "Folder", "", () => Apps.OpenFolder(Apps.DownloadsFolder()), "folder");
        yield return new("Documents", "Folder", "", () => Apps.OpenFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)), "folder");
        yield return new("Desktop folder", "Folder", "", () => Apps.OpenFolder(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)), "folder");
        yield return new("Pictures", "Folder", "", () => Apps.OpenFolder(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)), "folder photos");
        yield return new("Show desktop", "Win+D", "", () => ShellKeys.Send(ShellKeys.LWin, 0x44), "minimize hide windows");
        yield return new("Task View", "Win+Tab", "", () => ShellKeys.Send(ShellKeys.LWin, 0x09), "windows desktops");

        yield return new("Play or pause", "Media", "", () => ShellKeys.Tap(0xB3), "music media resume");
        yield return new("Next track", "Media", "", () => ShellKeys.Tap(0xB0), "music media skip");
        yield return new("Previous track", "Media", "", () => ShellKeys.Tap(0xB1), "music media back");
        yield return new("Mute or unmute", "Sound", "", () => ShellKeys.Tap(0xAD), "volume sound audio");

        foreach (var (name, get, set) in Widgets(s))
        {
            bool on = get();
            yield return new($"{(on ? "Hide" : "Show")} {name} widget", on ? "Widget, on" : "Widget, off", "", () => set(!on), "widgets toggle");
        }

        yield return new(s.LockWidgets ? "Unlock widgets" : "Lock widgets", "Position and size", "", () => s.LockWidgets = !s.LockWidgets, "widgets move resize");
        yield return new(s.AutoHide ? "Stop hiding the taskbar" : "Auto-hide the taskbar", "Taskbar", "", () => s.AutoHide = !s.AutoHide, "taskbar autohide");
        yield return new(s.SecondBar ? "Hide the Dock" : "Show the Dock", "Dock", "", () => s.SecondBar = !s.SecondBar, "dock bar");

        foreach (string theme in Themes.ThemeManager.Available().Where(t => t != s.Theme))
        {
            yield return new($"Theme: {theme}", "Taskbar theme", "", () => s.Theme = theme, "look style");
        }

        foreach (Companion app in CompanionApps.All)
        {
            if (CompanionApps.IsRunning(app))
            {
                foreach (TrayEntry entry in app.Menu.Where(e => e.Display is not ("Start with Windows" or "Exit" or "Quit")))
                {
                    yield return new($"{app.Name}: {entry.Display}", app.Blurb, "", () => _ = CompanionApps.ChooseTrayItemAsync(app, entry));
                }
            }
            else if (CompanionApps.FindExe(app) is { } exe)
            {
                yield return new($"Start {app.Name}", app.Blurb, "", () => CompanionApps.Start(exe));
            }
        }

        yield return new("Lock", "Power", "", ShellHelper.Lock, "power screen away");
        yield return new("Sign out", "Power", "", ShellHelper.Logoff, "power log off logout");
        if (PowerHelper.CanSleep())
        {
            yield return new("Sleep", "Power", "", PowerHelper.Sleep, "power suspend");
        }

        yield return new("Restart", "Power", "", PowerHelper.Reboot, "power reboot");
        yield return new("Shut down", "Power", "", PowerHelper.Shutdown, "power off turn");
        yield return new("Quit Desktop+", "Puts the Windows taskbar back", "", () => ((App)Application.Current).Quit(), "exit close");
    }

    private static (string Name, Func<bool> Get, Action<bool> Set)[] Widgets(Settings s) =>
    [
        ("clock", () => s.ClockWidget, v => s.ClockWidget = v),
        ("system monitor", () => s.SystemWidget, v => s.SystemWidget = v),
        ("media", () => s.MediaWidget, v => s.MediaWidget = v),
        ("weather", () => s.WeatherWidget, v => s.WeatherWidget = v),
        ("calendar", () => s.CalendarWidget, v => s.CalendarWidget = v),
        ("notes", () => s.NotesWidget, v => s.NotesWidget = v),
        ("network", () => s.NetworkWidget, v => s.NetworkWidget = v),
        ("battery", () => s.BatteryWidget, v => s.BatteryWidget = v),
        ("storage", () => s.StorageWidget, v => s.StorageWidget = v),
        ("focus timer", () => s.PomodoroWidget, v => s.PomodoroWidget = v),
        ("quick launch", () => s.QuickLaunchWidget, v => s.QuickLaunchWidget = v),
        ("to-do", () => s.TodoWidget, v => s.TodoWidget = v),
        ("volume", () => s.VolumeWidget, v => s.VolumeWidget = v),
        ("gallery", () => s.GalleryWidget, v => s.GalleryWidget = v),
    ];
}
