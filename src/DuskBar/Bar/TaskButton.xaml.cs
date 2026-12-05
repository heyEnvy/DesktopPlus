using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DuskBar.Config;
using DuskBar.Tasks;
using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Bar;

/// <summary>Draws a <see cref="TaskButtonModel"/> and turns mouse input into its actions.</summary>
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

    /// <summary>
    /// Grows the icon by <paramref name="scale"/> away from the screen edge, as far as the bar has room
    /// (the bar window clips anything outside it).
    /// </summary>
    internal void Magnify(double scale, FrameworkElement bar, bool animate)
    {
        double size = IconHost.ActualWidth;
        double grow = (scale - 1) * size / 2;
        Point origin = IconHost.TranslatePoint(new Point(0, 0), bar);

        // Room between the icon and the bar's far side, so it grows away from the screen edge.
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

        Animate(IconScale, System.Windows.Media.ScaleTransform.ScaleXProperty, scale, animate);
        Animate(IconScale, System.Windows.Media.ScaleTransform.ScaleYProperty, scale, animate);
        Animate(IconShift, System.Windows.Media.TranslateTransform.XProperty, x, animate);
        Animate(IconShift, System.Windows.Media.TranslateTransform.YProperty, y, animate);
    }

    private static void Animate(System.Windows.Media.Animation.Animatable target, DependencyProperty property, double to, bool animate)
    {
        if (animate)
        {
            target.BeginAnimation(property, new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            });
        }
        else
        {
            target.BeginAnimation(property, null);
            target.SetValue(property, to);
        }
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

        // Thumbnails replace the tooltip for running apps.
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
        else
        {
            Btn.ClearValue(BackgroundProperty);
        }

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

    // Windows asks the taskbar where a window's button is, to aim the minimize animation.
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

    /// <summary>Win+number and keyboard use: same as a click.</summary>
    internal static void Invoke(TaskButtonModel model, bool newInstance)
    {
        if (newInstance)
        {
            model.LaunchNew();
        }
        else if (model.Windows.Count > 1)
        {
            // Repeated Win+number cycles through the app's windows.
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

    private void Btn_DragEnter(object sender, DragEventArgs e)
    {
        _dragTimer.Start();
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
    }

    private void Btn_DragLeave(object sender, DragEventArgs e) => _dragTimer.Stop();

    // Dropping files on a button opens them with that app, like the Windows taskbar.
    private void Btn_Drop(object sender, DragEventArgs e)
    {
        _dragTimer.Stop();
        if (_model != null && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
        {
            Tasks.Apps.Launch(_model.LaunchPath, string.Join(" ", files.Select(f => $"\"{f}\"")));
        }
    }
}
