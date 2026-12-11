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
    private readonly bool _bare;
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

    /// <param name="bare">Only the content, with no card, glass, padding, text shadow or shape clip: for a photo that draws its own corners and shadow.</param>
    public DesktopWidget(string key, UIElement content, bool bare = false)
    {
        _key = key;
        _bare = bare;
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
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Animated); // unsnapped glyphs: smooth edges instead of pixel-stepped ones

        _card = new Border { Child = content, Padding = bare ? new Thickness(0) : new Thickness(18, 16, 18, 16) };
        var shade = new Border { Padding = _card.Padding, IsHitTestVisible = false };
        if (content is FrameworkElement element && !bare)
        {
            // On a canvas the copy takes no room: sized in the layout, it held the card at its tallest and the card never shrank back.
            shade.Child = new Canvas { Children = { TextShadow.Layer(element) } };
        }

        _body = new Grid { Margin = new Thickness(bare ? 0 : 8), Children = { _glass, shade, _card } };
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
        SourceInitialized += (_, _) =>
        {
            Attach();
            (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(KeepBottom);
        };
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
        if (_bare)
        {
            _card.Background = null;
            _card.BorderBrush = null;
            _card.BorderThickness = default;
            _card.Effect = null;
        }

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
        if (_bare || w <= 0 || h <= 0)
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

    public event Action? Recolored;

    public void Recolor()
    {
        Resources["Foreground"] = _text;
        Resources["SubtleForeground"] = _subtle;
        Color text = BaseText;
        if (PickText(null) is { } picked && picked != text)
        {
            text = picked;
            Resources["Foreground"] = new SolidColorBrush(text);
            Resources["SubtleForeground"] = new SolidColorBrush(Color.FromArgb(0xC0, text.R, text.G, text.B));
        }

        Resources["WidgetTrack"] = new SolidColorBrush(Color.FromArgb(0x30, text.R, text.G, text.B));
        Recolored?.Invoke();
    }

    private Color BaseText => _text is SolidColorBrush { Color: var t } ? t : Colors.White;

    // The text color that reads best over the wallpaper behind the whole widget, or just behind one part of it.
    // Null when auto contrast is off or the wallpaper can't be read.
    public Color? PickText(FrameworkElement? part)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (!Settings.Instance.WidgetAutoContrast || hwnd == IntPtr.Zero || !IsLoaded || !GetWindowRect(hwnd, out Rect32 r))
        {
            return null;
        }

        Int32Rect area = new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        if (part is { IsVisible: true, ActualWidth: > 0 })
        {
            Point from = part.PointToScreen(new Point(0, 0)), to = part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight));
            area = new Int32Rect((int)from.X, (int)from.Y, Math.Max(1, (int)(to.X - from.X)), Math.Max(1, (int)(to.Y - from.Y)));
        }

        var monitor = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
        if (WidgetContrast.Wallpaper(area, new Int32Rect(monitor.X, monitor.Y, monitor.Width, monitor.Height)) is not { } back)
        {
            return null;
        }

        if (_glass.Visibility == Visibility.Visible)
        {
            double tone = _glass.Model == "Lenso" ? _glass.Tone : 0;
            back = (back.Low - (back.Low - Math.Min(back.Low, 0.45)) * tone, back.Mid - (back.Mid - Math.Min(back.Mid, 0.45)) * tone, back.High - (back.High - Math.Min(back.High, 0.45)) * tone);
            back = WidgetContrast.Behind(new SolidColorBrush(_glass.Tint), back);
        }

        back = WidgetContrast.Behind(_card.Background, back);
        return WidgetContrast.Pick(BaseText, back);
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
        material = _bare ? null : material;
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

        // A widget sits right on the desktop, so an unblurred wallpaper pane needs no copy of it: the desktop itself shows through.
        _glass.SeeThrough = material == "Wallpaper" && _glass.Frost == 0;
        if (_glass.SeeThrough)
        {
            _glass.Backdrop = null;
            _backdrop?.Dispose();
            _backdrop = null;
            return;
        }

        // Crystal glass shows the real wallpaper through its middle, so its rim can sample a 30 fps copy of a live wallpaper.
        bool slow = _glass.Model == "Crystal";
        if (_backdrop != null && _backdrop.SlowVideo != slow)
        {
            _backdrop.Dispose();
            _backdrop = null;
        }

        _backdrop ??= new ScreenBackdrop(() => IsVisible) { SlowVideo = slow };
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

    // Being owned by the desktop is not enough: clicking a widget (or anything that activates it) raises it above your apps.
    // Whenever Windows is about to change the z-order, ask for the very bottom instead.
    private static IntPtr KeepBottom(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_WINDOWPOSCHANGING = 0x0046;
        const uint SWP_NOZORDER = 0x0004;
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var pos = System.Runtime.InteropServices.Marshal.PtrToStructure<WindowPos>(lParam);
            if ((pos.Flags & SWP_NOZORDER) == 0)
            {
                pos.InsertAfter = 1; // HWND_BOTTOM
                System.Runtime.InteropServices.Marshal.StructureToPtr(pos, lParam, false);
            }
        }

        return IntPtr.Zero;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WindowPos
    {
        public IntPtr Hwnd, InsertAfter;
        public int X, Y, Cx, Cy;
        public uint Flags;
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
