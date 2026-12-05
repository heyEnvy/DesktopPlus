using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DuskBar.Config;
using DuskBar.Tasks;
using ManagedShell.AppBar;
using ManagedShell.WindowsTasks;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Bar;

/// <summary>
/// The popup above a task button: live DWM thumbnails (or a title list when thumbnails are off).
/// Hover opens it and leaving closes it; a click on a multi-window button opens it "sticky".
/// Only one is open at a time.
/// </summary>
internal sealed class WindowPreview
{
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    private static WindowPreview? _current;

    private readonly FrameworkElement _anchor;
    private readonly TaskButtonModel _model;
    private readonly AppBarEdge _edge;
    private readonly Popup _popup;
    private readonly DispatcherTimer _leaveTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly List<(IntPtr Thumb, FrameworkElement Host)> _thumbs = new();

    private WindowPreview(FrameworkElement anchor, TaskButtonModel model, AppBarEdge edge, bool sticky)
    {
        _anchor = anchor;
        _model = model;
        _edge = edge;
        _popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = Place,
            // Layered (transparent) windows can't host DWM thumbnails; Windows 11 rounds the corners instead.
            AllowsTransparency = false,
            StaysOpen = !sticky,
            Focusable = false,
        };
        _popup.Opened += (_, _) => OnOpened();
        _popup.Closed += (_, _) => OnClosed();
        _leaveTimer.Tick += (_, _) =>
        {
            if (!_anchor.IsMouseOver && !(_popup.Child?.IsMouseOver ?? false) && _popup.StaysOpen)
            {
                Close();
            }
        };
        _model.Windows.CollectionChanged += Windows_CollectionChanged;
        _popup.Child = BuildContent();
    }

    public static bool IsOpenFor(TaskButtonModel model) => _current?._model == model;

    public static void Show(FrameworkElement anchor, TaskButtonModel model, AppBarEdge edge, bool sticky)
    {
        if (_current?._model == model && (!sticky || !_current._popup.StaysOpen))
        {
            return;
        }

        _current?.Close();
        if (model.Windows.Count == 0)
        {
            return;
        }

        _current = new WindowPreview(anchor, model, edge, sticky);
        _current._popup.IsOpen = true;
    }

    public static void CloseCurrent() => _current?.Close();

    /// <summary>Hover left the button: close soon unless the pointer moved into the popup.</summary>
    public static void AnchorLeft(TaskButtonModel model)
    {
        if (_current?._model == model)
        {
            _current._leaveTimer.Start();
        }
    }

    private void Close()
    {
        _popup.IsOpen = false;
    }

    private void OnClosed()
    {
        _leaveTimer.Stop();
        UnregisterThumbs();
        _model.Windows.CollectionChanged -= Windows_CollectionChanged;
        if (_current == this)
        {
            _current = null;
        }
    }

    private void Windows_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_model.Windows.Count == 0)
        {
            Close();
            return;
        }

        UnregisterThumbs();
        _popup.Child = BuildContent();
        _popup.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RegisterThumbs);
    }

    private void OnOpened()
    {
        if (PresentationSource.FromVisual(_popup.Child) is HwndSource source)
        {
            int round = DWMWCP_ROUND;
            DwmSetWindowAttribute(source.Handle, (DWMWINDOWATTRIBUTE)DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
        }

        _popup.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, RegisterThumbs);
    }

    private UIElement BuildContent()
    {
        bool vertical = _edge is AppBarEdge.Left or AppBarEdge.Right;
        bool thumbnails = Settings.Instance.ShowThumbnails;
        var list = new StackPanel { Orientation = vertical || !thumbnails ? Orientation.Vertical : Orientation.Horizontal };

        foreach (ApplicationWindow window in _model.Windows)
        {
            list.Children.Add(BuildItem(window, thumbnails));
        }

        var panel = new Border { Child = list };
        panel.SetResourceReference(FrameworkElement.StyleProperty, "PopupPanelStyle");
        panel.MouseLeave += (_, _) => _leaveTimer.Start();
        return panel;
    }

    private FrameworkElement BuildItem(ApplicationWindow window, bool thumbnails)
    {
        var icon = new Image { Width = 16, Height = 16, Source = window.Icon, Margin = new Thickness(0, 0, 8, 0) };
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        title.SetBinding(TextBlock.TextProperty, new Binding(nameof(ApplicationWindow.Title)) { Source = window, Mode = BindingMode.OneWay });

        var close = new Button { Content = new TextBlock { Text = "", FontSize = 10 }, Padding = new Thickness(6), ToolTip = "Close window" };
        close.SetResourceReference(FrameworkElement.StyleProperty, "PopupItemStyle");
        ((TextBlock)close.Content).SetResourceReference(FrameworkElement.StyleProperty, "GlyphStyle");
        close.Click += (_, e) =>
        {
            window.Close();
            e.Handled = true;
        };

        var header = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(icon);
        header.Children.Add(title);

        var body = new StackPanel();
        body.Children.Add(header);

        double width = Theme("ThumbnailWidth", 200.0);
        if (thumbnails)
        {
            // Placeholder the DWM thumbnail is drawn over.
            var host = new Border { Width = width, Height = Theme("ThumbnailHeight", 120.0), Margin = new Thickness(0, 6, 0, 0), Tag = window };
            body.Children.Add(host);
        }

        var item = new Button { Content = body, Width = thumbnails ? width + 16 : 280, Margin = new Thickness(2) };
        item.SetResourceReference(FrameworkElement.StyleProperty, "PopupItemStyle");
        item.Click += (_, _) =>
        {
            window.BringToFront();
            Close();
        };
        item.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                window.Close();
                e.Handled = true;
            }
        };
        return item;
    }

    private void RegisterThumbs()
    {
        if (!_popup.IsOpen || PresentationSource.FromVisual(_popup.Child) is not HwndSource source)
        {
            return;
        }

        double dpi = source.CompositionTarget.TransformToDevice.M11;
        foreach (Border host in FindHosts(_popup.Child))
        {
            var window = (ApplicationWindow)host.Tag;
            if (DwmRegisterThumbnail(source.Handle, window.Handle, out IntPtr thumb) != 0)
            {
                continue;
            }

            _thumbs.Add((thumb, host));
            DwmQueryThumbnailSourceSize(thumb, out PSIZE size);
            Point origin = host.TransformToAncestor((Visual)_popup.Child).Transform(new Point(0, 0));

            // Fit the window into the placeholder keeping its aspect ratio, centered.
            double boxW = host.ActualWidth * dpi, boxH = host.ActualHeight * dpi;
            double scale = size.x > 0 && size.y > 0 ? Math.Min(1, Math.Min(boxW / size.x, boxH / size.y)) : 1;
            double w = size.x * scale, h = size.y * scale;
            int left = (int)(origin.X * dpi + (boxW - w) / 2), top = (int)(origin.Y * dpi + (boxH - h) / 2);

            var props = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = DWM_TNP_VISIBLE | DWM_TNP_RECTDESTINATION | DWM_TNP_OPACITY | DWM_TNP_SOURCECLIENTAREAONLY,
                fVisible = true,
                opacity = 255,
                fSourceClientAreaOnly = false,
                rcDestination = new ManagedShell.Interop.NativeMethods.Rect(left, top, left + (int)w, top + (int)h),
            };
            DwmUpdateThumbnailProperties(thumb, ref props);
        }
    }

    private void UnregisterThumbs()
    {
        foreach (var (thumb, _) in _thumbs)
        {
            DwmUnregisterThumbnail(thumb);
        }

        _thumbs.Clear();
    }

    private static IEnumerable<Border> FindHosts(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is Border { Tag: ApplicationWindow } host)
            {
                yield return host;
            }

            foreach (Border nested in FindHosts(child))
            {
                yield return nested;
            }
        }
    }

    // Centers the popup on the button, on the side away from the screen edge, with a small gap.
    private CustomPopupPlacement[] Place(Size popup, Size target, Point offset)
    {
        const double gap = 8;
        Point p = _edge switch
        {
            AppBarEdge.Top => new Point((target.Width - popup.Width) / 2, target.Height + gap),
            AppBarEdge.Left => new Point(target.Width + gap, (target.Height - popup.Height) / 2),
            AppBarEdge.Right => new Point(-popup.Width - gap, (target.Height - popup.Height) / 2),
            _ => new Point((target.Width - popup.Width) / 2, -popup.Height - gap),
        };
        return [new CustomPopupPlacement(p, PopupPrimaryAxis.None)];
    }

    private static double Theme(string key, double fallback) => Themes.ThemeManager.Get(key, fallback);
}
