using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Threading;
using DuskBar.Config;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;

namespace DuskBar.Tasks;

/// <summary>
/// The buttons for one bar. Watches open windows, pins and settings, regroups through
/// <see cref="TaskGrouping"/>, and splits the result into what fits on the bar and the overflow.
/// Models are reused by key so buttons don't flicker or lose state on every change.
/// </summary>
public sealed class TaskListModel : IDisposable
{
    private readonly AppBarScreen _screen;
    private readonly Func<IntPtr, bool> _isKnownMonitor;
    private readonly ICollectionView _windows;
    private readonly Dictionary<string, TaskButtonModel> _models = new();
    private readonly Settings _settings = Settings.Instance;
    private List<TaskButtonModel> _ordered = new();
    private bool _rebuildQueued;
    private int _capacity = int.MaxValue;

    public TaskListModel(ShellManager shell, AppBarScreen screen, Func<IntPtr, bool> isKnownMonitor)
    {
        _screen = screen;
        _isKnownMonitor = isKnownMonitor;
        _windows = shell.Tasks.CreateGroupedWindowsCollection();
        _windows.Filter = o => o is ApplicationWindow w && ShowsWindow(w);
        _windows.CollectionChanged += Windows_CollectionChanged;
        _settings.PropertyChanged += Settings_PropertyChanged;
        _settings.Pinned.CollectionChanged += Pinned_CollectionChanged;
        Rebuild();
    }

    /// <summary>Buttons shown on the bar, in order.</summary>
    public ObservableCollection<TaskButtonModel> Visible { get; } = new();

    /// <summary>Buttons that didn't fit; shown from the overflow button.</summary>
    public ObservableCollection<TaskButtonModel> Overflow { get; } = new();

    /// <summary>All buttons in order, visible then overflow. Used by Win+number.</summary>
    public IReadOnlyList<TaskButtonModel> All => _ordered;

    /// <summary>How many buttons fit; set by the view when its size changes.</summary>
    public int Capacity
    {
        get => _capacity;
        set
        {
            value = Math.Max(1, value);
            if (_capacity != value)
            {
                _capacity = value;
                QueueRebuild();
            }
        }
    }

    public void Dispose()
    {
        _windows.CollectionChanged -= Windows_CollectionChanged;
        _windows.Filter = null;
        _settings.PropertyChanged -= Settings_PropertyChanged;
        _settings.Pinned.CollectionChanged -= Pinned_CollectionChanged;
        foreach (TaskButtonModel model in _models.Values)
        {
            model.Detach();
        }
    }

    private bool ShowsWindow(ApplicationWindow window)
    {
        if (!window.ShowInTaskbar)
        {
            return false;
        }

        if (!_settings.ShowOnAllMonitors || _settings.MultiMonitorTasks == MultiMonitorTasks.AllBars)
        {
            return true;
        }

        if (_screen.Primary && (_settings.MultiMonitorTasks == MultiMonitorTasks.PrimaryAndWhereWindowIs || !_isKnownMonitor(window.HMonitor)))
        {
            return true;
        }

        return window.HMonitor == _screen.HMonitor;
    }

    private void Windows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueRebuild();

    private void Pinned_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => QueueRebuild();

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.MultiMonitorTasks):
            case nameof(Settings.ShowOnAllMonitors):
                _windows.Refresh();
                QueueRebuild();
                break;
            case nameof(Settings.Combine):
                QueueRebuild();
                break;
        }
    }

    // Window events arrive in bursts (open = create + show + title); regroup once per burst.
    private void QueueRebuild()
    {
        if (_rebuildQueued)
        {
            return;
        }

        _rebuildQueued = true;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _rebuildQueued = false;
            Rebuild();
        });
    }

    private void Rebuild()
    {
        var pins = _settings.Pinned.Select(p => (p, Apps.IdentityOf(p))).ToList();
        var windows = _windows.Cast<ApplicationWindow>().Select(w => (w, Apps.IdentityOf(w))).ToList();
        var slots = TaskGrouping.Build(pins, windows, _settings.Combine, Capacity);

        var ordered = new List<TaskButtonModel>(slots.Count);
        var seen = new HashSet<string>();
        foreach (TaskSlot<ApplicationWindow> slot in slots)
        {
            string key = KeyOf(slot);
            while (!seen.Add(key))
            {
                key += "+";
            }

            if (!_models.TryGetValue(key, out TaskButtonModel? model))
            {
                model = new TaskButtonModel(key, slot.App, slot.PinPath);
                _models[key] = model;
            }

            model.SetPinPath(slot.PinPath);
            SyncList(model.Windows, slot.Windows);
            ordered.Add(model);
        }

        foreach (string gone in _models.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _models[gone].Detach();
            _models.Remove(gone);
        }

        _ordered = ordered;

        int visibleCount = ordered.Count <= Capacity ? ordered.Count : Math.Max(0, Capacity - 1);
        SyncList(Visible, ordered.Take(visibleCount).ToList());
        SyncList(Overflow, ordered.Skip(visibleCount).ToList());
    }

    // A single-window slot is keyed by its window, so splitting/merging groups reuses the right buttons.
    private static string KeyOf(TaskSlot<ApplicationWindow> slot)
    {
        string app = slot.PinPath != null ? "pin:" + slot.PinPath : "app:" + (slot.App.Aumid ?? slot.App.ExePath);
        return slot.Windows.Count == 1 ? app + "|" + slot.Windows[0].Handle : app;
    }

    /// <summary>Makes <paramref name="target"/> equal <paramref name="source"/> with minimal moves, so bound views animate only what changed.</summary>
    internal static void SyncList<T>(ObservableCollection<T> target, IReadOnlyList<T> source)
    {
        for (int i = target.Count - 1; i >= 0; i--)
        {
            if (!source.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (int i = 0; i < source.Count; i++)
        {
            int existing = target.IndexOf(source[i]);
            if (existing == -1)
            {
                target.Insert(i, source[i]);
            }
            else if (existing != i)
            {
                target.Move(existing, i);
            }
        }
    }
}
