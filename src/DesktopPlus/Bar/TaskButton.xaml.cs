using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Tasks;
using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Bar;

public partial class TaskButton : UserControl
{
    private const double MaxProgress = 65534;

    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _dragTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly HashSet<ApplicationWindow> _rectWindows = new();
    private TaskButtonModel? _model;

    public TaskButton()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as TaskButtonModel);
        Loaded += (_, _) => Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        Unloaded += (_, _) =>
        {
            Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
            Attach(null);
        };
        SizeChanged += (_, _) => UpdateProgress();
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (_model is { IsRunning: true } && Btn.IsMouseOver)
            {
                WindowPreview.Show(this, _model, Edge, sticky: false);
            }
        };
        _dragTimer.Tick += (_, _) =>
        {
            _dragTimer.Stop();
            if (_model?.Windows.Count == 1)
            {
                _model.Windows[0].BringToFront();
            }
            else if (_model is { IsRunning: true })
            {
                WindowPreview.Show(this, _model, Edge, sticky: true);
            }
        };
    }

    private static AppBarEdge Edge => Settings.Instance.Edge;

    internal void Magnify(double scale, FrameworkElement bar)
    {
        double size = IconHost.ActualWidth;
        double grow = (scale - 1) * size / 2;

        Vector slot = System.Windows.Media.VisualTreeHelper.GetOffset(IconHost);
        Point origin = Content.TranslatePoint(new Point(slot.X, slot.Y), bar);

        double room = Edge switch
        {
            AppBarEdge.Bottom => origin.Y,
            AppBarEdge.Top => bar.ActualHeight - origin.Y - size,
            AppBarEdge.Left => bar.ActualWidth - origin.X - size,
            _ => origin.X,
        };
        double shift = Math.Clamp(room - grow - 2, 0, grow);
        double x = Edge switch { AppBarEdge.Left => shift, AppBarEdge.Right => -shift, _ => 0 };
        double y = Edge switch { AppBarEdge.Top => shift, AppBarEdge.Bottom => -shift, _ => 0 };

        Animate(IconScale, System.Windows.Media.ScaleTransform.ScaleXProperty, scale);
        Animate(IconScale, System.Windows.Media.ScaleTransform.ScaleYProperty, scale);
        Animate(IconShift, System.Windows.Media.TranslateTransform.XProperty, x);
        Animate(IconShift, System.Windows.Media.TranslateTransform.YProperty, y);
    }

    private static readonly System.Windows.Media.Animation.IEasingFunction MagnifyEase =
        new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

    private static void Animate(System.Windows.Media.Animation.Animatable target, DependencyProperty property, double to)
    {
        if (!Config.Performance.Animations)
        {
            target.BeginAnimation(property, null);
            target.SetValue(property, to);
            return;
        }

        target.BeginAnimation(property, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(140)) { EasingFunction = MagnifyEase });
    }

    private void Attach(TaskButtonModel? model)
    {
        if (_model != null)
        {
            _model.PropertyChanged -= Model_PropertyChanged;
            foreach (ApplicationWindow w in _rectWindows)
            {
                w.GetButtonRect -= Window_GetButtonRect;
            }

            _rectWindows.Clear();
        }

        _model = model;
        if (_model != null)
        {
            _model.PropertyChanged += Model_PropertyChanged;
            UpdateVisuals();
        }
    }

    private void Model_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateVisuals();

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Settings.ShowLabels) or nameof(Settings.ShowProgress) or nameof(Settings.ShowBadges)
            or nameof(Settings.ShowFlashing) or nameof(Settings.Edge) or nameof(Settings.ShowThumbnails))
        {
            UpdateVisuals();
        }
    }

    private static readonly System.Windows.Media.Brush RunningBackground = Frozen(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0x1C, 0x80, 0x80, 0x80)));

    private static System.Windows.Media.Brush Frozen(System.Windows.Media.Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private void UpdateVisuals()
    {
        if (_model == null)
        {
            return;
        }

        Settings s = Settings.Instance;
        bool labels = s.ShowLabels && Edge is AppBarEdge.Top or AppBarEdge.Bottom;

        IconImage.Source = _model.Icon;
        OverlayImage.Source = s.ShowBadges ? _model.OverlayIcon : null;
        Label.Text = _model.Title;
        Label.Visibility = labels && _model.IsRunning ? Visibility.Visible : Visibility.Collapsed;
        Content.HorizontalAlignment = Label.Visibility == Visibility.Visible ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        if (Label.Visibility == Visibility.Visible)
        {
            Btn.SetResourceReference(WidthProperty, "LabeledButtonWidth");
        }
        else
        {
            Btn.ClearValue(WidthProperty);
        }

        Btn.ToolTip = s.ShowThumbnails && _model.IsRunning ? null : _model.Title;

        Indicator.Visibility = _model.IsRunning ? Visibility.Visible : Visibility.Hidden;
        Indicator.SetResourceReference(WidthProperty, _model.IsActive ? "ActiveIndicatorWidth" : "IndicatorWidth");
        Indicator.SetResourceReference(Border.BackgroundProperty, _model.IsActive ? "ActiveIndicatorBrush" : "IndicatorBrush");

        if (_model.IsFlashing && s.ShowFlashing && !_model.IsActive)
        {
            Btn.SetResourceReference(BackgroundProperty, "FlashBackground");
        }
        else if (_model.IsActive)
        {
            Btn.SetResourceReference(BackgroundProperty, "ButtonActiveBackground");
        }
        else if (_model.IsRunning)
        {
            Btn.Background = RunningBackground;
        }
        else
        {
            Btn.ClearValue(BackgroundProperty);
        }

        // Pinned but not open: dimmed, so open apps stand out.
        IconHost.Opacity = _model.IsRunning ? 1 : 0.55;

        UpdateProgress();
        TrackButtonRects();
    }

    private void UpdateProgress()
    {
        if (_model == null || !Settings.Instance.ShowProgress || _model.ProgressState == TBPFLAG.TBPF_NOPROGRESS)
        {
            Progress.Visibility = Visibility.Collapsed;
            return;
        }

        Progress.Visibility = Visibility.Visible;
        bool indeterminate = _model.ProgressState == TBPFLAG.TBPF_INDETERMINATE;
        double fraction = indeterminate ? 1 : Math.Clamp(_model.ProgressValue / MaxProgress, 0, 1);
        ProgressFill.Width = Math.Max(0, (Progress.ActualWidth > 0 ? Progress.ActualWidth : Btn.ActualWidth - 12) * fraction);
        ProgressFill.Opacity = indeterminate ? 0.5 : 1;
        ProgressFill.SetResourceReference(Border.BackgroundProperty, _model.ProgressState switch
        {
            TBPFLAG.TBPF_ERROR => "ProgressErrorBrush",
            TBPFLAG.TBPF_PAUSED => "ProgressPausedBrush",
            _ => "ProgressBrush",
        });
    }

    private void TrackButtonRects()
    {
        foreach (ApplicationWindow w in _model!.Windows)
        {
            if (_rectWindows.Add(w))
            {
                w.GetButtonRect += Window_GetButtonRect;
            }
        }
    }

    private void Window_GetButtonRect(ref ShortRect rect)
    {
        if (!IsVisible)
        {
            return;
        }

        Point topLeft = PointToScreen(new Point(0, 0));
        Point bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        rect.Left = (short)topLeft.X;
        rect.Top = (short)topLeft.Y;
        rect.Right = (short)bottomRight.X;
        rect.Bottom = (short)bottomRight.Y;
    }

    private void Btn_Click(object sender, RoutedEventArgs e)
    {
        if (_model == null)
        {
            return;
        }

        _hoverTimer.Stop();

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            Tasks.Apps.Launch(_model.LaunchPath, asAdmin: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && _model.Windows.Count > 1)
        {
            CycleWindows();
            return;
        }

        if (_model.Activate())
        {
            WindowPreview.Show(this, _model, Edge, sticky: true);
        }
        else
        {
            WindowPreview.CloseCurrent();
        }
    }

    internal static void Invoke(TaskButtonModel model, bool newInstance)
    {
        if (newInstance)
        {
            model.LaunchNew();
        }
        else if (model.Windows.Count > 1)
        {
            int active = model.Windows.ToList().FindIndex(w => w.State == ApplicationWindow.WindowState.Active);
            model.Windows[(active + 1) % model.Windows.Count].BringToFront();
        }
        else
        {
            model.Activate();
        }
    }

    private void CycleWindows() => Invoke(_model!, newInstance: false);

    private void Btn_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || _model == null)
        {
            return;
        }

        e.Handled = true;
        switch (Settings.Instance.MiddleClick)
        {
            case MiddleClickAction.NewWindow:
                _model.LaunchNew();
                break;
            case MiddleClickAction.CloseWindow when _model.Windows.Count == 1:
                _model.Windows[0].Close();
                break;
        }
    }

    private void Btn_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_model is { IsRunning: true } && Settings.Instance.ShowThumbnails || _model?.Windows.Count > 1)
        {
            _hoverTimer.Start();
        }
    }

    private void Btn_MouseLeave(object sender, MouseEventArgs e)
    {
        _hoverTimer.Stop();
        if (_model != null)
        {
            WindowPreview.AnchorLeft(_model);
        }
    }

    private void Btn_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_model == null)
        {
            e.Handled = true;
            return;
        }

        WindowPreview.CloseCurrent();
        ContextMenu menu = Btn.ContextMenu;
        menu.Items.Clear();

        string name = _model.AppName;
        menu.Items.Add(Item(string.IsNullOrWhiteSpace(name) ? "New window" : name, _model.LaunchNew, _model.Icon));
        menu.Items.Add(_model.IsPinned ? Item("Unpin from taskbar", _model.Unpin) : Item("Pin to taskbar", _model.Pin));

        if (_model.IsRunning)
        {
            menu.Items.Add(new Separator());
            if (Settings.Instance.ShowEndTask)
            {
                menu.Items.Add(Item("End task", _model.EndTask));
            }

            menu.Items.Add(Item(_model.Windows.Count > 1 ? "Close all windows" : "Close window", _model.CloseAll));
        }
    }

    internal static MenuItem Item(string header, Action action, System.Windows.Media.ImageSource? icon = null)
    {
        var item = new MenuItem { Header = header };
        if (icon != null)
        {
            item.Icon = new Image { Source = icon, Width = 16, Height = 16 };
        }

        item.Click += (_, _) => action();
        return item;
    }

    private const string PinFormat = "DesktopPlus.PinnedTask";
    private System.Windows.Point _pressed;

    private void Btn_PreviewMouseDown(object sender, MouseButtonEventArgs e) => _pressed = e.GetPosition(this);

    // Dragging a pinned button onto another pinned button moves it there; the pin order is the bar order.
    private void Btn_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _model?.PinPath is not { } pin)
        {
            return;
        }

        Vector moved = e.GetPosition(this) - _pressed;
        if (Math.Abs(moved.X) > SystemParameters.MinimumHorizontalDragDistance || Math.Abs(moved.Y) > SystemParameters.MinimumVerticalDragDistance)
        {
            DragDrop.DoDragDrop(Btn, new DataObject(PinFormat, pin), DragDropEffects.Move);
        }
    }

    private DragDropEffects EffectFor(DragEventArgs e) =>
        e.Data.GetDataPresent(PinFormat) ? (_model?.IsPinned == true ? DragDropEffects.Move : DragDropEffects.None)
        : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link
        : DragDropEffects.None;

    private void Btn_DragEnter(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(PinFormat))
        {
            _dragTimer.Start();
        }

        e.Effects = EffectFor(e);
    }

    private void Btn_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = EffectFor(e);
        e.Handled = true;
    }

    private void Btn_DragLeave(object sender, DragEventArgs e) => _dragTimer.Stop();

    private void Btn_Drop(object sender, DragEventArgs e)
    {
        _dragTimer.Stop();
        if (e.Data.GetData(PinFormat) is string from && _model?.PinPath is { } to)
        {
            var pins = Settings.Instance.Pinned;
            int a = pins.IndexOf(from), b = pins.IndexOf(to);
            if (a >= 0 && b >= 0 && a != b)
            {
                pins.Move(a, b);
            }

            return;
        }

        if (_model != null && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            Tasks.Apps.Launch(_model.LaunchPath, string.Join(" ", files.Select(f => $"\"{f}\"")));
        }
    }
}
