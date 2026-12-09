using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Microsoft.Win32;
using DesktopPlus.Media;
using DesktopPlus.Config;
using DesktopPlus.Glass;
using DesktopPlus.Input;
using DesktopPlus.Tasks;
using DesktopPlus.Themes;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DesktopPlus.Bar;

internal enum BarRole { Main, Second }

public partial class Taskbar : AppBarWindow
{
    private readonly BarManager _manager;
    private Popup? _overflowPopup;
    private Popup? _mediaPopup;
    private readonly ScreenBackdrop _backdrop;
    private bool _usesBackdrop;
    private bool _gamePaused;
    private readonly TranslateTransform _slide = new();
    private readonly TranslateTransform _shift = new();
    private Vector? _lastSlot;
    private Size _lastArea;
    private bool _usesWallpaper;
    private int _wallpaperVersion;

    private static readonly bool GlassDebug = Environment.GetEnvironmentVariable("DESKTOPPLUS_GLASS_DEBUG") == "1";

    internal Taskbar(BarManager manager, ShellManager shell, AppBarScreen screen, BarRole role = BarRole.Main)
        : base(shell.AppBarManager, shell.ExplorerHelper, shell.FullScreenHelper, screen,
               role == BarRole.Main ? Settings.Instance.Edge : Settings.Instance.SecondBarEdge, Mode(role), Thickness(role))
    {
        _manager = manager;
        Role = role;
        if (role == BarRole.Second && Settings.Instance.DockTheme.Length > 0)
        {
            Resources.MergedDictionaries.Add(ThemeManager.ForWindow(Settings.Instance.DockTheme));
        }

        InitializeComponent();
        Tray.PreviewMouseWheel += (_, e) =>
        {
            if (Settings.Instance.ScrollLevels)
            {
                LevelPopup.Volume(e, this);
            }
        };
        Clock.PreviewMouseWheel += (_, e) =>
        {
            if (Settings.Instance.ScrollLevels)
            {
                LevelPopup.Brightness(e, this);
            }
        };
        _tabs = new WindowTabs(shell);
        MainZone.Children.Insert(MainZone.Children.IndexOf(TaskItems) + 1, _tabs);
        _tabs.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        _tabs.Changed += UpdateHosts;

        AllowsTransparency = role == BarRole.Second || NeedsTransparency();
        Tasks = new TaskListModel(shell, screen, manager.IsKnownMonitor);
        TaskItems.ItemsSource = Tasks.Visible;
        Tasks.Overflow.CollectionChanged += (_, _) => UpdateOverflow();
        if (role == BarRole.Second)
        {
            MainPill.Child = _dockZone;
            _dockZone.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        }

        Tray.Attach(shell.NotificationArea, this);
        ShowDesktop.Attach(this);
        AutoHideElement = Surface;

        _backdrop = new ScreenBackdrop(() => !IsSlidAway());
        HoverGlass.Backdrop = _backdrop;
        Surface.MouseMove += (_, e) => HoverOver(e.GetPosition(Surface));
        Surface.MouseLeave += (_, _) => HoverOver(null);
        foreach (GlassPanel panel in (GlassPanel[])[SeeThrough, BarGlass, MainGlass, RightGlass, LeftGlass])
        {
            panel.Backdrop = _backdrop;
            if (!panel.Plain)
            {
                panel.UseThemeKeys();
            }
        }

        MainHost.RenderTransform = new TransformGroup { Children = { _slide, _shift } };
        MainHost.LayoutUpdated += (_, _) => SlideTasks();

        Surface.IsVisibleChanged += (_, _) => UpdateCapture();
        SourceInitialized += (_, _) => ApplyMaterial();
        LocationChanged += (_, _) => { UpdateBackdropArea(); UpdateWallpaper(); };
        SizeChanged += (_, _) => { UpdateBackdropArea(); UpdateWallpaper(); };
        SystemEvents.UserPreferenceChanged += Preferences_Changed;
        MediaSession.Instance.PropertyChanged += Media_Changed;

        Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        Layout.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        RightZone.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        ShellButtons.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        LeftHost.SizeChanged += (_, _) => UpdateLayoutAndCapacity();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Orientation))
            {
                ApplyStartStyle();
                ApplyVisibility();
                UpdateLayoutAndCapacity();
            }
        };

        ContextMenuOpening += (_, _) => FillQolMenu();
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

    internal BarRole Role { get; }

    private readonly WindowTabs _tabs;

    private readonly Grid _dockZone = new();
    private SystemMeter? _systemMeter;
    private string? _dockLayout;

    private static bool OnDock(DockItem item) => Settings.Instance.SecondBar && Settings.Instance.DockItems.Contains(item);

    private bool Shows(DockItem item, bool onTaskbar) => Role == BarRole.Main ? onTaskbar && !OnDock(item) : Settings.Instance.DockItems.Contains(item);

    private bool FitDock => Role == BarRole.Second && Settings.Instance.DockWidth == DockWidth.Fit;

    private T Theme<T>(string key, T fallback) => TryFindResource(key) is T value ? value : fallback;

    private static AppBarMode Mode(BarRole role)
    {
        Settings s = Settings.Instance;
        if (role == BarRole.Main)
        {
            return s.AutoHide ? AppBarMode.AutoHide : AppBarMode.Normal;
        }

        return s.DockAutoHide ? AppBarMode.AutoHide : s.DockReserve ? AppBarMode.Normal : AppBarMode.None;
    }

    public bool IsFullScreenActive { get; private set; }

    private bool _ruleHidden;

    internal void SetRuleHidden(bool hidden)
    {
        if (_ruleHidden == hidden)
        {
            return;
        }

        _ruleHidden = hidden;
        if (hidden)
        {
            AppBarMode = AppBarMode.None;
            Hide();
        }
        else
        {
            Show();
            AppBarMode = Mode(Role);
        }
    }

    internal static bool NeedsTransparency() =>
        Settings.Instance.AutoHide || ThemeManager.Get("AllowsTransparency", false);

    private static double Thickness(BarRole role) => role == BarRole.Main
        ? ThemeManager.Get("BarSize" + Settings.Instance.Size, 48.0)
        : Settings.Instance.DockSize + 2 * Settings.Instance.DockGap + PastTaskbar();

    private static double PastTaskbar()
    {
        Settings s = Settings.Instance;
        bool overlaps = !s.DockReserve && !s.DockAutoHide && !s.AutoHide && s.Edge == s.SecondBarEdge;
        return overlaps ? ThemeManager.Get("BarSize" + s.Size, 48.0) : 0;
    }

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.Edge) when Role == BarRole.Main:
            case nameof(Settings.SecondBarEdge) when Role == BarRole.Second:
                PeekDuringAutoHide();
                AppBarEdge = Role == BarRole.Main ? Settings.Instance.Edge : Settings.Instance.SecondBarEdge;
                BarGlass.OpenSides = Root.Margin != default && BarGlass.Visibility == Visibility.Visible ? default : OpenSides();
                SetThickness();
                if (Role == BarRole.Second)
                {
                    ApplyMaterial();
                }

                break;
            case nameof(Settings.Size):
                PeekDuringAutoHide();
                SetThickness();
                break;
            case nameof(Settings.AutoHide) when Role == BarRole.Main:
                if (AllowsTransparency == NeedsTransparency())
                {
                    AppBarMode = Settings.Instance.AutoHide ? AppBarMode.AutoHide : AppBarMode.Normal;
                }

                break;
            case nameof(Settings.BarColor):
                ApplyBarColor();
                break;
            case nameof(Settings.TaskAnimation):
                break;
            case nameof(Settings.Edge) or nameof(Settings.AutoHide) when Role == BarRole.Second:
            case nameof(Settings.DockSize) or nameof(Settings.DockGap) when Role == BarRole.Second:
                SetThickness();
                ApplyMaterial();
                break;
            case nameof(Settings.DockWidth) when Role == BarRole.Second:
                BuildDock();
                ApplyMaterial();
                break;
            case nameof(Settings.DockAlign) or nameof(Settings.DockRadius) or nameof(Settings.DockOpacity) or nameof(Settings.DockColor) when Role == BarRole.Second:
                ApplyMaterial();
                break;
            case nameof(Settings.ShellButtonsPlace):
            case nameof(Settings.TaskOffset):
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

    private Rect? _hoverTarget;
    private Rect _hoverAt;
    private bool _hoverRunning;

    private bool HoverEnabled => BarGlass.IsVisible && Theme("GlassHover", false) && Performance.Animations && !_gamePaused;

    private void HoverOver(Point? at)
    {
        Rect? target = null;
        if (at is Point point && HoverEnabled && Surface.InputHitTest(point) is DependencyObject hit)
        {
            for (DependencyObject? node = hit; node != null && node != Root; node = VisualTreeHelper.GetParent(node))
            {
                if (node is System.Windows.Controls.Primitives.ButtonBase { IsVisible: true } button)
                {
                    target = button.TransformToVisual(Surface).TransformBounds(new Rect(button.RenderSize));
                    break;
                }
            }
        }

        if (target == null && HoverGlass.Visibility != Visibility.Visible)
        {
            return;
        }

        _hoverTarget = target;
        if (!_hoverRunning)
        {
            _hoverRunning = true;
            CompositionTarget.Rendering += HoverStep;
        }
    }

    private void HoverStep(object? sender, EventArgs e)
    {
        bool done;
        if (_hoverTarget is Rect target)
        {
            if (HoverGlass.Visibility != Visibility.Visible)
            {
                _hoverAt = target;
                HoverGlass.Opacity = 0;
                HoverGlass.CornerRadius = Theme("ButtonCornerRadius", new CornerRadius(8)).TopLeft;
                HoverGlass.Visibility = Visibility.Visible;
            }

            _hoverAt = new Rect(
                _hoverAt.X + (target.X - _hoverAt.X) * 0.28, _hoverAt.Y + (target.Y - _hoverAt.Y) * 0.28,
                _hoverAt.Width + (target.Width - _hoverAt.Width) * 0.28, _hoverAt.Height + (target.Height - _hoverAt.Height) * 0.28);
            HoverGlass.Opacity = Math.Min(1, HoverGlass.Opacity + 0.2);
            done = HoverGlass.Opacity >= 1 && Math.Abs(target.X - _hoverAt.X) < 0.5 && Math.Abs(target.Width - _hoverAt.Width) < 0.5 && Math.Abs(target.Y - _hoverAt.Y) < 0.5;
            if (done)
            {
                _hoverAt = target;
            }
        }
        else
        {
            HoverGlass.Opacity = Math.Max(0, HoverGlass.Opacity - 0.15);
            done = HoverGlass.Opacity <= 0;
            if (done)
            {
                HoverGlass.Visibility = Visibility.Collapsed;
            }
        }

        double w = Surface.ActualWidth, h = Surface.ActualHeight;
        HoverGlass.Inset = new Thickness(_hoverAt.Left, _hoverAt.Top, Math.Max(0, w - _hoverAt.Right), Math.Max(0, h - _hoverAt.Bottom));
        if (done)
        {
            _hoverRunning = false;
            CompositionTarget.Rendering -= HoverStep;
        }
    }

    internal void OnThemeChanged()
    {
        ApplyMaterial();
        SetThickness();
    }

    private void ApplyMaterial()
    {
        bool dock = Theme("BarLayout", "Full") == "Dock" || FitDock;
        bool glass = Theme("BarMaterial", "Solid") == "Glass";
        BarGlass.Visibility = Show(glass && !dock);
        MainGlass.Visibility = RightGlass.Visibility = LeftGlass.Visibility = Show(glass && dock);

        double pill = Theme("PillRadius", 0.0);
        if (Role == BarRole.Second)
        {
            int radius = Settings.Instance.DockRadius;
            if (radius >= 0)
            {
                pill = radius;
                Root.CornerRadius = new CornerRadius(FitDock ? 0 : radius);
            }
            else
            {
                Root.SetResourceReference(Border.CornerRadiusProperty, "BarCornerRadius");
                if (FitDock && Theme("BarLayout", "Full") != "Dock")
                {
                    pill = 12;
                }
            }

            double past = PastTaskbar();
            Surface.Margin = AppBarEdge switch
            {
                AppBarEdge.Top => new Thickness(0, past, 0, 0),
                AppBarEdge.Bottom => new Thickness(0, 0, 0, past),
                AppBarEdge.Left => new Thickness(past, 0, 0, 0),
                _ => new Thickness(0, 0, past, 0),
            };

            if (Settings.Instance.DockGap > 0)
            {
                Root.Margin = new Thickness(Settings.Instance.DockGap);
            }
            else
            {
                Root.SetResourceReference(MarginProperty, "BarMargin");
            }

            if (FitDock)
            {
                Root.BorderThickness = new Thickness(0);
            }
            else
            {
                Root.SetResourceReference(Border.BorderThicknessProperty, "BarBorderThickness");
            }

            UpdateLayoutAndCapacity();
        }

        MainPill.CornerRadius = RightPill.CornerRadius = LeftPill.CornerRadius = new CornerRadius(pill);
        MainGlass.CornerRadius = RightGlass.CornerRadius = LeftGlass.CornerRadius = pill;
        BarGlass.CornerRadius = Root.CornerRadius.TopLeft;
        ApplyStartStyle();
        bool floating = glass && !dock && Root.Margin != default;
        BarGlass.Inset = floating ? Root.Margin : default;
        BarGlass.OpenSides = floating ? default : OpenSides();
        SeeThrough.Visibility = Show(dock || floating);

        ApplyBarColor();
        _usesWallpaper = Theme("BarMaterial", "Solid") == "Wallpaper";
        WallpaperLayer.Visibility = Show(_usesWallpaper);
        UpdateWallpaper();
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
        int spill = (int)Math.Ceiling((Theme("GlassRefraction", 10.0) * 1.5 + Theme("GlassFrost", 1.0) + 4) * DpiScale);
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
        DesiredHeight = DesiredWidth = Thickness(Role);
        UpdatePosition();
        UpdateLayoutAndCapacity();
    }

    private void ApplyVisibility()
    {
        Settings s = Settings.Instance;
        bool main = Role == BarRole.Main;
        StartButton.Visibility = Show(Shows(DockItem.Start, s.ShowStart));
        SearchButton.Visibility = Show(Shows(DockItem.Search, s.ShowSearch));
        TaskViewButton.Visibility = Show(Shows(DockItem.TaskView, s.ShowTaskView));
        WidgetsButton.Visibility = Show(main && s.ShowWidgets);
        CopilotButton.Visibility = Show(main && s.ShowCopilot);
        Tray.Visibility = Show(Shows(DockItem.Tray, s.ShowTray));
        Language.Visibility = Show(Shows(DockItem.Language, s.ShowLanguage));
        Clock.Visibility = Show(Shows(DockItem.Clock, s.ShowClock));
        ShowDesktop.Visibility = Show(Shows(DockItem.ShowDesktop, s.ShowDesktopButton));
        TaskItems.Visibility = Show(Shows(DockItem.Apps, true));
        UpdateOverflow();
        _tabs.Active = Shows(DockItem.Tabs, s.ShowWindowTabs);
        if (!main)
        {
            BuildDock();
        }

        if (s.ShowMedia || OnDock(DockItem.Media))
        {
            MediaSession.Instance.Start();
        }

        UpdateMediaButton();

        ApplyStartStyle();

        SearchIcon search = s.SearchIcon == SearchIcon.SearchBox && Orientation == Orientation.Vertical ? SearchIcon.Magnifier : s.SearchIcon;
        SearchImage.Source = CustomIcon.Load(s.SearchIconFile);
        bool custom = SearchImage.Source != null;
        SearchImage.Visibility = Show(custom);
        SearchGlyph.Visibility = Show(!custom && search == SearchIcon.Magnifier);
        SearchSparkle.Visibility = Show(!custom && search == SearchIcon.Sparkle);
        SearchPill.Visibility = Show(!custom && search == SearchIcon.SearchBox);
        SearchSparklePath.Data = ShellIcons.SparkleGeometry;
    }

    private void ApplyBarColor()
    {
        bool themeDock = Theme("BarLayout", "Full") == "Dock";
        bool dock = themeDock || FitDock;
        bool second = Role == BarRole.Second;
        Color? custom = ParseColor(second && Settings.Instance.DockColor.Length > 0 ? Settings.Instance.DockColor : Settings.Instance.BarColor);
        double opacity = second ? Settings.Instance.DockOpacity / 100.0 : 1;
        foreach (Border surface in (Border[])[Root, MainPill, RightPill, LeftPill])
        {
            if (FitDock && surface == Root)
            {
                Root.Background = Brushes.Transparent;
                continue;
            }

            bool target = dock ? surface != Root : surface == Root;
            string key = surface == Root ? "BarBackground"
                : surface == RightPill && TryFindResource("CornerBackground") != null ? "CornerBackground"
                : FitDock && !themeDock ? "BarBackground" : "PillBackground";
            if (target && custom is Color color)
            {
                surface.Background = new SolidColorBrush(color) { Opacity = opacity };
            }
            else if (target && opacity < 1 && TryFindResource(key) is Brush brush)
            {
                Brush faded = brush.CloneCurrentValue();
                faded.Opacity *= opacity;
                surface.Background = faded;
            }
            else
            {
                surface.SetResourceReference(Border.BackgroundProperty, key);
            }
        }
    }

    internal static Color? ParseColor(string text)
    {
        if (text.Length == 0)
        {
            return null;
        }

        try
        {
            return (Color)ColorConverter.ConvertFromString(text.StartsWith('#') ? text : "#" + text);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private void SlideTasks()
    {
        Vector slot = VisualTreeHelper.GetOffset(MainHost);
        Size area = Layout.RenderSize;
        bool vertical = Orientation == Orientation.Vertical;
        if (_lastSlot is Vector before && area == _lastArea && Settings.Instance.TaskAnimation != TaskAnimation.None && Performance.Animations)
        {
            double moved = vertical ? before.Y - slot.Y : before.X - slot.X;
            if (Math.Abs(moved) > 0.5)
            {
                var property = vertical ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                double from = (vertical ? _slide.Y : _slide.X) + moved;
                bool bounce = Settings.Instance.TaskAnimation == TaskAnimation.Bounce;
                _slide.BeginAnimation(property, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(bounce ? 420 : 260))
                {
                    EasingFunction = bounce ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } : new CubicEase { EasingMode = EasingMode.EaseOut },
                });
            }
        }

        _lastSlot = slot;
        _lastArea = area;
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateLayoutAndCapacity()
    {
        bool vertical = Orientation == Orientation.Vertical;
        bool centered = Settings.Instance.Alignment == TaskAlignment.Center;
        Orientation flow = vertical ? Orientation.Vertical : Orientation.Horizontal;

        RightZone.Orientation = MainZone.Orientation = ShellButtons.Orientation = LeftZone.Orientation = flow;
        Tray.SetOrientation(flow);
        Clock.Vertical = vertical;
        Language.Vertical = vertical;
        _tabs.Vertical = vertical;
        if (_systemMeter != null)
        {
            _systemMeter.Vertical = vertical;
        }

        if (Role == BarRole.Second)
        {
            LayoutDock(vertical);
            return;
        }

        PlaceShellButtons(Settings.Instance.ShellButtonsPlace == ShellButtonsPlace.BarStart);

        double gap = Theme("PillGap", 0.0);
        RightHost.HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        RightHost.VerticalAlignment = vertical ? VerticalAlignment.Bottom : VerticalAlignment.Stretch;
        RightHost.Margin = vertical ? new Thickness(gap, 0, gap, 0) : new Thickness(0, gap, 0, gap);
        LeftHost.HorizontalAlignment = vertical ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        LeftHost.VerticalAlignment = vertical ? VerticalAlignment.Top : VerticalAlignment.Stretch;
        LeftHost.Margin = RightHost.Margin;

        double end = vertical ? RightHost.ActualHeight : RightHost.ActualWidth;
        double start = LeftHost.IsVisible ? (vertical ? LeftHost.ActualHeight : LeftHost.ActualWidth) + gap : 0;
        double lead = centered ? Math.Max(start, end) : start;
        double trail = centered ? Math.Max(start, end) : end;
        if (vertical)
        {
            MainHost.HorizontalAlignment = HorizontalAlignment.Stretch;
            MainHost.VerticalAlignment = centered ? VerticalAlignment.Center : VerticalAlignment.Top;
            MainHost.Margin = new Thickness(gap, lead, gap, trail);
        }
        else
        {
            MainHost.HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            MainHost.VerticalAlignment = VerticalAlignment.Stretch;
            MainHost.Margin = new Thickness(lead, gap, trail, gap);
        }

        double length = vertical ? Layout.ActualHeight : Layout.ActualWidth;
        double shell = ShellButtons.Parent == MainZone ? (vertical ? ShellButtons.ActualHeight : ShellButtons.ActualWidth) : 0;
        shell += vertical ? _tabs.ActualHeight : _tabs.ActualWidth;
        double offset = Settings.Instance.TaskOffset;
        _shift.X = vertical ? 0 : offset;
        _shift.Y = vertical ? offset : 0;
        double available = length - lead - trail - shell - Math.Abs(offset);
        double icon = Theme("ButtonWidth", 44.0) + (vertical ? 8 : 4);
        double labeled = Theme("LabeledButtonWidth", 168.0) + 4;
        bool labels = !vertical && Settings.Instance.ShowLabels;

        Tasks.SetSpace(available, b => labels && b.IsRunning ? labeled : icon, labels ? labeled : icon, icon);
    }

    private void PlaceShellButtons(bool atStart)
    {
        var target = atStart ? LeftZone : MainZone;
        if (ShellButtons.Parent != target)
        {
            ((Panel)ShellButtons.Parent).Children.Remove(ShellButtons);
            target.Children.Insert(0, ShellButtons);
        }

        UpdateHosts();
    }

    private void UpdateHosts()
    {
        static bool Any(Panel panel) => panel.Children.OfType<UIElement>().Any(c => c.Visibility == Visibility.Visible);
        if (Role == BarRole.Second)
        {
            LeftHost.Visibility = RightHost.Visibility = Visibility.Collapsed;
            MainHost.Visibility = Show(Any(_dockZone) || Settings.Instance.DockWidth == DockWidth.Full);
            return;
        }

        bool shell = Any(ShellButtons);
        LeftHost.Visibility = Show(ShellButtons.Parent == LeftZone && shell);
        RightHost.Visibility = Show(Any(RightZone));
        MainHost.Visibility = Show(MainZone.Children.OfType<UIElement>().Any(c => c.Visibility == Visibility.Visible && (c != ShellButtons || shell)));
    }

    private void UpdateOverflow() =>
        OverflowButton.Visibility = Show(Tasks.Overflow.Count > 0 && TaskItems.Visibility == Visibility.Visible);

    private IEnumerable<UIElement> DockElements(DockItem item, bool vertical)
    {
        switch (item)
        {
            case DockItem.Start: yield return StartButton; break;
            case DockItem.Search: yield return SearchButton; break;
            case DockItem.TaskView: yield return TaskViewButton; break;
            case DockItem.Apps:
                yield return TaskItems;
                yield return OverflowButton;
                break;
            case DockItem.Tabs: yield return _tabs; break;
            case DockItem.Media: yield return MediaButton; break;
            case DockItem.Tray: yield return Tray; break;
            case DockItem.Language: yield return Language; break;
            case DockItem.Clock: yield return Clock; break;
            case DockItem.ShowDesktop: yield return ShowDesktop; break;
            case DockItem.System:
                yield return _systemMeter ??= new SystemMeter { Vertical = vertical };
                break;
            case DockItem.Separator:
                var line = new Border
                {
                    Width = vertical ? double.NaN : 1,
                    Height = vertical ? 1 : double.NaN,
                    Margin = vertical ? new Thickness(8, 4, 8, 4) : new Thickness(4, 8, 4, 8),
                    Opacity = 0.4,
                };
                line.SetResourceReference(Border.BackgroundProperty, "SubtleForeground");
                yield return line;
                break;
        }
    }

    private void BuildDock()
    {
        bool vertical = Orientation == Orientation.Vertical;
        bool full = Settings.Instance.DockWidth == DockWidth.Full;
        string layout = $"{vertical}|{full}|{string.Join(",", Settings.Instance.DockItems)}";
        if (layout == _dockLayout)
        {
            UpdateHosts();
            return;
        }

        _dockLayout = layout;
        _dockZone.Children.Clear();
        _dockZone.ColumnDefinitions.Clear();
        _dockZone.RowDefinitions.Clear();
        foreach (DockItem item in Settings.Instance.DockItems)
        {
            if (item == DockItem.Spacer)
            {
                Slot(full ? new GridLength(1, GridUnitType.Star) : new GridLength(16), null);
                continue;
            }

            foreach (UIElement element in DockElements(item, vertical))
            {
                if (element is FrameworkElement { Parent: Panel parent })
                {
                    parent.Children.Remove(element);
                }

                Slot(GridLength.Auto, element);
            }
        }

        UpdateHosts();

        void Slot(GridLength size, UIElement? element)
        {
            int index;
            if (vertical)
            {
                index = _dockZone.RowDefinitions.Count;
                _dockZone.RowDefinitions.Add(new RowDefinition { Height = size });
            }
            else
            {
                index = _dockZone.ColumnDefinitions.Count;
                _dockZone.ColumnDefinitions.Add(new ColumnDefinition { Width = size });
            }

            if (element != null)
            {
                Grid.SetRow(element, vertical ? index : 0);
                Grid.SetColumn(element, vertical ? 0 : index);
                _dockZone.Children.Add(element);
            }
        }
    }

    private void LayoutDock(bool vertical)
    {
        Settings s = Settings.Instance;
        bool full = s.DockWidth == DockWidth.Full;
        HorizontalAlignment across = s.DockAlign switch { DockAlign.Start => HorizontalAlignment.Left, DockAlign.End => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
        VerticalAlignment down = s.DockAlign switch { DockAlign.Start => VerticalAlignment.Top, DockAlign.End => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        MainHost.HorizontalAlignment = full || vertical ? HorizontalAlignment.Stretch : across;
        MainHost.VerticalAlignment = full || !vertical ? VerticalAlignment.Stretch : down;
        MainHost.Margin = new Thickness(0);
        UpdateHosts();

        if (TaskItems.Parent != _dockZone)
        {
            return;
        }

        double others = _dockZone.Children.OfType<FrameworkElement>().Where(c => c != TaskItems).Sum(c => vertical ? c.ActualHeight : c.ActualWidth);
        double spacers = vertical ? _dockZone.RowDefinitions.Where(r => r.Height.IsAbsolute).Sum(r => r.Height.Value) : _dockZone.ColumnDefinitions.Where(c => c.Width.IsAbsolute).Sum(c => c.Width.Value);
        double length = vertical ? Layout.ActualHeight : Layout.ActualWidth;
        double icon = Theme("ButtonWidth", 44.0) + (vertical ? 8 : 4);
        double labeled = Theme("LabeledButtonWidth", 168.0) + 4;
        bool labels = !vertical && s.ShowLabels;
        Tasks.SetSpace(length - others - spacers - 16, b => labels && b.IsRunning ? labeled : icon, labels ? labeled : icon, icon);
    }

    private void ApplyStartStyle()
    {
        string style = Theme("StartStyle", "Normal");
        StartButton.SetResourceReference(StyleProperty, style switch
        {
            "Orb" => "OrbStartButtonStyle",
            "Xp" when Orientation == Orientation.Horizontal => "XpStartButtonStyle",
            _ => "BarButtonStyle",
        });

        StartIcon icon = Settings.Instance.StartIcon;
        bool forced = Settings.Instance.ForceThemeIcons && Enum.TryParse(Theme("ThemeStartIcon", ""), out icon);
        StartImage.Source = forced ? null : CustomIcon.Load(Settings.Instance.StartIconFile);
        StartImage.Visibility = Show(StartImage.Source != null);
        StartVector.Visibility = Show(StartImage.Source == null);
        ShellIcons.StyleStart(StartLogo, forced ? icon : Settings.Instance.StartIcon);
    }

    // Reordering follows the cursor over the (stable) list, not the buttons, which are recreated on every move.
    private void TaskItems_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(TaskButton.PinFormat) is not TaskButtonModel from)
        {
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;

        bool vertical = Orientation == Orientation.Vertical;
        Point m = e.GetPosition(TaskItems);
        TaskButtonModel? to = null;
        double best = double.MaxValue;
        for (int i = 0; i < TaskItems.Items.Count; i++)
        {
            if (TaskItems.Items[i] is TaskButtonModel model && model.IsPinned == from.IsPinned &&
                TaskItems.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter p)
            {
                Point center = p.TranslatePoint(new Point(p.ActualWidth / 2, p.ActualHeight / 2), TaskItems);
                double distance = Math.Abs(vertical ? m.Y - center.Y : m.X - center.X);
                if (distance < best)
                {
                    best = distance;
                    to = model;
                }
            }
        }

        if (to != null)
        {
            var before = SlotOffsets();
            if (Tasks.Move(from, to))
            {
                SlideAfterLayout(before);
            }
        }
    }

    private Dictionary<object, double> SlotOffsets()
    {
        bool vertical = Orientation == Orientation.Vertical;
        var offsets = new Dictionary<object, double>();
        for (int i = 0; i < TaskItems.Items.Count; i++)
        {
            if (TaskItems.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter p)
            {
                Vector o = System.Windows.Media.VisualTreeHelper.GetOffset(p);
                offsets[TaskItems.Items[i]] = vertical ? o.Y : o.X;
            }
        }

        return offsets;
    }

    // Once the move has been laid out, each button that changed place slides from where it was.
    private void SlideAfterLayout(Dictionary<object, double> before)
    {
        void OnLayout(object? s, EventArgs e)
        {
            var after = SlotOffsets();
            if (!after.Any(a => before.TryGetValue(a.Key, out double old) && Math.Abs(old - a.Value) > 0.5))
            {
                return;
            }

            TaskItems.LayoutUpdated -= OnLayout;
            if (!Performance.Animations)
            {
                return;
            }

            bool vertical = Orientation == Orientation.Vertical;
            for (int i = 0; i < TaskItems.Items.Count; i++)
            {
                if (TaskItems.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter p &&
                    before.TryGetValue(TaskItems.Items[i], out double old) && after[TaskItems.Items[i]] is double now && Math.Abs(old - now) > 0.5)
                {
                    var slide = new System.Windows.Media.TranslateTransform();
                    p.RenderTransform = slide;
                    slide.BeginAnimation(vertical ? System.Windows.Media.TranslateTransform.YProperty : System.Windows.Media.TranslateTransform.XProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(old - now, 0, TimeSpan.FromMilliseconds(150))
                        {
                            EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
                        });
                }
            }
        }

        TaskItems.LayoutUpdated += OnLayout;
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
        double icon = Theme("TaskIconSize", 24.0);
        double button = Theme("ButtonWidth", 44.0);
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
            _tabs.Detach();
            Tray.Detach();
            ShowDesktop.Detach();
            _backdrop.Dispose();
            SystemEvents.UserPreferenceChanged -= Preferences_Changed;
            MediaSession.Instance.PropertyChanged -= Media_Changed;
        }
    }

    private void Preferences_Changed(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop)
        {
            Dispatcher.BeginInvoke(UpdateWallpaper);
        }
    }

    private async void UpdateWallpaper()
    {
        int version = ++_wallpaperVersion;
        IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (!_usesWallpaper || hwnd == IntPtr.Zero)
        {
            WallpaperImage.Source = null;
            return;
        }

        var screen = Screen.Bounds;
        WallpaperInfo? info = DesktopWallpaper.For(new Int32Rect(screen.Left, screen.Top, screen.Width, screen.Height));
        if (info == null)
        {
            return;
        }

        WallpaperLayer.Background = new SolidColorBrush(info.Background);
        NativeMethods.Rect bar = WindowRect;
        var area = new Int32Rect(bar.Left, bar.Top, bar.Right - bar.Left, bar.Bottom - bar.Top);
        double blur = Theme("WallpaperBlur", 0.0);
        double dpi = DpiScale;
        var slice = await Task.Run(() => DesktopWallpaper.Slice(info, area, (int)Math.Ceiling(blur * dpi * 2)));
        if (version != _wallpaperVersion)
        {
            return;
        }

        WallpaperImage.Source = slice?.Image;
        if (slice is { } s)
        {
            Canvas.SetLeft(WallpaperImage, (s.Bounds.X - bar.Left) / dpi);
            Canvas.SetTop(WallpaperImage, (s.Bounds.Y - bar.Top) / dpi);
            WallpaperImage.Width = s.Bounds.Width / dpi;
            WallpaperImage.Height = s.Bounds.Height / dpi;
        }

        WallpaperImage.Effect = blur > 0 ? new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Quality } : null;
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

    private void Media_Changed(object? sender, PropertyChangedEventArgs e) => UpdateMediaButton();

    private void UpdateMediaButton()
    {
        var media = MediaSession.Instance;
        MediaButton.Visibility = Show(Shows(DockItem.Media, Settings.Instance.ShowMedia) && media.HasSession);
        MediaGlyph.Text = media.IsPlaying ? "" : "";
        MediaTitle.Text = media.Artist.Length > 0 ? $"{media.Title} · {media.Artist}" : media.Title;
        MediaTitle.Visibility = Show(Orientation == Orientation.Horizontal && media.Title.Length > 0);
        ((FrameworkElement)MediaButton.Content).Margin = Orientation == Orientation.Horizontal ? new Thickness(8, 0, 8, 0) : new Thickness(0, 4, 0, 4);
        if (Orientation == Orientation.Horizontal)
        {
            MediaButton.ClearValue(MinWidthProperty);
        }
        else
        {
            MediaButton.MinWidth = 0;
        }

        UpdateHosts();
        MediaButton.ToolTip = media.Title.Length > 0 ? MediaTitle.Text : "Media";
    }

    private void MediaButton_Click(object sender, RoutedEventArgs e)
    {
        if (_mediaPopup == null)
        {
            var panel = new Border { Child = new MediaPanel(), Padding = new Thickness(12) };
            panel.SetResourceReference(StyleProperty, "PopupPanelStyle");
            _mediaPopup = new Popup { Child = panel, PlacementTarget = MediaButton, AllowsTransparency = true, StaysOpen = false };
        }

        _mediaPopup.Placement = PopupPlacement;
        _mediaPopup.IsOpen = !_mediaPopup.IsOpen;
    }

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

    // Hovering an app lists its tray options; each runs the app's own command. Not running: start it. Not installed: open the QoL page.
    private void FillQolMenu()
    {
        QolMenu.Items.Clear();
        foreach (Companion app in CompanionApps.All)
        {
            var item = new MenuItem { Header = app.Name };
            if (CompanionApps.IsRunning(app))
            {
                item.IsChecked = true;
                foreach (TrayEntry entry in app.Menu)
                {
                    var sub = new MenuItem { Header = entry.Display, IsChecked = entry.Display == "Start with Windows" && CompanionApps.StartsWithWindows(app) };
                    sub.Click += async (_, _) => await CompanionApps.ChooseTrayItemAsync(app, entry);
                    item.Items.Add(sub);
                }
            }
            else if (CompanionApps.FindExe(app) is { } exe)
            {
                var start = new MenuItem { Header = "Start " + app.Name };
                start.Click += (_, _) => CompanionApps.Start(exe);
                item.Items.Add(start);
            }
            else
            {
                var install = new MenuItem { Header = "Not installed. Open QoL Features…" };
                install.Click += (_, _) => SettingsWindow.Open();
                item.Items.Add(install);
            }

            QolMenu.Items.Add(item);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsWindow.Open();

    private void Exit_Click(object sender, RoutedEventArgs e) => ((App)Application.Current).Quit();
}
