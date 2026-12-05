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

public partial class Taskbar : AppBarWindow
{
    private readonly BarManager _manager;
    private Popup? _overflowPopup;
    private readonly ScreenBackdrop _backdrop;
    private bool _usesBackdrop;
    private bool _gamePaused;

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
                ApplyVisibility();
                UpdateLayoutAndCapacity();
            }
        };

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

    internal void OnThemeChanged()
    {
        ApplyMaterial();
        SetThickness();
    }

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

    internal void PauseGlassForGame(bool paused)
    {
        _gamePaused = paused;
        UpdateCapture();
    }

    private void UpdateCapture()
    {
        bool active = _usesBackdrop && !_gamePaused;
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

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

    private Thickness OpenSides() => AppBarEdge switch
    {
        AppBarEdge.Top => new Thickness(1, 1, 1, 0),
        AppBarEdge.Bottom => new Thickness(1, 0, 1, 1),
        AppBarEdge.Left => new Thickness(1, 1, 0, 1),
        _ => new Thickness(0, 1, 1, 1),
    };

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

        ShellIcons.StyleStart(StartLogo, s.StartIcon);

        SearchIcon search = s.SearchIcon == SearchIcon.SearchBox && Orientation == Orientation.Vertical ? SearchIcon.Magnifier : s.SearchIcon;
        SearchGlyph.Visibility = Show(search == SearchIcon.Magnifier);
        SearchSparkle.Visibility = Show(search == SearchIcon.Sparkle);
        SearchPill.Visibility = Show(search == SearchIcon.SearchBox);
        SearchSparklePath.Data = ShellIcons.SparkleGeometry;
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateLayoutAndCapacity()
    {
        bool vertical = Orientation == Orientation.Vertical;
        bool centered = Settings.Instance.Alignment == TaskAlignment.Center;
        Orientation flow = vertical ? Orientation.Vertical : Orientation.Horizontal;

        RightZone.Orientation = MainZone.Orientation = ShellButtons.Orientation = flow;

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

        Tasks.SetSpace(available, b => labels && b.IsRunning ? labeled : icon, labels ? labeled : icon, icon);
    }

    private int _magnified = -1;

    private void Magnify(Point? mouse)
    {
        bool vertical = Orientation == Orientation.Vertical;
        var buttons = new List<(ContentPresenter Presenter, TaskButton Button)>();
        for (int i = 0; i < TaskItems.Items.Count; i++)
        {
            if (TaskItems.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter presenter &&
                System.Windows.Media.VisualTreeHelper.GetChildrenCount(presenter) > 0 &&
                System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0) is TaskButton taskButton)
            {
                buttons.Add((presenter, taskButton));
            }
        }

        int hovered = -1;
        if (mouse is Point m && Settings.Instance.MagnifyOnHover)
        {
            double best = double.MaxValue;
            for (int i = 0; i < buttons.Count; i++)
            {
                ContentPresenter p = buttons[i].Presenter;
                Point center = p.TranslatePoint(new Point(p.ActualWidth / 2, p.ActualHeight / 2), TaskItems);
                double distance = Math.Abs(vertical ? m.Y - center.Y : m.X - center.X);
                if (distance < best)
                {
                    best = distance;
                    hovered = i;
                }
            }
        }

        if (hovered == _magnified)
        {
            return;
        }

        _magnified = hovered;
        double icon = ThemeManager.Get("TaskIconSize", 24.0);
        double button = ThemeManager.Get("ButtonWidth", 44.0);
        double thickness = vertical ? Root.ActualWidth : Root.ActualHeight;

        double max = Math.Max(1, Math.Min(button + 4, thickness - 4) / icon);
        for (int i = 0; i < buttons.Count; i++)
        {
            buttons[i].Button.Magnify(Math.Min(max, MagnifyScale(i, hovered, Settings.Instance.MagnifyStrength)), Root);
        }
    }

    internal static double MagnifyScale(int index, int hovered, MagnifyStrength strength)
    {
        if (hovered < 0)
        {
            return 1;
        }

        (double top, double neighbor) = strength switch
        {
            MagnifyStrength.Subtle => (1.2, 1.05),
            MagnifyStrength.Strong => (1.45, 1.12),
            _ => (1.3, 1.08),
        };
        return Math.Abs(index - hovered) switch { 0 => top, 1 => neighbor, _ => 1 };
    }

    protected override void OnFullScreenEnter(FullScreenApp app)
    {
        base.OnFullScreenEnter(app);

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

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        if (Settings.Instance.SearchAction == SearchAction.WindowsSearch)
        {
            ShellHelper.ShowStartSearchMenu();
        }
        else
        {
            _manager.OpenSearch(this);
        }
    }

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
