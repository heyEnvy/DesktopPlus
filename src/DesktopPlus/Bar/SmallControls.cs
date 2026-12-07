using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Input;
using DesktopPlus.Tasks;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DesktopPlus.Bar;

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

    protected void FitToWidth(UIElement inner, bool fit)
    {
        if (Content is Viewbox box)
        {
            box.Child = null;
        }

        if (fit)
        {
            MinWidth = 0;
        }
        else
        {
            ClearValue(MinWidthProperty);
        }

        Content = null;
        Content = fit ? new Viewbox { Child = inner, StretchDirection = StretchDirection.DownOnly } : inner;
    }

    protected static TextBlock Text(string styleKey, string text = "")
    {
        var block = new TextBlock { Text = text };
        block.SetResourceReference(StyleProperty, styleKey);
        return block;
    }
}

public sealed class ClockButton : BarButton
{
    private readonly TextBlock _time = Text("BarTextStyle");
    private readonly TextBlock _date = Text("BarTextStyle");
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly StackPanel _stack = new() { Margin = new Thickness(8, 0, 8, 0) };
    private bool _vertical;

    public bool Vertical
    {
        get => _vertical;
        set
        {
            if (_vertical == value)
            {
                return;
            }

            _vertical = value;
            var align = value ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            _time.HorizontalAlignment = _date.HorizontalAlignment = align;
            _stack.Margin = value ? new Thickness(2, 4, 2, 4) : new Thickness(8, 0, 8, 0);
            FitToWidth(_stack, value);
            Tick();
        }
    }

    public ClockButton()
    {
        _time.HorizontalAlignment = _date.HorizontalAlignment = HorizontalAlignment.Right;
        _stack.Children.Add(_time);
        _stack.Children.Add(_date);
        Content = _stack;

        _timer.Tick += (_, _) => Tick();
        Click += (_, _) => ShellHelper.ShowNotificationCenter();
        ContextMenu = new ContextMenu();
        ContextMenu.Items.Add(TaskButton.Item("Adjust date and time", () => Apps.Launch("ms-settings:dateandtime")));
        ContextMenu.Items.Add(TaskButton.Item("Notification settings", () => Apps.Launch("ms-settings:notifications")));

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

    internal static string CompactTime(string pattern) => ClockPatterns.AmPm().Replace(pattern, "").Trim();

    internal static string CompactDate(string pattern) => ClockPatterns.Year().Replace(pattern, "").Trim();

    private void Tick()
    {
        DateTime now = DateTime.Now;
        DateTimeFormatInfo format = CultureInfo.CurrentCulture.DateTimeFormat;
        bool seconds = Settings.Instance.ShowSeconds;

        seconds &= !_vertical;
        string time = seconds ? format.LongTimePattern : format.ShortTimePattern;
        string date = format.ShortDatePattern;
        if (_vertical)
        {
            time = CompactTime(time);
            date = CompactDate(date);
        }

        _time.Text = now.ToString(time);
        _date.Text = now.ToString(date);
        _date.Visibility = Settings.Instance.ShowDate ? Visibility.Visible : Visibility.Collapsed;

        long unit = (seconds ? TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(1)).Ticks;
        _timer.Interval = TimeSpan.FromTicks(unit - now.Ticks % unit) + TimeSpan.FromMilliseconds(20);
        if (IsVisible)
        {
            _timer.Start();
        }
    }
}

internal static partial class ClockPatterns
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\s*t+\s*")]
    internal static partial System.Text.RegularExpressions.Regex AmPm();

    [System.Text.RegularExpressions.GeneratedRegex(@"[^dM]*y+[^dM]*")]
    internal static partial System.Text.RegularExpressions.Regex Year();
}

public sealed class LanguageIndicator : BarButton
{
    private readonly TextBlock _label = Text("BarTextStyle");
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };

    private bool _vertical;

    public bool Vertical
    {
        set
        {
            if (_vertical != value)
            {
                _vertical = value;
                FitToWidth(_label, value);
            }
        }
    }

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
