using DuskBar.Config;
using DuskBar.Tasks;

namespace DuskBar.Tests;

public class TaskGroupingTests
{
    private static readonly AppIdentity Edge = new("MSEdge", @"C:\edge\msedge.exe");
    private static readonly AppIdentity EdgeWebApp = new("MSEdge._crx_abc", @"C:\edge\msedge.exe");
    private static readonly AppIdentity Notepad = new(null, @"C:\Windows\notepad.exe");
    private static readonly AppIdentity Steam = new(null, @"C:\steam\steam.exe");

    private static IReadOnlyList<TaskSlot<string>> Build(
        (string, AppIdentity)[] pins, (string, AppIdentity)[] windows, CombineMode mode, int capacity = 100) =>
        TaskGrouping.Build(pins, windows, mode, capacity);

    [Fact]
    public void Pins_come_first_in_order_then_unpinned_apps_by_first_window()
    {
        var slots = Build(
            [("steam.lnk", Steam), ("edge.lnk", Edge)],
            [("notepad-1", Notepad), ("edge-1", Edge)],
            CombineMode.Always);

        Assert.Equal(new[] { "steam.lnk", "edge.lnk", null }, slots.Select(s => s.PinPath));
        Assert.Empty(slots[0].Windows);
        Assert.Equal(new[] { "edge-1" }, slots[1].Windows);
        Assert.Equal(new[] { "notepad-1" }, slots[2].Windows);
    }

    [Fact]
    public void Aumid_beats_shared_exe_so_web_apps_get_their_own_button()
    {
        var slots = Build([], [("edge-1", Edge), ("pwa-1", EdgeWebApp), ("edge-2", Edge)], CombineMode.Always);

        Assert.Equal(2, slots.Count);
        Assert.Equal(new[] { "edge-1", "edge-2" }, slots[0].Windows);
        Assert.Equal(new[] { "pwa-1" }, slots[1].Windows);
    }

    [Fact]
    public void Shortcut_without_aumid_matches_window_by_exe_path_case_insensitively()
    {
        var pin = new AppIdentity(null, @"c:\windows\NOTEPAD.EXE");
        var slots = Build([("notepad.lnk", pin)], [("n-1", Notepad)], CombineMode.Always);

        Assert.Single(slots);
        Assert.Equal(new[] { "n-1" }, slots[0].Windows);
    }

    [Fact]
    public void Never_gives_each_window_a_button_and_keeps_empty_pins()
    {
        var slots = Build(
            [("steam.lnk", Steam), ("edge.lnk", Edge)],
            [("edge-1", Edge), ("edge-2", Edge)],
            CombineMode.Never);

        Assert.Equal(3, slots.Count);
        Assert.Empty(slots[0].Windows);
        Assert.All(slots.Skip(1), s => Assert.Equal("edge.lnk", s.PinPath));
    }

    [Theory]
    [InlineData(3, 3)] // fits: one button per window
    [InlineData(2, 2)] // full: combined per app
    public void WhenFull_combines_only_when_buttons_exceed_capacity(int capacity, int expectedSlots)
    {
        var slots = Build([], [("e1", Edge), ("e2", Edge), ("n1", Notepad)], CombineMode.WhenFull, capacity);

        Assert.Equal(expectedSlots, slots.Count);
    }
}
