using DuskBar.Config;

namespace DuskBar.Tasks;

/// <summary>
/// Who an app is. Windows groups taskbar buttons by AppUserModelID first, then by executable;
/// this mirrors that so a pinned shortcut and its running windows land on the same button.
/// </summary>
public sealed record AppIdentity(string? Aumid, string? ExePath)
{
    public bool Matches(AppIdentity other)
    {
        // Both declare an AUMID: it alone decides (Edge and an Edge web app share msedge.exe).
        if (!string.IsNullOrEmpty(Aumid) && !string.IsNullOrEmpty(other.Aumid))
        {
            return string.Equals(Aumid, other.Aumid, StringComparison.OrdinalIgnoreCase);
        }

        return !string.IsNullOrEmpty(ExePath) && string.Equals(ExePath, other.ExePath, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>One button on the bar: a pinned app, a running app, or (uncombined) a single window.</summary>
public sealed record TaskSlot<TWindow>(AppIdentity App, string? PinPath, IReadOnlyList<TWindow> Windows)
{
    public bool IsPinned => PinPath != null;
}

/// <summary>
/// Turns pins plus open windows into the ordered list of buttons, applying the combine mode.
/// Pure: no Win32, so it is unit tested directly.
/// </summary>
public static class TaskGrouping
{
    /// <param name="pins">Pinned apps in display order.</param>
    /// <param name="windows">Open windows in the order they first appeared.</param>
    /// <param name="capacity">How many uncombined buttons fit; only used by <see cref="CombineMode.WhenFull"/>.</param>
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
