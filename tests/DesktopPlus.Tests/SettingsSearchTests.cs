using DesktopPlus.Launcher;

namespace DesktopPlus.Tests;

public class SettingsSearchTests
{
    private static readonly LauncherApp[] InstalledApps =
    [
        new("Discord", "discord", null, []),
        new("Steam", "steam", null, []),
        new("Sound Recorder", "recorder", null, []),
    ];

    private static string Top(string query) => Rank(query)[0].Name;

    private static IReadOnlyList<LauncherApp> Rank(string query) =>
        AppSearch.Rank(InstalledApps.Concat(SettingsCatalog.Pages), a => a.Name, a => a.Keywords, query);

    [Fact]
    public void Display_settings() => Assert.Equal("Display settings", Top("display settings"));

    [Fact]
    public void Taskbar_settings_lists_DesktopPlus_before_Windows()
    {
        var names = Rank("taskbar settings").Select(a => a.Name).ToList();
        Assert.Equal(["Taskbar settings (Desktop+)", "Taskbar settings (Windows 11)"], names.Take(2));
    }

    [Fact]
    public void Bluetooth() => Assert.Equal("Bluetooth & devices", Top("bluetooth"));

    [Fact]
    public void Sound_finds_the_settings_page_next_to_a_same_named_app() =>
        Assert.Contains("Sound settings", Rank("sound").Take(2).Select(a => a.Name));

    [Fact]
    public void Keywords_find_pages() => Assert.Equal("Background", Top("wallpaper"));

    [Fact]
    public void Exact_app_beats_settings() => Assert.Equal("Steam", Top("steam"));
}
