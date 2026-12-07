using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Input;
using DesktopPlus.Launcher;
using DesktopPlus.Themes;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DesktopPlus.Bar;

internal sealed class BarManager : IDisposable
{
    private readonly ShellManager _shell;
    private readonly List<Taskbar> _bars = new();
    private readonly WinKeyHook _keys;
    private readonly StartLauncher _launcher = new();
    private SearchWindow? _search;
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
        _keys.WinAlone += () =>
        {
            if (Settings.Instance.WinKey == WinKeyAction.Search && PrimaryBar is Taskbar bar)
            {
                _search ??= new SearchWindow();
                _search.Toggle(bar);
            }
            else
            {
                OpenStart(PrimaryBar);
            }
        };
        _keys.WinNumber += OnWinNumber;
        Performance.Changed += ApplyPause;
        UpdateKeyHook();

        _explorerWatcher = new ExplorerRestartWatcher(OnExplorerRestarted);
        Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        _appliedTheme = Settings.Instance.Theme;
        _rules = new AppRules();
        _rules.Changed += ApplyRule;
        ApplyRule();
        ThemeEditor.Previewed += OnThemePreviewed;
        ThemeEditor.Reverted += ApplyTheme;
    }

    private void OnThemePreviewed()
    {
        ReopenIfTransparencyChanged();
        foreach (Taskbar bar in _bars)
        {
            bar.OnThemeChanged();
        }
    }

    private readonly AppRules _rules;
    private string _appliedTheme;

    private bool RuleHides => _rules.Active?.Action == AppRule.Hide;

    private string CurrentTheme => _rules.Active is { Action: var action } && action != AppRule.Hide && ThemeManager.Available().Contains(action)
        ? action
        : Settings.Instance.Theme;

    private void ApplyRule()
    {
        if (CurrentTheme != _appliedTheme)
        {
            ApplyTheme();
        }

        foreach (Taskbar bar in _bars)
        {
            bar.SetRuleHidden(RuleHides);
        }
    }

    private void ApplyTheme()
    {
        _appliedTheme = CurrentTheme;
        ThemeManager.Apply(_appliedTheme);
        ReopenIfTransparencyChanged();
        foreach (Taskbar bar in _bars)
        {
            bar.OnThemeChanged();
        }
    }

    private Taskbar? PrimaryBar => _bars.FirstOrDefault(b => b.Role == BarRole.Main && b.Screen.Primary) ?? _bars.FirstOrDefault(b => b.Role == BarRole.Main);

    public bool IsKnownMonitor(IntPtr hMonitor) => _screens.Any(s => s.HMonitor == hMonitor);

    public void Dispose()
    {
        Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        _rules.Dispose();
        ThemeEditor.Previewed -= OnThemePreviewed;
        ThemeEditor.Reverted -= ApplyTheme;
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

    public void OpenSearch(Taskbar from)
    {
        _search ??= new SearchWindow();
        _search.Toggle(from);
    }

    public void OnFullScreenChanged()
    {
        UpdateKeyHook();
        Performance.SetFullScreen(_bars.Any(b => b.IsFullScreenActive));
        ApplyPause();
    }

    private bool ShouldPause => _bars.Any(b => b.IsFullScreenActive) || Performance.Current == PerformanceMode.Extreme;

    private void ApplyPause()
    {
        foreach (Taskbar bar in _bars)
        {
            bar.PauseGlassForGame(ShouldPause);
        }
    }

    public void NotifyDisplayChange()
    {
        if (_displayCheckQueued)
        {
            return;
        }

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
            case nameof(Settings.SecondBar):
            case nameof(Settings.DockTheme):
            case nameof(Settings.DockReserve):
            case nameof(Settings.DockAutoHide):
                ReopenBars();
                break;
            case nameof(Settings.Theme):
                ApplyTheme();
                break;
            case nameof(Settings.AutoHide):
                ReopenIfTransparencyChanged();
                break;
            case nameof(Settings.WinKey):
            case nameof(Settings.WinNumberHotkeys):
            case nameof(Settings.StartAction):
                UpdateKeyHook();
                break;
        }
    }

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
        _keys.HandleWinAlone = s.WinKey == WinKeyAction.Search || (s.WinKey == WinKeyAction.Start && s.StartAction == StartAction.Launcher);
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
        Widgets.WidgetManager.Reattach();
        Wallpaper.LiveWallpaper.Reattach();
        try
        {
            ReopenBars();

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
            Add(new Taskbar(this, _shell, screen));
        }

        if (Settings.Instance.SecondBar)
        {
            Add(new Taskbar(this, _shell, AppBarScreen.FromPrimaryScreen(), BarRole.Second));
        }

        void Add(Taskbar bar)
        {
            bar.Show();
            bar.PauseGlassForGame(ShouldPause);
            if (_rules?.Active?.Action == AppRule.Hide)
            {
                bar.SetRuleHidden(true);
            }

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
        App.Shell.FullScreenHelper.NotifyScreensChanged();
        var current = AppBarScreen.FromAllScreens();
        return current.Count != _screens.Count || current.Where((s, i) =>
            s.Bounds != _screens[i].Bounds || s.DeviceName != _screens[i].DeviceName ||
            s.Primary != _screens[i].Primary || s.HMonitor != _screens[i].HMonitor).Any();
    }

    private sealed class ExplorerRestartWatcher : IDisposable
    {
        private static readonly int TaskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        private readonly HwndSource _window;

        public ExplorerRestartWatcher(Action onRestart)
        {
            _window = new HwndSource(new HwndSourceParameters("DesktopPlusExplorerWatcher") { Width = 0, Height = 0, WindowStyle = 0 });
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
