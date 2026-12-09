using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Glass;
using DesktopPlus.Themes;

namespace DesktopPlus.Widgets;

internal class DesktopWidget : Window
{
    private const int GWLP_HWNDPARENT = -8;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    private const double MinScale = 0.6, MaxScale = 2.5;
    public const string MatchTaskbar = "Match taskbar";
    private static readonly bool GlassDebug = Environment.GetEnvironmentVariable("DESKTOPPLUS_GLASS_DEBUG") == "1";

    private readonly string _key;
    private readonly Border _card;
    private readonly Grid _body;
    private readonly GlassPanel _glass = new() { Visibility = Visibility.Collapsed };
    private ScreenBackdrop? _backdrop;
    private ResourceDictionary? _theme;
    private bool _paused;
    private Brush _text = Brushes.White, _subtle = Brushes.White;
    private readonly Thumb _grip;
    private readonly MenuItem _lockItem;
    private double _scale = 1;

    public DesktopWidget(string key, UIElement content)
    {
        _key = key;
        Body = content;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = "Desktop+ widget";
        Themes.ThemeManager.PinDark(this);
        SetResourceReference(ForegroundProperty, "Foreground");
        SetResourceReference(FontFamilyProperty, "BarFont");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _card = new Border { Child = content, Padding = new Thickness(18, 16, 18, 16) };
        _body = new Grid { Margin = new Thickness(8), Children = { _glass, _card } };
        _grip = new Thumb
        {
            Width = 16,
            Height = 16,
            Margin = new Thickness(0, 0, 10, 10),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Cursor = Cursors.SizeNWSE,
            Opacity = 0,
            Template = GripTemplate(),
        };
        _grip.DragDelta += (_, e) => Rescale(_scale + (e.HorizontalChange + e.VerticalChange) / 2 / Math.Max(_card.ActualWidth, 1));
        _grip.DragCompleted += (_, _) =>
        {
            KeepOnScreen();
            Remember();
        };
        // A big widget can grow past the screen edge and take its grip with it, so the wheel resizes too.
        PreviewMouseWheel += (_, e) =>
        {
            // Widgets never take focus, so WPF's own modifier state is stale; ask Windows.
            if ((GetAsyncKeyState(0x11) & 0x8000) != 0 && !Settings.Instance.LockWidgets)
            {
                e.Handled = true;
                Rescale(_scale + e.Delta / 1200.0);
                KeepOnScreen();
                Remember();
            }
        };
        Content = new Grid { Children = { _body, _grip } };
        LocationChanged += (_, _) => UpdateBackdrop();
        SizeChanged += (_, _) =>
        {
            UpdateBackdrop();
            Dispatcher.BeginInvoke(UpdateBackdrop, System.Windows.Threading.DispatcherPriority.Loaded); // once the window has taken its new size
        };
        Closed += (_, _) => _backdrop?.Dispose();

        _lockItem = new MenuItem { Header = "Lock position and size", IsCheckable = true };
        _lockItem.Click += (_, _) => Settings.Instance.LockWidgets = _lockItem.IsChecked;
        // The grip is small and hidden until hover, so the right-click menu resizes too.
        var size = new MenuItem { Header = "Size" };
        foreach (double percent in new[] { 60, 75, 100, 125, 150, 200, 250 })
        {
            var item = new MenuItem { Header = $"{percent}%" + (percent == 100 ? " (default)" : "") };
            item.Click += (_, _) =>
            {
                Rescale(percent / 100);
                KeepOnScreen();
                Remember();
            };
            size.Items.Add(item);
        }

        var smaller = new MenuItem { Header = "Smaller" };
        smaller.Click += (_, _) => Nudge(-0.15);
        var bigger = new MenuItem { Header = "Bigger" };
        bigger.Click += (_, _) => Nudge(0.15);
        size.Items.Insert(0, new Separator());
        size.Items.Insert(0, smaller);
        size.Items.Insert(0, bigger);
        ContextMenu = new ContextMenu { Items = { _lockItem, size } };
        ContextMenuOpening += (_, _) =>
        {
            size.IsEnabled = !Settings.Instance.LockWidgets;
            size.Header = size.IsEnabled ? "Size" : "Size (untick Lock first)";
        };

        MouseEnter += (_, _) => _grip.Opacity = Settings.Instance.LockWidgets ? 0 : 0.8;
        MouseLeave += (_, _) => _grip.Opacity = 0;
        MouseLeftButtonDown += (_, e) =>
        {
            if (!Settings.Instance.LockWidgets && e.OriginalSource is DependencyObject source && FindControl(source) == null && source is not Thumb)
            {
                DragMove();
                Remember();
                Recolor();
            }
        };
        SourceInitialized += (_, _) => Attach();
        Loaded += (_, _) =>
        {
            Place();
            Recolor();
        };
        _body.SizeChanged += (_, _) => ClipToShape();
        SizeChanged += (_, _) =>
        {
            if (!Settings.Instance.WidgetPositions.ContainsKey(_key))
            {
                Place();
            }
        };

        if (Settings.Instance.WidgetPositions.TryGetValue(_key, out double[]? saved) && saved.Length >= 3)
        {
            Rescale(saved[2]);
        }

        ApplyLook();
    }

