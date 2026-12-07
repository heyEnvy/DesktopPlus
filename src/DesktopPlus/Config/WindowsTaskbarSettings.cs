using ManagedShell.AppBar;
using Microsoft.Win32;

namespace DesktopPlus.Config;

internal sealed record WindowsTaskbarSettings(byte[]? StuckRects, bool? AutoHideBeforeDesktopPlus, IReadOnlyDictionary<string, int> Values)
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    private static readonly Dictionary<string, (string Key, int Default)> Known = new()
    {
        ["TaskbarAl"] = (Advanced, 1),
        ["TaskbarGlomLevel"] = (Advanced, 0),
        ["MMTaskbarEnabled"] = (Advanced, 0),
        ["MMTaskbarMode"] = (Advanced, 0),
        ["ShowTaskViewButton"] = (Advanced, 1),
        ["ShowCopilotButton"] = (Advanced, 0),
        ["TaskbarSd"] = (Advanced, 1),
        ["TaskbarBadges"] = (Advanced, 1),
        ["TaskbarFlashing"] = (Advanced, 1),
        ["ShowSecondsInSystemClock"] = (Advanced, 0),
        ["TaskbarEndTask"] = (Advanced + @"\TaskbarDeveloperSettings", 0),
        ["SearchboxTaskbarMode"] = (@"Software\Microsoft\Windows\CurrentVersion\Search", 1),
    };

    public static WindowsTaskbarSettings Read(bool? autoHideBeforeDesktopPlus)
    {
        var values = new Dictionary<string, int>();
        foreach (var (name, (key, fallback)) in Known)
        {
            using RegistryKey? reg = Registry.CurrentUser.OpenSubKey(key);
            values[name] = reg?.GetValue(name) is int value ? value : fallback;
        }

        using RegistryKey? stuck = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3");
        return new WindowsTaskbarSettings(stuck?.GetValue("Settings") as byte[], autoHideBeforeDesktopPlus, values);
    }

    public void ApplyTo(Settings s)
    {
        if (StuckRects is { Length: > 12 })
        {
            if (StuckRects[12] <= (byte)AppBarEdge.Bottom)
            {
                s.Edge = (AppBarEdge)StuckRects[12];
            }

            s.AutoHide = AutoHideBeforeDesktopPlus ?? (StuckRects[8] & 0x01) != 0;
        }
        else if (AutoHideBeforeDesktopPlus is bool autoHide)
        {
            s.AutoHide = autoHide;
        }

        s.Alignment = Values["TaskbarAl"] == 0 ? TaskAlignment.Left : TaskAlignment.Center;

        int glom = Values["TaskbarGlomLevel"];
        s.Combine = glom switch { 1 => CombineMode.WhenFull, 2 => CombineMode.Never, _ => CombineMode.Always };
        s.ShowLabels = glom != 0;

        s.ShowOnAllMonitors = Values["MMTaskbarEnabled"] != 0;
        s.MultiMonitorTasks = Values["MMTaskbarMode"] switch
        {
            1 => MultiMonitorTasks.PrimaryAndWhereWindowIs,
            2 => MultiMonitorTasks.BarWhereWindowIs,
            _ => MultiMonitorTasks.AllBars,
        };

        s.ShowTaskView = Values["ShowTaskViewButton"] != 0;
        s.ShowSearch = Values["SearchboxTaskbarMode"] != 0;
        s.ShowCopilot = Values["ShowCopilotButton"] != 0;
        s.ShowDesktopButton = Values["TaskbarSd"] != 0;
        s.ShowBadges = Values["TaskbarBadges"] != 0;
        s.ShowFlashing = Values["TaskbarFlashing"] != 0;
        s.ShowSeconds = Values["ShowSecondsInSystemClock"] != 0;
        s.ShowEndTask = Values["TaskbarEndTask"] != 0;
    }
}
