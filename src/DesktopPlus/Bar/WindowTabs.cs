using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopPlus.Tasks;
using ManagedShell;
using ManagedShell.WindowsTasks;

namespace DesktopPlus.Bar;

public sealed class WindowTabs : StackPanel
{
    private readonly ShellManager _shell;
    private readonly HashSet<ApplicationWindow> _watched = new();
    private ICollectionView? _windows;
    private AppIdentity? _app;
    private bool _queued;
    private bool _vertical;

    public WindowTabs(ShellManager shell)
    {
        _shell = shell;
        Orientation = Orientation.Horizontal;
        Visibility = Visibility.Collapsed;
    }

    public event Action? Changed;

    public bool Active
    {
        get => _windows != null;
        set
        {
            if (value == Active)
            {
                return;
            }

            if (value)
            {
                _windows = _shell.Tasks.CreateGroupedWindowsCollection();
                _windows.Filter = o => o is ApplicationWindow { ShowInTaskbar: true };
                _windows.CollectionChanged += Windows_CollectionChanged;
                Watch();
            }
            else
            {
                Detach();
            }

            Rebuild();
        }
    }

    public bool Vertical
    {
        get => _vertical;
        set
        {
            if (_vertical != value)
            {
                _vertical = value;
                Orientation = value ? Orientation.Vertical : Orientation.Horizontal;
                Rebuild();
            }
        }
    }

    public void Detach()
    {
        if (_windows != null)
        {
            _windows.CollectionChanged -= Windows_CollectionChanged;
            _windows.Filter = null;
            _windows = null;
        }

        foreach (ApplicationWindow window in _watched)
        {
            window.PropertyChanged -= Window_PropertyChanged;
        }

        _watched.Clear();
    }

    private void Windows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Watch();
        Queue();
    }

    private void Watch()
    {
        var current = _windows?.Cast<ApplicationWindow>().ToHashSet() ?? [];
        foreach (ApplicationWindow gone in _watched.Except(current).ToList())
        {
            gone.PropertyChanged -= Window_PropertyChanged;
            _watched.Remove(gone);
        }

        foreach (ApplicationWindow added in current.Except(_watched).ToList())
        {
            added.PropertyChanged += Window_PropertyChanged;
            _watched.Add(added);
        }
    }

    private void Window_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ApplicationWindow.State) or nameof(ApplicationWindow.Title) or nameof(ApplicationWindow.Icon))
        {
            Queue();
        }
    }

    private void Queue()
    {
        if (_queued)
        {
            return;
        }

        _queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _queued = false;
            Rebuild();
        });
    }

    private void Rebuild()
    {
        if (_windows == null)
        {
            Children.Clear();
            Visibility = Visibility.Collapsed;
            Changed?.Invoke();
            return;
        }

        var windows = _windows.Cast<ApplicationWindow>().ToList();
        ApplicationWindow? active = windows.FirstOrDefault(w => w.State == ApplicationWindow.WindowState.Active);
        if (active != null)
        {
            _app = Apps.IdentityOf(active);
        }

        Children.Clear();
        if (_app != null)
        {
            foreach (ApplicationWindow window in windows.Where(w => Apps.IdentityOf(w).Matches(_app)))
            {
                Children.Add(Tab(window));
            }
        }

        Visibility = Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Changed?.Invoke();
    }

    private Button Tab(ApplicationWindow window)
    {
        var icon = new Image { Source = window.Icon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 10, 0) };
        content.Children.Add(icon);
        if (!_vertical)
        {
            var title = new TextBlock { Text = window.Title, MaxWidth = 160, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(StyleProperty, "BarTextStyle");
            content.Children.Add(title);
        }

        var tab = new Button { Content = content, ToolTip = window.Title };
        tab.SetResourceReference(StyleProperty, "BarButtonStyle");
        if (window.State == ApplicationWindow.WindowState.Active)
        {
            tab.SetResourceReference(BackgroundProperty, "ButtonActiveBackground");
        }

        tab.Click += (_, _) => window.BringToFront();
        return tab;
    }
}
