using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DuskBar.Config;
using DuskBar.Input;
using DuskBar.Tasks;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DuskBar.Bar;

/// <summary>Base for the small bar buttons: themed button chrome, created in code.</summary>
public abstract class BarButton : Button
{
    protected BarButton()
    {
        SetResourceReference(StyleProperty, "BarButtonStyle");
        IsVisibleChanged += (_, _) => OnVisibilityChanged(IsVisible);
    }

    protected virtual void OnVisibilityChanged(bool visible)
    {
    }

    protected static TextBlock Text(string styleKey, string text = "")
    {
        var block = new TextBlock { Text = text };
        block.SetResourceReference(StyleProperty, styleKey);
        return block;
    }
}

/// <summary>Time and date. Click opens the Windows notification center and calendar.</summary>
public sealed class ClockButton : BarButton
{
    private readonly TextBlock _time = Text("BarTextStyle");
    private readonly TextBlock _date = Text("BarTextStyle");
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);

    public ClockButton()
    {
        _time.HorizontalAlignment = _date.HorizontalAlignment = HorizontalAlignment.Right;
        var stack = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
        stack.Children.Add(_time);
        stack.Children.Add(_date);
        Content = stack;

        _timer.Tick += (_, _) => Tick();
        Click += (_, _) => ShellHelper.ShowNotificationCenter();
        ContextMenu = new ContextMenu();
        ContextMenu.Items.Add(TaskButton.Item("Adjust date and time", () => Apps.Launch("ms-settings:dateandtime")));
        ContextMenu.Items.Add(TaskButton.Item("Notification settings", () => Apps.Launch("ms-settings:notifications")));
        // Subscribe only while on a bar, so closed bars don't stay rooted by the static Settings.
        Loaded += (_, _) => Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        Unloaded += (_, _) => Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        ToolTipOpening += (_, _) => ToolTip = DateTime.Now.ToString("D", CultureInfo.CurrentCulture);
        ToolTip = "";
    }

    private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Settings.ShowDate) or nameof(Settings.ShowSeconds))
        {
            Tick();
        }
    }

    // Runs only while visible: behind a fullscreen game the bar content is hidden and the timer stops.
    protected override void OnVisibilityChanged(bool visible)
    {
        if (visible)
        {
            Tick();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void Tick()
    {
        DateTime now = DateTime.Now;
        DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
        bool seconds = Settings.Instance.ShowSeconds;

        _time.Text = now.ToString(seconds ? format.LongTimePattern : format.ShortTimePattern);
        _date.Text = now.ToString(format.ShortDatePattern);
        _date.Visibility = Settings.Instance.ShowDate ? Visibility.Visible : Visibility.Collapsed;

        // Wake exactly at the next second or minute boundary instead of polling.
        long unit = (seconds ? TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(1)).Ticks;
        _timer.Interval = TimeSpan.FromTicks(unit - now.Ticks % unit) + TimeSpan.FromMilliseconds(20);
        if (IsVisible)
        {
            _timer.Start();
        }
    }
}

/// <summary>Input language (ENG, ...). Shown only when more than one layout is installed. Click = Win+Space.</summary>
public sealed class LanguageIndicator : BarButton
{
    private readonly TextBlock _label = Text("BarTextStyle");
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };

    public LanguageIndicator()
    {
        _label.Margin = new Thickness(6, 0, 6, 0);
        Content = _label;
        _timer.Tick += (_, _) => Refresh();
        Click += (_, _) => ShellKeys.Send(ShellKeys.LWin, ShellKeys.Space);
    }

    protected override void OnVisibilityChanged(bool visible)
    {
        if (visible)
        {
            Refresh();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void Refresh()
    {
        try
        {
            var layout = KeyboardLayoutHelper.GetKeyboardLayout();
            _label.Text = layout.ThreeLetterName;
            ToolTip = layout.NativeName;
            bool several = KeyboardLayoutHelper.GetKeyboardLayoutList().Count > 1;
            // Shrink to nothing rather than collapse, so the timer keeps watching for a second layout.
            _label.Visibility = several ? Visibility.Visible : Visibility.Collapsed;
            MinWidth = several ? 36 : 0;
            Width = several ? double.NaN : 0;
            if (several)
            {
                ClearValue(MarginProperty);
            }
            else
            {
                Margin = new Thickness(0);
            }
        }
        catch (CultureNotFoundException)
        {
            _label.Text = "";
        }
    }
}

/// <summary>Thin strip at the end of the bar. Click toggles the desktop; optional hover peek.</summary>
public sealed class ShowDesktopButton : BarButton
{
    private const int ToggleDesktopCommand = 407;
    private Taskbar? _host;

    public ShowDesktopButton()
    {
        MinWidth = 0;
        Width = 10;
        Margin = new Thickness(4, 0, 0, 0);
        BorderBrush = null;
        ToolTip = "Show desktop";
        Click += (_, _) => NativeMethods.SendMessage(WindowHelper.FindWindowsTray(IntPtr.Zero), (int)NativeMethods.WM.COMMAND, (IntPtr)ToggleDesktopCommand, IntPtr.Zero);
        MouseEnter += (_, _) => Peek(true);
        MouseLeave += (_, _) => Peek(false);
        var border = new Border { Width = 1, Margin = new Thickness(0, 12, 0, 12), HorizontalAlignment = HorizontalAlignment.Left };
        border.SetResourceReference(Border.BackgroundProperty, "BarBorderBrush");
        Content = border;
    }

    internal void Attach(Taskbar host) => _host = host;

    internal void Detach()
    {
        Peek(false);
        _host = null;
    }

    private void Peek(bool on)
    {
        if (!Settings.Instance.PeekDesktop || _host == null)
        {
            return;
        }

        NativeMethods.DwmActivateLivePreview((uint)(on ? 1 : 0), _host.Handle, IntPtr.Zero, NativeMethods.AeroPeekType.Desktop, IntPtr.Zero);
    }
}
