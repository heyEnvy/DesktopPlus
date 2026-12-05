using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using DuskBar.Config;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTray;
using ShellNotifyIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace DuskBar.Bar;

/// <summary>
/// The notification area: pinned icons inline, the rest behind a chevron. Mouse input is forwarded
/// to the owning app exactly as Explorer would, so app menus and flyouts behave normally.
/// Mouse forwarding adapted from RetroBar (Apache-2.0), see NOTICE.
/// </summary>
public sealed class TrayArea : UserControl
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private readonly ItemsControl _pinned = new() { Focusable = false };
    private readonly Button _chevron = new() { ToolTip = "Show hidden icons" };
    private readonly ItemsControl _hidden = new() { Focusable = false, MaxWidth = 4 * 36 };
    private readonly Popup _overflow;
    private NotificationArea? _area;
    private Taskbar? _host;

    public TrayArea()
    {
        _chevron.SetResourceReference(StyleProperty, "BarButtonStyle");
        _chevron.MinWidth = 24;
        var chevronGlyph = new TextBlock { Text = "", FontSize = 12 };
        chevronGlyph.SetResourceReference(StyleProperty, "GlyphStyle");
        _chevron.Content = chevronGlyph;
        _chevron.Click += (_, _) => _overflow!.IsOpen = !_overflow.IsOpen;

        _pinned.ItemsPanel = Panel(Orientation.Horizontal);
        _pinned.ItemTemplate = IconTemplate();
        _hidden.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        _hidden.ItemTemplate = IconTemplate();

        var popupPanel = new Border { Child = _hidden };
        popupPanel.SetResourceReference(StyleProperty, "PopupPanelStyle");
        _overflow = new Popup { Child = popupPanel, PlacementTarget = _chevron, AllowsTransparency = true, StaysOpen = false };

        _row.Children.Add(_chevron);
        _row.Children.Add(_pinned);
        Content = _row;
    }

    internal void Attach(NotificationArea area, Taskbar host)
    {
        _area = area;
        _host = host;
        _pinned.ItemsSource = area.PinnedIcons;
        _hidden.ItemsSource = area.UnpinnedIcons;
        ((INotifyCollectionChanged)area.UnpinnedIcons).CollectionChanged += Unpinned_CollectionChanged;
        Settings.Instance.PinnedTrayIcons.CollectionChanged += PinnedSetting_CollectionChanged;
        host.LocationChanged += (_, _) => SetTrayHost();
        host.SizeChanged += (_, _) => SetTrayHost();
        UpdateChevron();
    }

    internal void Detach()
    {
        if (_area != null)
        {
            ((INotifyCollectionChanged)_area.UnpinnedIcons).CollectionChanged -= Unpinned_CollectionChanged;
        }

        Settings.Instance.PinnedTrayIcons.CollectionChanged -= PinnedSetting_CollectionChanged;
    }

    private void Unpinned_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateChevron();

    private void PinnedSetting_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        _area?.SetPinnedIcons(Settings.Instance.PinnedTrayIcons.ToArray());

    private void UpdateChevron()
    {
        _chevron.Visibility = _area != null && !_area.UnpinnedIcons.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        _overflow.Placement = Settings.Instance.Edge switch
        {
            AppBarEdge.Top => PlacementMode.Bottom,
            AppBarEdge.Left => PlacementMode.Right,
            AppBarEdge.Right => PlacementMode.Left,
            _ => PlacementMode.Top,
        };
    }

    /// <summary>Tells apps where the tray is, so their menus and flyouts open next to it.</summary>
    private void SetTrayHost()
    {
        if (_host?.Screen.Primary == true && _area != null)
        {
            _area.SetTrayHostSizeData(new TrayHostSizeData { edge = (NativeMethods.ABEdge)_host.AppBarEdge, rc = _host.WindowRect });
        }
    }

    private static ItemsPanelTemplate Panel(Orientation orientation)
    {
        var factory = new FrameworkElementFactory(typeof(StackPanel));
        factory.SetValue(StackPanel.OrientationProperty, orientation);
        return new ItemsPanelTemplate(factory);
    }

    private DataTemplate IconTemplate() => new() { VisualTree = new FrameworkElementFactory(typeof(TrayIconView)) };

    internal void OnIconInteraction() => SetTrayHost();

    /// <summary>One tray icon.</summary>
    private sealed class TrayIconView : Border
    {
        private const int AppCommandVolumeDown = 0x90000;
        private const int AppCommandVolumeUp = 0xA0000;

        public TrayIconView()
        {
            Width = 32;
            Height = 32;
            Margin = new Thickness(1, 0, 1, 0);
            CornerRadius = new CornerRadius(4);
            Background = System.Windows.Media.Brushes.Transparent;
            var image = new Image { Width = 16, Height = 16 };
            image.SetBinding(Image.SourceProperty, new Binding(nameof(ShellNotifyIcon.Icon)));
            Child = image;
            SetBinding(ToolTipProperty, new Binding(nameof(ShellNotifyIcon.Title)));

            MouseEnter += (_, _) =>
            {
                SetResourceReference(BackgroundProperty, "ButtonHoverBackground");
                if (Icon == null)
                {
                    return;
                }

                // Apps call Shell_NotifyIconGetRect to place their flyouts; give them this icon's spot.
                Point location = PointToScreen(new Point(0, 0));
                double dpi = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
                Icon.Placement = new NativeMethods.Rect
                {
                    Left = (int)location.X,
                    Top = (int)location.Y,
                    Right = (int)(ActualWidth * dpi),
                    Bottom = (int)(ActualHeight * dpi),
                };
                Icon.IconMouseEnter(MouseHelper.GetCursorPositionParam());
            };
            MouseLeave += (_, _) =>
            {
                Background = System.Windows.Media.Brushes.Transparent;
                Icon?.IconMouseLeave(MouseHelper.GetCursorPositionParam());
            };
            MouseMove += (_, e) =>
            {
                e.Handled = true;
                Icon?.IconMouseMove(MouseHelper.GetCursorPositionParam());
            };
            MouseDown += OnMouseDown;
            MouseUp += OnMouseUp;
            PreviewMouseWheel += OnWheel;
        }

        private ShellNotifyIcon? Icon => DataContext as ShellNotifyIcon;

        private bool IsSystemIcon => Icon?.GUID.ToString() is NotificationArea.VOLUME_GUID or NotificationArea.NETWORK_GUID or NotificationArea.POWER_GUID;

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            FindHost()?.OnIconInteraction();
            if (e.ChangedButton != MouseButton.Left)
            {
                Icon?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ChangedButton == MouseButton.Left && IsSystemIcon && Settings.Instance.SystemIconsOpenQuickSettings)
            {
                // Wi-Fi, volume and battery open Windows 11 Quick Settings (Win+A).
                ShellHelper.ShowActionCenter();
                return;
            }

            if (e.ChangedButton == MouseButton.Left)
            {
                Icon?.IconMouseDown(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
            }

            Icon?.IconMouseUp(e.ChangedButton, MouseHelper.GetCursorPositionParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (Icon?.GUID.ToString() != NotificationArea.VOLUME_GUID)
            {
                return;
            }

            e.Handled = true;
            IntPtr hwnd = WindowHelper.FindWindowsTray(IntPtr.Zero);
            NativeMethods.SendMessage(hwnd, (int)NativeMethods.WM.APPCOMMAND, hwnd, (IntPtr)(e.Delta > 0 ? AppCommandVolumeUp : AppCommandVolumeDown));
        }

        private TrayArea? FindHost()
        {
            DependencyObject? node = this;
            while (node != null && node is not TrayArea)
            {
                node = System.Windows.Media.VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node);
            }

            return node as TrayArea;
        }
    }
}
