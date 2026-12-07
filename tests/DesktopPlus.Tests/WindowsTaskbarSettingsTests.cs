using DesktopPlus.Config;
using ManagedShell.AppBar;
using Xunit;

namespace DesktopPlus.Tests;

public class WindowsTaskbarSettingsTests
{
    private static Dictionary<string, int> Defaults() => new()
    {
        ["TaskbarAl"] = 1, ["TaskbarGlomLevel"] = 0, ["MMTaskbarEnabled"] = 0, ["MMTaskbarMode"] = 0,
        ["ShowTaskViewButton"] = 1, ["ShowCopilotButton"] = 0, ["TaskbarSd"] = 1, ["TaskbarBadges"] = 1,
        ["TaskbarFlashing"] = 1, ["ShowSecondsInSystemClock"] = 0, ["TaskbarEndTask"] = 0, ["SearchboxTaskbarMode"] = 1,
    };

    private static byte[] Stuck(byte edge, byte flags)
    {
        var bytes = new byte[48];
        bytes[8] = flags;
        bytes[12] = edge;
        return bytes;
    }

    [Fact]
    public void Top_bar_with_buttons_off_like_this_machine()
    {
        var values = Defaults();
        values["TaskbarGlomLevel"] = 1;
        values["MMTaskbarEnabled"] = 1;
        values["MMTaskbarMode"] = 2;
        values["ShowTaskViewButton"] = 0;
        values["TaskbarSd"] = 0;
        values["TaskbarBadges"] = 0;
        values["TaskbarFlashing"] = 0;
        values["SearchboxTaskbarMode"] = 0;
        var s = new Settings();

        new WindowsTaskbarSettings(Stuck(1, 2), null, values).ApplyTo(s);

        Assert.Equal(AppBarEdge.Top, s.Edge);
        Assert.False(s.AutoHide);
        Assert.Equal(TaskAlignment.Center, s.Alignment);
        Assert.Equal(CombineMode.WhenFull, s.Combine);
        Assert.True(s.ShowLabels);
        Assert.True(s.ShowOnAllMonitors);
        Assert.Equal(MultiMonitorTasks.BarWhereWindowIs, s.MultiMonitorTasks);
        Assert.False(s.ShowTaskView);
        Assert.False(s.ShowSearch);
        Assert.False(s.ShowDesktopButton);
        Assert.False(s.ShowBadges);
        Assert.False(s.ShowFlashing);
    }

    [Fact]
    public void Auto_hide_saved_before_DesktopPlus_wins_over_the_forced_state()
    {
        var s = new Settings();
        new WindowsTaskbarSettings(Stuck(3, 3), false, Defaults()).ApplyTo(s);

        Assert.Equal(AppBarEdge.Bottom, s.Edge);
        Assert.False(s.AutoHide);
    }

    [Fact]
    public void Windows_defaults_mean_combined_without_labels()
    {
        var s = new Settings { ShowLabels = true };
        new WindowsTaskbarSettings(null, null, Defaults()).ApplyTo(s);

        Assert.Equal(CombineMode.Always, s.Combine);
        Assert.False(s.ShowLabels);
        Assert.True(s.ShowSearch);
        Assert.True(s.ShowTaskView);
    }
}
