using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Threading;
using DesktopPlus.Config;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;

namespace DesktopPlus.Tasks;

public sealed class TaskListModel : IDisposable
{
    private readonly AppBarScreen _screen;
    private readonly Func<IntPtr, bool> _isKnownMonitor;
    private readonly ICollectionView _windows;
    private readonly Dictionary<string, TaskButtonModel> _models = new();
    private readonly Settings _settings = Settings.Instance;
    private List<TaskButtonModel> _ordered = new();
    private bool _rebuildQueued;
    private long _lastMove;
    private readonly List<string> _runOrder = new(); // session-only order of the unpinned (running) buttons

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

    public ObservableCollection<TaskButtonModel> Visible { get; } = new();

    public ObservableCollection<TaskButtonModel> Overflow { get; } = new();

    public IReadOnlyList<TaskButtonModel> All => _ordered;

    public int Capacity { get; private set; } = int.MaxValue;

    private double _available = double.MaxValue;
    private double _overflowLength;
    private double _widestButton;
    private Func<TaskButtonModel, double> _lengthOf = _ => 0;

    public void SetSpace(double available, Func<TaskButtonModel, double> lengthOf, double widestButton, double overflowLength)
    {
        available = Math.Max(0, available);
        if (Math.Abs(available - _available) < 0.5 && widestButton == _widestButton && overflowLength == _overflowLength)
        {
            return;
        }

        _available = available;
        _widestButton = widestButton;
        _lengthOf = lengthOf;
        _overflowLength = overflowLength;
        Capacity = Math.Max(1, (int)(available / widestButton));
        QueueRebuild();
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

    /// <summary>Moves a button to another button's place. Pinned buttons order the pins, running ones a session-only list; the two never mix.</summary>
    public bool Move(TaskButtonModel from, TaskButtonModel to)
    {
        // The layout lags a move; swapping again before it settles would undo it or cascade.
        if (from == to || from.IsPinned != to.IsPinned || Environment.TickCount64 - _lastMove < 200)
        {
            return false;
        }

        if (from.IsPinned)
        {
            int a = _settings.Pinned.IndexOf(from.PinPath!), b = _settings.Pinned.IndexOf(to.PinPath!);
            if (a < 0 || b < 0)
            {
                return false;
            }

            _settings.Pinned.Move(a, b);
        }
        else if (_runOrder.IndexOf(from.Key) is >= 0 and int i && _runOrder.IndexOf(to.Key) is >= 0 and int j)
        {
            _runOrder.RemoveAt(i);
            _runOrder.Insert(j, from.Key);
            QueueRebuild();
        }
        else
        {
            return false;
        }

        _lastMove = Environment.TickCount64;
        return true;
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

        _runOrder.RemoveAll(k => !_models.ContainsKey(k));
        var running = ordered.Where(m => !m.IsPinned).ToList();
        foreach (TaskButtonModel m in running.Where(m => !_runOrder.Contains(m.Key)))
        {
            _runOrder.Add(m.Key);
        }

        ordered = ordered.Where(m => m.IsPinned).Concat(running.OrderBy(m => _runOrder.IndexOf(m.Key))).ToList();
        _ordered = ordered;

        int visibleCount = CountThatFits(ordered);
        SyncList(Visible, ordered.Take(visibleCount).ToList());
        SyncList(Overflow, ordered.Skip(visibleCount).ToList());
    }

    private int CountThatFits(List<TaskButtonModel> ordered)
    {
        double used = 0;
        int count = 0;
        while (count < ordered.Count && used + _lengthOf(ordered[count]) <= _available)
        {
            used += _lengthOf(ordered[count++]);
        }

        while (count < ordered.Count && count > 0 && used + _overflowLength > _available)
        {
            used -= _lengthOf(ordered[--count]);
        }

        return count;
    }

    private static string KeyOf(TaskSlot<ApplicationWindow> slot)
    {
        string app = slot.PinPath != null ? "pin:" + slot.PinPath : "app:" + (slot.App.Aumid ?? slot.App.ExePath);
        return slot.Windows.Count == 1 ? app + "|" + slot.Windows[0].Handle : app;
    }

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
