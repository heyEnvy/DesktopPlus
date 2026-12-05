using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DuskBar.Config;
using DuskBar.Glass;
using DuskBar.Input;
using DuskBar.Tasks;
using DuskBar.Themes;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DuskBar.Bar;

/// <summary>One bar on one monitor. Layout and visibility follow settings live.</summary>
public partial class Taskbar : AppBarWindow
{
    private readonly BarManager _manager;
    private Popup? _overflowPopup;
    private readonly ScreenBackdrop _backdrop;
    private bool _usesBackdrop;
    private bool _gamePaused;

    // Debug aid: refract the screen just past the bar instead of under it, and stay visible in screenshots.
    private static readonly bool GlassDebug = Environment.GetEnvironmentVariable("DUSKBAR_GLASS_DEBUG") == "1";

    internal Taskbar(BarManager manager, ShellManager shell, AppBarScreen screen)
        : base(shell.AppBarManager, shell.ExplorerHelper, shell.FullScreenHelper, screen, Settings.Instance.Edge,
               Settings.Instance.AutoHide ? AppBarMode.AutoHide : AppBarMode.Normal, Thickness())
    {
        _manager = manager;
        InitializeComponent();

        AllowsTransparency = NeedsTransparency();
        Tasks = new TaskListModel(shell, screen, manager.IsKnownMonitor);
        TaskItems.ItemsSource = Tasks.Visible;
        Tasks.Overflow.CollectionChanged += (_, _) =>
            OverflowButton.Visibility = Tasks.Overflow.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        Tray.Attach(shell.NotificationArea, this);
        ShowDesktop.Attach(this);
        AutoHideElement = Surface;

        _backdrop = new ScreenBackdrop(() => !IsSlidAway());
        foreach (GlassPanel panel in (GlassPanel[])[SeeThrough, BarGlass, MainGlass, RightGlass])
        {
            panel.Backdrop = _backdrop;
            if (!panel.Plain)
            {
                panel.UseThemeKeys();
            }
        }

        Surface.IsVisibleChanged += (_, _) => UpdateCapture();
        SourceInitialized += (_, _) => ApplyMaterial();
        LocationChanged += (_, _) => UpdateBackdropArea();
        SizeChanged += (_, _) => UpdateBackdropArea();

        Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        Layout.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        RightZone.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        ShellButtons.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Orientation))
            {
                UpdateLayoutAndCapacity();
            }
        };

        // Right-click on Start opens the Windows power-user menu (Win+X), as on the Windows taskbar.
        StartButton.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            ShellHelper.ShowStartContextMenu();
        };

        TaskItems.MouseMove += (_, e) => Magnify(e.GetPosition(TaskItems));
        TaskItems.MouseLeave += (_, _) => Magnify(null);

        ApplyVisibility();
        ApplyMaterial();
        UpdateLayoutAndCapacity();
    }

    public TaskListModel Tasks { get; }

    public bool IsFullScreenActive { get; private set; }

    internal static bool NeedsTransparency() =>
        Settings.Instance.AutoHide || ThemeManager.Get("AllowsTransparency", false);

    private static double Thickness() => ThemeManager.Get("BarSize" + Settings.Instance.Size, 48.0);

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.Edge):
                PeekDuringAutoHide();
                AppBarEdge = Settings.Instance.Edge;
                BarGlass.OpenSides = OpenSides();
                SetThickness();
                break;
            case nameof(Settings.Size):
                PeekDuringAutoHide();
                SetThickness();
                break;
            case nameof(Settings.AutoHide):
                if (AllowsTransparency == NeedsTransparency())
                {
                    AppBarMode = Settings.Instance.AutoHide ? AppBarMode.AutoHide : AppBarMode.Normal;
                }

                break;
            case nameof(Settings.Alignment):
            case nameof(Settings.ShowLabels):
            case nameof(Settings.Combine):
                UpdateLayoutAndCapacity();
                break;
            default:
                ApplyVisibility();
                break;
        }
    }

    /// <summary>Re-reads theme sizes after a theme change.</summary>
    internal void OnThemeChanged()
    {
        ApplyMaterial();
        SetThickness();
    }

    /// <summary>
    /// Theme layout and material. "Dock" floats the zones as pills over a clear view of the screen;
    /// "Glass" turns the bar (or the pills) into liquid glass. Both read the live screen behind the bar.
    /// </summary>
    private void ApplyMaterial()
    {
        bool dock = ThemeManager.Get("BarLayout", "Full") == "Dock";
        bool glass = ThemeManager.Get("BarMaterial", "Solid") == "Glass";
        SeeThrough.Visibility = Show(dock);
        BarGlass.Visibility = Show(glass && !dock);
        MainGlass.Visibility = RightGlass.Visibility = Show(glass && dock);

        double pill = ThemeManager.Get("PillRadius", 0.0);
        MainPill.CornerRadius = RightPill.CornerRadius = new CornerRadius(pill);
        MainGlass.CornerRadius = RightGlass.CornerRadius = pill;
        BarGlass.CornerRadius = Root.CornerRadius.TopLeft;
        BarGlass.OpenSides = OpenSides();

        _usesBackdrop = dock || glass;
        UpdateBackdropArea();
        UpdateCapture();
        UpdateLayoutAndCapacity();
    }

    /// <summary>
    /// While any fullscreen app runs (on any monitor), every bar stops capturing and drops its
    /// capture exclusion, so nothing ticks during a game and anti-cheat sees an ordinary window.
    /// </summary>
    internal void PauseGlassForGame(bool paused)
    {
        _gamePaused = paused;
        UpdateCapture();
    }

    private void UpdateCapture()
    {
        bool active = _usesBackdrop && !_gamePaused;
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

        // Exclusion goes on before capture starts and off after it stops: the bar must never refract itself.
        if (!active)
        {
            _backdrop.Running = false;
        }

        if (hwnd != IntPtr.Zero)
        {
            ScreenBackdrop.ExcludeFromCapture(hwnd, active && !GlassDebug);
        }

        _backdrop.Running = active && Surface.IsVisible;
    }

    /// <summary>The bar's screen rectangle plus room for glass to bend in from around it.</summary>
    private void UpdateBackdropArea()
    {
        if (!_usesBackdrop)
        {
            return;
        }

        NativeMethods.Rect bar = WindowRect;
        var bounds = Screen.Bounds;
        int spill = (int)Math.Ceiling((ThemeManager.Get("GlassRefraction", 10.0) * 1.5 + ThemeManager.Get("GlassFrost", 1.0) + 4) * DpiScale);
        int left = Math.Max(bar.Left - spill, bounds.Left), top = Math.Max(bar.Top - spill, bounds.Top);
        int right = Math.Min(bar.Right + spill, bounds.Right), bottom = Math.Min(bar.Bottom + spill, bounds.Bottom);

        var offset = new Point();
        if (GlassDebug)
        {
            double shift = Orientation == Orientation.Horizontal ? bottom - top : right - left;
            offset = AppBarEdge switch
            {
                AppBarEdge.Top => new Point(0, shift),
                AppBarEdge.Bottom => new Point(0, -shift),
                AppBarEdge.Left => new Point(shift, 0),
                _ => new Point(-shift, 0),
            };
        }

        _backdrop.SetArea(new Int32Rect(left, top, right - left, bottom - top), offset);
    }

    // A full-width bar's glass only has an edge on the side facing the screen; the others run off-screen.
    private Thickness OpenSides() => AppBarEdge switch
    {
        AppBarEdge.Top => new Thickness(1, 1, 1, 0),
        AppBarEdge.Bottom => new Thickness(1, 0, 1, 1),
        AppBarEdge.Left => new Thickness(1, 1, 0, 1),
        _ => new Thickness(0, 1, 1, 1),
    };

    // Auto-hide slides the surface off-screen without hiding it.
    private bool IsSlidAway() =>
        Surface.RenderTransform is System.Windows.Media.TranslateTransform t && Math.Abs(t.X) + Math.Abs(t.Y) > 2;

    private void SetThickness()
    {
        DesiredHeight = DesiredWidth = Thickness();
        UpdatePosition();
        UpdateLayoutAndCapacity();
    }

    private void ApplyVisibility()
    {
        Settings s = Settings.Instance;
        StartButton.Visibility = Show(s.ShowStart);
        SearchButton.Visibility = Show(s.ShowSearch);
        TaskViewButton.Visibility = Show(s.ShowTaskView);
        WidgetsButton.Visibility = Show(s.ShowWidgets);
        CopilotButton.Visibility = Show(s.ShowCopilot);
        Tray.Visibility = Show(s.ShowTray);
        Language.Visibility = Show(s.ShowLanguage);
        Clock.Visibility = Show(s.ShowClock);
        ShowDesktop.Visibility = Show(s.ShowDesktopButton);
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateLayoutAndCapacity()
    {
        bool vertical = Orientation == Orientation.Vertical;
        bool centered = Settings.Instance.Alignment == TaskAlignment.Center;
        Orientation flow = vertical ? Orientation.Vertical : Orientation.Horizontal;

        RightZone.Orientation = MainZone.Orientation = ShellButtons.Orientation = flow;
        // Floating themes keep a gap between the pills and the bar's long edges.
        double gap = ThemeManager.Get("PillGap", 0.0);
        RightHost.HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        RightHost.VerticalAlignment = vertical ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        RightHost.Margin = vertical ? new Thickness(gap, 0, gap, 0) : new Thickness(0, gap, 0, gap);

        double reserved = vertical ? RightHost.ActualHeight : RightHost.ActualWidth;
        double lead = centered ? reserved : 0;
        if (vertical)
        {
            MainHost.HorizontalAlignment = HorizontalAlignment.Stretch;
            MainHost.VerticalAlignment = centered ? VerticalAlignment.Center : VerticalAlignment.Top;
            MainHost.Margin = new Thickness(gap, lead, gap, reserved);
        }
        else
        {
            MainHost.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            MainHost.VerticalAlignment = VerticalAlignment.Stretch;
            MainHost.Margin = new Thickness(lead, gap, reserved, gap);
        }

        double length = vertical ? Layout.ActualHeight : Layout.ActualWidth;
        double shell = vertical ? ShellButtons.ActualHeight : ShellButtons.ActualWidth;
        double available = length - lead - reserved - shell;
        double icon = ThemeManager.Get("ButtonWidth", 44.0) + (vertical ? 8 : 4);
        double labeled = ThemeManager.Get("LabeledButtonWidth", 168.0) + 4;
        bool labels = !vertical && Settings.Instance.ShowLabels;

        // Same rule as TaskButton: only running buttons carry a label.
        Tasks.SetSpace(available, b => labels && b.IsRunning ? labeled : icon, labels ? labeled : icon, icon);
    }

    /// <summary>Dock-style magnification: icons near the mouse grow, falling off over about two neighbors.</summary>
    private void Magnify(Point? mouse)
    {
        if (!Settings.Instance.MagnifyOnHover && mouse != null)
        {
            return;
        }

        bool vertical = Orientation == Orientation.Vertical;
        double icon = ThemeManager.Get("TaskIconSize", 24.0);
        double button = ThemeManager.Get("ButtonWidth", 44.0);
        double thickness = vertical ? Root.ActualWidth : Root.ActualHeight;
        double wanted = Settings.Instance.MagnifyStrength switch { MagnifyStrength.Subtle => 1.3, MagnifyStrength.Strong => 1.8, _ => 1.55 };

        // Never wider than a button (no overlap) or taller than the bar (the window would clip it).
        double max = Math.Max(1, Math.Min(wanted, Math.Min(button + 4, thickness - 4) / icon));
        double range = button * 2.5;

        for (int i = 0; i < TaskItems.Items.Count; i++)
        {
            if (TaskItems.ItemContainerGenerator.ContainerFromIndex(i) is not ContentPresenter presenter ||
                System.Windows.Media.VisualTreeHelper.GetChildrenCount(presenter) == 0 ||
                System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0) is not TaskButton taskButton)
            {
                continue;
            }

            double scale = 1;
            if (mouse is Point m)
            {
                Point center = presenter.TranslatePoint(new Point(presenter.ActualWidth / 2, presenter.ActualHeight / 2), TaskItems);
                double distance = Math.Abs(vertical ? m.Y - center.Y : m.X - center.X);
                double t = Math.Min(distance / range, 1);
                scale = 1 + (max - 1) * (Math.Cos(Math.PI * t) + 1) / 2;
            }

            taskButton.Magnify(scale, Root, animate: mouse == null);
        }
    }

    protected override void OnFullScreenEnter(FullScreenApp app)
    {
        base.OnFullScreenEnter(app);
        // Behind a game nothing should draw or tick.
        IsFullScreenActive = true;
        Surface.Visibility = Visibility.Hidden;
        _manager.OnFullScreenChanged();
    }

    protected override void OnFullScreenLeave()
    {
        IsFullScreenActive = false;
        Surface.Visibility = Visibility.Visible;
        base.OnFullScreenLeave();
        _manager.OnFullScreenChanged();
    }

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        base.WndProc(hwnd, msg, wParam, lParam, ref handled);

        if (msg == (int)NativeMethods.WM.SETTINGCHANGE && wParam == (IntPtr)NativeMethods.SPI.SETWORKAREA && Settings.Instance.ShowOnAllMonitors)
        {
            _manager.NotifyDisplayChange();
        }

        return IntPtr.Zero;
    }

    /// <summary>Where popups from the bar open: on the side away from the screen edge.</summary>
    internal static PlacementMode PopupPlacement => Settings.Instance.Edge switch
    {
        AppBarEdge.Top => PlacementMode.Bottom,
        AppBarEdge.Left => PlacementMode.Right,
        AppBarEdge.Right => PlacementMode.Left,
        _ => PlacementMode.Top,
    };

    protected override void SetScreenProperties(ScreenSetupReason reason)
    {
        if (reason == ScreenSetupReason.DpiChange)
        {
            UpdatePosition();
            return;
        }

        _manager.NotifyDisplayChange();
    }

    protected override void CustomClosing()
    {
        if (AllowClose)
        {
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            Tasks.Dispose();
            Tray.Detach();
            ShowDesktop.Detach();
            _backdrop.Dispose();
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => _manager.OpenStart(this);

    private void SearchButton_Click(object sender, RoutedEventArgs e) => ShellHelper.ShowStartSearchMenu();

    private void TaskViewButton_Click(object sender, RoutedEventArgs e) => ShellHelper.ShowWindowSwitcher();

    private void WidgetsButton_Click(object sender, RoutedEventArgs e) => ShellKeys.Send(ShellKeys.LWin, ShellKeys.W);

    private void CopilotButton_Click(object sender, RoutedEventArgs e) => Apps.Launch("ms-copilot:");

    private void OverflowButton_Click(object sender, RoutedEventArgs e)
    {
        if (_overflowPopup == null)
        {
            var items = new ItemsControl { ItemsSource = Tasks.Overflow, MaxWidth = 5 * 52 };
            items.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
            items.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(TaskButton)) };
            var panel = new Border { Child = items, Height = double.NaN };
            panel.SetResourceReference(StyleProperty, "PopupPanelStyle");
            _overflowPopup = new Popup
            {
                Child = panel,
                PlacementTarget = OverflowButton,
                AllowsTransparency = true,
                StaysOpen = false,
            };
        }

        _overflowPopup.Placement = PopupPlacement;
        _overflowPopup.IsOpen = !_overflowPopup.IsOpen;
    }

    private void TaskManager_Click(object sender, RoutedEventArgs e) => ShellHelper.StartTaskManager();

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsWindow.Open();

    private void Exit_Click(object sender, RoutedEventArgs e) => ((App)Application.Current).Quit();
}