    public int Index { get; init; }

    public bool Typing { get; init; }

    public UIElement Body { get; }

    public void ApplyLook()
    {
        bool locked = Settings.Instance.LockWidgets;
        Cursor = locked ? Cursors.Arrow : Cursors.SizeAll;
        _grip.IsEnabled = !locked;
        _grip.Opacity = 0;
        _lockItem.IsChecked = locked;
        // Thickness 0 is off; each step makes the shadow a little longer and wider.
        int shadow = Settings.Instance.WidgetTextShadow;
        Body.Effect = shadow == 0 ? null : new DropShadowEffect { Color = Colors.Black, BlurRadius = 1 + shadow, ShadowDepth = 0.5 + shadow * 0.6, Opacity = 0.4 };

        string name = Settings.Instance.WidgetTheme == MatchTaskbar ? Settings.Instance.Theme : Settings.Instance.WidgetTheme;
        if (_theme != null)
        {
            Resources.MergedDictionaries.Remove(_theme);
            _theme = null;
        }

        if (WidgetLook.For(name) is { } look)
        {
            ApplyLook(look);
        }
        else
        {
            ApplyTheme(name);
        }

        Settings s = Settings.Instance;
        if (s.WidgetFont.Length > 0)
        {
            Resources["BarFont"] = new FontFamily(s.WidgetFont);
        }

        if (Taskbar.ParseColor(s.WidgetAccent) is Color accent)
        {
            Resources["AccentBrush"] = new SolidColorBrush(accent);
        }
        else
        {
            Resources.Remove("AccentBrush");
        }

        _text = TryFindResource("Foreground") as Brush ?? Brushes.White;
        _subtle = TryFindResource("SubtleForeground") as Brush ?? _text;
        _card.CornerRadius = Shape(s.WidgetShape, _card.CornerRadius.TopLeft);
        _glass.CornerRadius = Math.Min(Math.Min(_card.CornerRadius.TopLeft, _card.CornerRadius.TopRight), Math.Min(_card.CornerRadius.BottomLeft, _card.CornerRadius.BottomRight));
        ClipToShape();
        Recolor();
    }

    private static CornerRadius Shape(WidgetShape shape, double theme) => shape switch
    {
        WidgetShape.Square => new CornerRadius(0),
        WidgetShape.Rounded => new CornerRadius(20),
        WidgetShape.Pill => new CornerRadius(999),
        WidgetShape.Leaf => new CornerRadius(32, 4, 32, 4),
        WidgetShape.Bubble => new CornerRadius(22, 22, 22, 4),
        _ => new CornerRadius(theme),
    };

    private void ClipToShape()
    {
        double w = _body.ActualWidth, h = _body.ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        CornerRadius c = _card.CornerRadius;
        double max = Math.Min(w, h) / 2;
        double tl = Math.Min(c.TopLeft, max), tr = Math.Min(c.TopRight, max), br = Math.Min(c.BottomRight, max), bl = Math.Min(c.BottomLeft, max);
        _glass.CornerRadius = Math.Min(Math.Min(tl, tr), Math.Min(br, bl));
        var shape = new StreamGeometry();
        using (StreamGeometryContext g = shape.Open())
        {
            g.BeginFigure(new Point(tl, 0), true, true);
            g.LineTo(new Point(w - tr, 0), false, false);
            g.ArcTo(new Point(w, tr), new Size(tr, tr), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(w, h - br), false, false);
            g.ArcTo(new Point(w - br, h), new Size(br, br), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(bl, h), false, false);
            g.ArcTo(new Point(0, h - bl), new Size(bl, bl), 0, false, SweepDirection.Clockwise, false, false);
            g.LineTo(new Point(0, tl), false, false);
            g.ArcTo(new Point(tl, 0), new Size(tl, tl), 0, false, SweepDirection.Clockwise, false, false);
        }

        shape.Freeze();
        _body.Clip = shape;
    }

