using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopPlus.Bar;

internal sealed class LevelPopup : Window
{
    private static LevelPopup? _shown;
    private static int _brightnessPending;
    private static bool _brightnessBusy;

    private readonly TextBlock _label = new() { FontSize = 13, Margin = new Thickness(0, 0, 0, 8) };
    private readonly Border _fill = new() { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
    private readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(1.2) };

    private LevelPopup()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        SetResourceReference(ForegroundProperty, "Foreground");
        SetResourceReference(FontFamilyProperty, "BarFont");
        _fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var track = new Border { Width = 180, Height = 6, CornerRadius = new CornerRadius(3), Child = _fill, Background = new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)) };
        var card = new Border { Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(8), BorderThickness = new Thickness(1), Child = new StackPanel { Children = { _label, track } } };
        card.SetResourceReference(Border.BackgroundProperty, "PopupBackground");
        card.SetResourceReference(Border.BorderBrushProperty, "PopupBorderBrush");
        card.SetResourceReference(Border.CornerRadiusProperty, "PopupCornerRadius");
        Content = card;
        _hide.Tick += (_, _) =>
        {
            _hide.Stop();
            Hide();
        };
        SourceInitialized += (_, _) =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(hwnd, -20, (IntPtr)((long)GetWindowLongPtr(hwnd, -20) | 0x08000000 | 0x80 | 0x20));
        };
    }

    public static void Volume(MouseWheelEventArgs e, Taskbar bar)
    {
        e.Handled = true;
        if (SystemLevels.ChangeVolume(e.Delta > 0 ? 0.02f : -0.02f) is float level)
        {
            Show("Volume", level, bar);
        }
    }

    public static void Brightness(MouseWheelEventArgs e, Taskbar bar)
    {
        e.Handled = true;
        Interlocked.Add(ref _brightnessPending, e.Delta > 0 ? 5 : -5);
        if (_brightnessBusy)
        {
            return;
        }

        IntPtr monitor = MonitorFromWindow(new WindowInteropHelper(bar).Handle, 2);
        _brightnessBusy = true;
        // DDC/CI is slow, so keep it off the UI thread.
        Task.Run(() =>
        {
            int? level = null;
            while (Interlocked.Exchange(ref _brightnessPending, 0) is int delta and not 0)
            {
                level = SystemLevels.ChangeBrightness(monitor, delta) ?? level;
            }

            bar.Dispatcher.BeginInvoke(() =>
            {
                _brightnessBusy = false;
                Show(level is int ? "Brightness" : "This display doesn't let apps change brightness", level / 100.0, bar);
            });
        });
    }

    private static void Show(string what, double? level, Taskbar bar)
    {
        _shown ??= new LevelPopup();
        LevelPopup popup = _shown;
        popup._label.Text = level is double value ? $"{what}  {Math.Round(value * 100)}" : what;
        popup._fill.Width = 180 * (level ?? 0);
        popup.Show();
        popup.UpdateLayout();

        Point mouse = bar.PointToScreen(Mouse.GetPosition(bar));
        Matrix toDip = PresentationSource.FromVisual(bar)?.CompositionTarget.TransformFromDevice ?? Matrix.Identity;
        Point at = toDip.Transform(mouse);
        Rect bounds = new(bar.Left, bar.Top, bar.ActualWidth, bar.ActualHeight);
        Rect screen = SystemParameters.WorkArea;
        if (bounds.Height > bounds.Width)
        {
            popup.Left = bounds.Left > screen.Left + screen.Width / 2 ? bounds.Left - popup.ActualWidth : bounds.Right;
            popup.Top = at.Y - popup.ActualHeight / 2;
        }
        else
        {
            popup.Left = Math.Max(bounds.Left, at.X - popup.ActualWidth / 2);
            popup.Top = bounds.Top > screen.Top + screen.Height / 2 ? bounds.Top - popup.ActualHeight : bounds.Bottom;
        }

        popup._hide.Stop();
        popup._hide.Start();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
}
