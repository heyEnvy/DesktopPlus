using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopPlus.Config;

namespace DesktopPlus.Tests;

public class DockItemsTests
{
    [Fact]
    public void Keeps_one_of_each_item_but_repeats_spacers_and_separators()
    {
        var clean = Settings.CleanDockItems([DockItem.Clock, DockItem.Spacer, DockItem.Clock, DockItem.Separator, DockItem.Spacer, DockItem.Separator, (DockItem)99]);
        Assert.Equal([DockItem.Clock, DockItem.Spacer, DockItem.Separator, DockItem.Spacer, DockItem.Separator], clean);
    }

    [Fact]
    public void Old_settings_with_removed_keys_still_load()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
        var settings = JsonSerializer.Deserialize<Settings>("""{"ShellPlace":"SecondBar","CornerPlace":"Taskbar","DockItems":["Media","Media","Clock"],"DockSize":5}""", options)!;
        Assert.Equal([DockItem.Media, DockItem.Clock], settings.DockItems);
        Assert.Equal(24, settings.DockSize);
    }
}