    public void Recolor()
    {
        Resources["Foreground"] = _text;
        Resources["SubtleForeground"] = _subtle;
        Color text = _text is SolidColorBrush { Color: var t } ? t : Colors.White;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (Settings.Instance.WidgetAutoContrast && hwnd != IntPtr.Zero && IsLoaded && GetWindowRect(hwnd, out Rect32 r))
        {
            var monitor = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
            double? wall = WidgetContrast.Wallpaper(new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), new Int32Rect(monitor.X, monitor.Y, monitor.Width, monitor.Height));
            if (wall is double back)
            {
                if (_glass.Visibility == Visibility.Visible)
                {
                    back -= (back - Math.Min(back, 0.45)) * (_glass.Model == "Lenso" ? _glass.Tone : 0);
                    back = WidgetContrast.Behind(new SolidColorBrush(_glass.Tint), back);
                }

                back = WidgetContrast.Behind(_card.Background, back);
                Color picked = WidgetContrast.Pick(text, back);
                if (picked != text)
                {
                    text = picked;
                    Resources["Foreground"] = new SolidColorBrush(text);
                    Resources["SubtleForeground"] = new SolidColorBrush(Color.FromArgb(0xC0, text.R, text.G, text.B));
                }
            }
        }

        Resources["WidgetTrack"] = new SolidColorBrush(Color.FromArgb(0x30, text.R, text.G, text.B));
    }

    private void ApplyLook(WidgetLook look)
    {
        UseGlass(null, 0);
        _card.Background = look.Background;
        _card.BorderBrush = look.Border;
        _card.BorderThickness = new Thickness(look.BorderWidth);
        _card.CornerRadius = new CornerRadius(look.Radius);
        _card.Effect = look.Glow is { } glow ? new DropShadowEffect { Color = glow, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.9 } : null;
        Resources["Foreground"] = look.Foreground;
        Resources["SubtleForeground"] = look.Subtle;
        if (look.Font != null)
        {
            Resources["BarFont"] = look.Font;
        }
        else
        {
            Resources.Remove("BarFont");
        }
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        UpdateBackdrop();
    }

    private void ApplyTheme(string name)
    {
        _theme = ThemeManager.ForWindow(name);
        Resources.MergedDictionaries.Add(_theme);
        foreach (string key in (string[])["Foreground", "SubtleForeground", "BarFont"])
        {
            Resources.Remove(key);
        }

        bool pills = TryFindResource("BarLayout") as string == "Dock";
        _card.Background = TryFindResource(pills ? "PillBackground" : "BarBackground") as Brush;
        _card.BorderBrush = TryFindResource("BarBorderBrush") as Brush;
        Thickness border = TryFindResource("BarBorderThickness") is Thickness t ? t : default;
        _card.BorderThickness = new Thickness(Math.Min(3, Math.Max(Math.Max(border.Left, border.Right), Math.Max(border.Top, border.Bottom))));
        double radius = pills
            ? (TryFindResource("PillRadius") is double pill ? pill : 16)
            : (TryFindResource("BarCornerRadius") is CornerRadius corner ? corner.TopLeft : 0);
        radius = Math.Max(radius, 6);
        _card.CornerRadius = new CornerRadius(radius);
        _card.Effect = null;

        string material = TryFindResource("BarMaterial") as string ?? "Solid";
        UseGlass(material is "Glass" or "Wallpaper" ? material : null, radius);
    }

    private void UseGlass(string? material, double radius)
    {
        _glass.Visibility = material == null ? Visibility.Collapsed : Visibility.Visible;
        if (material == null)
        {
            UpdateBackdrop();
            return;
        }

        _glass.CornerRadius = radius;
        if (material == "Glass")
        {
            _glass.UseThemeKeys();
            if (TryFindResource("GlassModel") is "Prism")
            {
                // Widgets carry text: keep the middle sharp and bend only the rim.
                _glass.Model = "Crystal";
                _glass.Refraction = 34;
                _glass.Bezel = 26;
                _glass.ColorSplit = 0.02;
                _glass.Frost = 4;
                _glass.Tint = Color.FromArgb(0x10, 0, 0, 0);
            }
        }
        else
        {
            _glass.Model = "Lenso";
            _glass.Refraction = 0;
            _glass.Bezel = 0.001;
            _glass.ColorSplit = 0;
            _glass.Highlight = 0;
            _glass.Tone = 0;
            _glass.Clarity = 0;
            _glass.Tint = Colors.Transparent;
            _glass.Frost = Math.Clamp((TryFindResource("WallpaperBlur") is double blur ? blur : 0) / 2, 0, 20);
        }

        _backdrop ??= new ScreenBackdrop(() => IsVisible);
        _glass.Backdrop = _backdrop;
        UpdateBackdrop();
    }

    private void UpdateBackdrop()
    {
        if (_backdrop == null)
        {
            return;
        }

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        bool active = _glass.Visibility == Visibility.Visible && !_paused && hwnd != IntPtr.Zero;
        if (active && GetWindowRect(hwnd, out Rect32 r))
        {
            const int pad = 48;
            // The window's own rectangle can lag a frame behind when its content grows (a longer lyric), which left the glass sized for the old, shorter window.
            double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            int width = ActualWidth > 0 ? (int)Math.Round(ActualWidth * scale) : r.Right - r.Left;
            int height = ActualHeight > 0 ? (int)Math.Round(ActualHeight * scale) : r.Bottom - r.Top;
            _backdrop.SetArea(new Int32Rect(r.Left - pad, r.Top - pad, width + 2 * pad, height + 2 * pad),
                GlassDebug ? new Point(-width - 2 * pad, 0) : default);
        }

        _backdrop.Running = active;
    }

    public void Attach()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, GetWindowLongPtr(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | (Typing ? 0 : WS_EX_NOACTIVATE));
        SetWindowLongPtr(hwnd, GWLP_HWNDPARENT, FindWindow("Progman", null));
    }

    private void Nudge(double step)
    {
        Rescale(_scale + step);
        KeepOnScreen();
        Remember();
    }

    private void Rescale(double scale)
    {
        _scale = Math.Clamp(scale, MinScale, MaxScale);
        _body.LayoutTransform = new ScaleTransform(_scale, _scale);
        // The glass sits 8 units inside the window, and those scale; keep the grip on its corner.
        _grip.Margin = new Thickness(0, 0, 8 * _scale + 2, 8 * _scale + 2);
        TextOptions.SetTextFormattingMode(this, _scale == 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal);
    }

    // Pulls the widget back so its whole window, and so its resize grip, is on screen.
    private void KeepOnScreen()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            double right = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth, bottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
            Left = Math.Max(SystemParameters.VirtualScreenLeft, Math.Min(Left, right - ActualWidth));
            Top = Math.Max(SystemParameters.VirtualScreenTop, Math.Min(Top, bottom - ActualHeight));
            Remember();
        });
    }

    private void Place()
    {
        var work = SystemParameters.WorkArea;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (Settings.Instance.WidgetPositions.TryGetValue(_key, out double[]? at) && at.Length >= 2
            && screen.Contains(new Point(at[0] + 40, at[1] + 40)))
        {
            Left = at[0];
            Top = at[1];
            return;
        }

        // Six to a column, then a new column to the left, so late widgets are not placed below the screen.
        Left = work.Right - ActualWidth - 16 - Index / 6 * 280;
        Top = work.Top + 16 + Index % 6 * 150;
        KeepOnScreen();
    }

    private void Remember()
    {
        var positions = new Dictionary<string, double[]>(Settings.Instance.WidgetPositions) { [_key] = [Left, Top, _scale] };
        Settings.Instance.WidgetPositions = positions;
    }

    private static ControlTemplate GripTemplate()
    {
        var dots = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
        dots.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M14,2 A1.5,1.5 0 1 1 14,5 A1.5,1.5 0 1 1 14,2 M14,8 A1.5,1.5 0 1 1 14,11 A1.5,1.5 0 1 1 14,8 M8,8 A1.5,1.5 0 1 1 8,11 A1.5,1.5 0 1 1 8,8 M14,13 A1.5,1.5 0 1 1 14,16 A1.5,1.5 0 1 1 14,13 M8,13 A1.5,1.5 0 1 1 8,16 A1.5,1.5 0 1 1 8,13 M2,13 A1.5,1.5 0 1 1 2,16 A1.5,1.5 0 1 1 2,13"));
        dots.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Foreground");
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        back.AppendChild(dots);
        return new ControlTemplate(typeof(Thumb)) { VisualTree = back };
    }

    private static Control? FindControl(DependencyObject? node)
    {
        while (node != null && node is not (ButtonBase or TextBoxBase or RangeBase))
        {
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return node as Control;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
