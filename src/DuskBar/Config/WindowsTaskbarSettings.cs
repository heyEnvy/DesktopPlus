using ManagedShell.AppBar;
using Microsoft.Win32;

namespace DuskBar.Config;

/// <summary>
/// The Windows taskbar's own settings, as raw registry values, and how they map onto DuskBar's.
/// Reading and mapping are split so the mapping can be tested with known values.
/// </summary>
internal sealed record WindowsTaskbarSettings(byte[]? StuckRects, bool? AutoHideBeforeDuskBar, IReadOnlyDictionary<string, int> Values)
{
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    // Registry value → Windows 11 default when the value is missing. Missing means "never changed".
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

    /// <summary>Reads the current Windows taskbar settings for this user.</summary>
    /// <param name="autoHideBeforeDuskBar">
    /// Auto-hide as it was before DuskBar hid the taskbar (DuskBar forces auto-hide while it runs,
    /// and Explorer may have saved that), or null when unknown.
    /// </param>
    public static WindowsTaskbarSettings Read(bool? autoHideBeforeDuskBar)
    {
        var values = new Dictionary<string, int>();
        foreach (var (name, (key, fallback)) in Known)
        {
            using RegistryKey? reg = Registry.CurrentUser.OpenSubKey(key);
            values[name] = reg?.GetValue(name) is int value ? value : fallback;
        }

        using RegistryKey? stuck = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3");
        return new WindowsTaskbarSettings(stuck?.GetValue("Settings") as byte[], autoHideBeforeDuskBar, values);
    }

    /// <summary>Copies every setting DuskBar shares with the Windows taskbar onto <paramref name="s"/>.</summary>
    public void ApplyTo(Settings s)
    {
        if (StuckRects is { Length: > 12 })
        {
            // Byte 12 is the edge, in the same order as ABE_LEFT..ABE_BOTTOM.
            if (StuckRects[12] <= (byte)AppBarEdge.Bottom)
            {
                s.Edge = (AppBarEdge)StuckRects[12];
            }

            s.AutoHide = AutoHideBeforeDuskBar ?? (StuckRects[8] & 0x01) != 0;
        }
        else if (AutoHideBeforeDuskBar is bool autoHide)
        {
            s.AutoHide = autoHide;
        }

        s.Alignment = Values["TaskbarAl"] == 0 ? TaskAlignment.Left : TaskAlignment.Center;

        // Windows 11 labels every button it doesn't combine.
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
