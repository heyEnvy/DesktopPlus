using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DuskBar.Config;
using DuskBar.Input;
using DuskBar.Launcher;
using DuskBar.Themes;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DuskBar.Bar;

/// <summary>
/// Owns the bars: one per monitor (or primary only), reopened when displays, Explorer,
/// or settings that need a new window change. Also routes Start and Win-key input.
/// Display/Explorer-restart handling adapted from RetroBar (Apache-2.0), see NOTICE.
/// </summary>
internal sealed class BarManager : IDisposable
{
    private readonly ShellManager _shell;
    private readonly List<Taskbar> _bars = new();
    private readonly WinKeyHook _keys;
    private readonly StartLauncher _launcher = new();
    private readonly ExplorerRestartWatcher _explorerWatcher;
    private List<AppBarScreen> _screens = new();
    private bool _displayCheckQueued;
    private bool _transparency;

    public BarManager(ShellManager shell)
    {
        _shell = shell;
        _transparency = Taskbar.NeedsTransparency();
        OpenBars();

        _keys = new WinKeyHook(Application.Current.Dispatcher);
        _keys.WinAlone += () => OpenStart(PrimaryBar);
        _keys.WinNumber += OnWinNumber;
        UpdateKeyHook();

        _explorerWatcher = new ExplorerRestartWatcher(OnExplorerRestarted);
        Settings.Instance.PropertyChanged += Settings_PropertyChanged;
    }

    private Taskbar? PrimaryBar => _bars.FirstOrDefault(b => b.Screen.Primary) ?? _bars.FirstOrDefault();

    public bool IsKnownMonitor(IntPtr hMonitor) => _screens.Any(s => s.HMonitor == hMonitor);

    public void Dispose()
    {
        Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        _explorerWatcher.Dispose();
        _keys.Dispose();
        CloseBars();
    }

    public void OpenStart(Taskbar? from)
    {
        if (Settings.Instance.StartAction == StartAction.WindowsStart)
        {
            ShellHelper.ShowStartMenu();
        }
        else if (from != null)
        {
            _launcher.Toggle(from);
        }
    }

    /// <summary>Called by a bar when a fullscreen app appears or leaves its monitor.</summary>
    public void OnFullScreenChanged() => UpdateKeyHook();

    public void NotifyDisplayChange()
    {
        if (_displayCheckQueued)
        {
            return;
        }

        // Display changes arrive as a burst of messages; check once after they settle.
        _displayCheckQueued = true;
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _displayCheckQueued = false;
            if (DisplaysChanged())
            {
                ReopenBars();
            }
        });
    }

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.ShowOnAllMonitors):
                ReopenBars();
                break;
            case nameof(Settings.Theme):
                ThemeManager.Apply(Settings.Instance.Theme);
                ReopenIfTransparencyChanged();
                foreach (Taskbar bar in _bars)
                {
                    bar.OnThemeChanged();
                }

                break;
            case nameof(Settings.AutoHide):
                ReopenIfTransparencyChanged();
                break;
            case nameof(Settings.WinKeyOpensStart):
            case nameof(Settings.WinNumberHotkeys):
            case nameof(Settings.StartAction):
                UpdateKeyHook();
                break;
        }
    }

    // A window's transparency can't change after it opens.
    private void ReopenIfTransparencyChanged()
    {
        if (_transparency != Taskbar.NeedsTransparency())
        {
            _transparency = Taskbar.NeedsTransparency();
            ReopenBars();
        }
    }

    private void UpdateKeyHook()
    {
        Settings s = Settings.Instance;
        _keys.HandleWinAlone = s.WinKeyOpensStart && s.StartAction == StartAction.Launcher;
        _keys.HandleWinNumbers = s.WinNumberHotkeys;
        bool fullScreen = _bars.Any(b => b.IsFullScreenActive);
        _keys.SetActive(!fullScreen && (_keys.HandleWinAlone || _keys.HandleWinNumbers));
    }

    private void OnWinNumber(int index, bool shift)
    {
        var buttons = PrimaryBar?.Tasks.All;
        if (buttons != null && index < buttons.Count)
        {
            TaskButton.Invoke(buttons[index], shift);
        }
    }

    private void OnExplorerRestarted()
    {
        Log.Info("Explorer restarted");
        try
        {
            ReopenBars();
            // A fresh task list drops windows that belonged to the old Explorer.
            _shell.Tasks.Dispose();
            _shell.Tasks.Initialize(true);
        }
        catch (Exception ex)
        {
            Log.Error("Explorer restart handling", ex);
        }
    }

    private void ReopenBars()
    {
        CloseBars();
        OpenBars();
        UpdateKeyHook();
    }

    private void OpenBars()
    {
        _screens = AppBarScreen.FromAllScreens();
        IEnumerable<AppBarScreen> targets = Settings.Instance.ShowOnAllMonitors ? _screens : [AppBarScreen.FromPrimaryScreen()];
        foreach (AppBarScreen screen in targets)
        {
            var bar = new Taskbar(this, _shell, screen);
            bar.Show();
            _bars.Add(bar);
        }
    }

    private void CloseBars()
    {
        foreach (Taskbar bar in _bars)
        {
            bar.AllowClose = true;
            bar.Close();
        }

        _bars.Clear();
    }

    private bool DisplaysChanged()
    {
        ResetWinFormsScreenCache();
        var current = AppBarScreen.FromAllScreens();
        return current.Count != _screens.Count || current.Where((s, i) =>
            s.Bounds != _screens[i].Bounds || s.DeviceName != _screens[i].DeviceName ||
            s.Primary != _screens[i].Primary || s.HMonitor != _screens[i].HMonitor).Any();
    }

    // WinForms caches the screen list forever; clear it so new monitors are seen.
    private static void ResetWinFormsScreenCache()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var field = typeof(System.Windows.Forms.Screen).GetField("s_screens", flags) ?? typeof(System.Windows.Forms.Screen).GetField("screens", flags);
        field?.SetValue(null, null);
    }

    /// <summary>Listens for "TaskbarCreated", which Explorer broadcasts when it restarts.</summary>
    private sealed class ExplorerRestartWatcher : IDisposable
    {
        private static readonly int TaskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        private readonly HwndSource _window;

        public ExplorerRestartWatcher(Action onRestart)
        {
            _window = new HwndSource(new HwndSourceParameters("DuskBarExplorerWatcher") { Width = 0, Height = 0, WindowStyle = 0 });
            _window.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == TaskbarCreated)
                {
                    Application.Current.Dispatcher.BeginInvoke(onRestart);
                }

                return IntPtr.Zero;
            });
        }

        public void Dispose() => _window.Dispose();
    }
}
