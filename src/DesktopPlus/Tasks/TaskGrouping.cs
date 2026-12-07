using DesktopPlus.Config;

namespace DesktopPlus.Tasks;

public sealed record AppIdentity(string? Aumid, string? ExePath)
{
    public bool Matches(AppIdentity other)
    {
        if (!string.IsNullOrEmpty(Aumid) && !string.IsNullOrEmpty(other.Aumid))
        {
            return string.Equals(Aumid, other.Aumid, StringComparison.OrdinalIgnoreCase);
        }

        return !string.IsNullOrEmpty(ExePath) && string.Equals(ExePath, other.ExePath, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record TaskSlot<TWindow>(AppIdentity App, string? PinPath, IReadOnlyList<TWindow> Windows)
{
    public bool IsPinned => PinPath != null;
}

public static class TaskGrouping
{
    public static IReadOnlyList<TaskSlot<TWindow>> Build<TWindow>(
        IReadOnlyList<(string Path, AppIdentity App)> pins,
        IReadOnlyList<(TWindow Window, AppIdentity App)> windows,
        CombineMode mode,
        int capacity)
    {
        var groups = new List<(AppIdentity App, string? Pin, List<TWindow> Windows)>();

        foreach (var (path, app) in pins)
        {
            groups.Add((app, path, new List<TWindow>()));
        }

        foreach (var (window, app) in windows)
        {
            int index = groups.FindIndex(g => g.App.Matches(app));
            if (index >= 0)
            {
                groups[index].Windows.Add(window);
            }
            else
            {
                groups.Add((app, null, new List<TWindow> { window }));
            }
        }

        int uncombinedCount = groups.Sum(g => Math.Max(1, g.Windows.Count));
        bool combine = mode == CombineMode.Always || (mode == CombineMode.WhenFull && uncombinedCount > capacity);

        var slots = new List<TaskSlot<TWindow>>(combine ? groups.Count : uncombinedCount);
        foreach (var (app, pin, groupWindows) in groups)
        {
            if (combine || groupWindows.Count == 0)
            {
                slots.Add(new TaskSlot<TWindow>(app, pin, groupWindows));
            }
            else
            {
                slots.AddRange(groupWindows.Select(w => new TaskSlot<TWindow>(app, pin, new[] { w })));
            }
        }

        return slots;
    }
}
