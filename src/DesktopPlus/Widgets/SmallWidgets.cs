using System.Globalization;
using System.Media;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DesktopPlus.Config;
using Forms = System.Windows.Forms;

namespace DesktopPlus.Widgets;

internal sealed class NetworkWidget : TickingWidget
{
    private readonly TextBlock _down = WidgetParts.Text(22, weight: FontWeights.SemiBold);
    private readonly TextBlock _up = WidgetParts.Text(14, subtle: true);
    private long _received = -1, _sent;
    private DateTime _at;

    public NetworkWidget() : base(TimeSpan.FromSeconds(2))
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "Network";
        Content = new StackPanel { Width = 200, Children = { title, _down, _up } };
        _down.Text = "↓ --";
    }

    protected override void Tick()
    {
        long received = 0, sent = 0;
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            {
                IPInterfaceStatistics stats = nic.GetIPStatistics();
                received += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }

        DateTime now = DateTime.UtcNow;
        if (_received >= 0)
        {
            double seconds = Math.Max((now - _at).TotalSeconds, 0.1);
            _down.Text = "↓ " + Rate(Math.Max(0, received - _received) / seconds);
            _up.Text = "↑ " + Rate(Math.Max(0, sent - _sent) / seconds);
        }

        (_received, _sent, _at) = (received, sent, now);
    }

    public static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 1024 * 1024 => $"{bytesPerSecond / 1024 / 1024:0.0} MB/s",
        >= 1024 => $"{bytesPerSecond / 1024:0} KB/s",
        _ => $"{bytesPerSecond:0} B/s",
    };
}

internal sealed class BatteryWidget : TickingWidget
{
    private readonly TextBlock _level = WidgetParts.Text(34, weight: FontWeights.Light);
    private readonly TextBlock _state = WidgetParts.Text(13, subtle: true);
    private readonly Border _fill;

    public BatteryWidget() : base(TimeSpan.FromSeconds(30))
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "Battery";
        Content = new StackPanel { Width = 200, Children = { title, _level, WidgetParts.Bar(out _fill, 200), _state } };
        _state.Margin = new Thickness(0, 6, 0, 0);
    }

    protected override void Tick()
    {
        Forms.PowerStatus power = Forms.SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1)
        {
            _level.Text = "--";
            _state.Text = "No battery";
            _fill.Width = 0;
            return;
        }

        _level.Text = $"{power.BatteryLifePercent:P0}";
        _fill.Width = 200 * power.BatteryLifePercent;
        bool plugged = power.PowerLineStatus == Forms.PowerLineStatus.Online;
        _state.Text = plugged
            ? power.BatteryLifePercent >= 0.995 ? "Plugged in, full" : "Charging"
            : power.BatteryLifeRemaining > 0 ? $"{TimeSpan.FromSeconds(power.BatteryLifeRemaining):h\\:mm} left" : "On battery";
    }
}

internal sealed class CalendarWidget : TickingWidget
{
    private readonly TextBlock _title = WidgetParts.Text(15, weight: FontWeights.SemiBold);
    private readonly UniformGrid _days = new() { Columns = 7 };
    private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _drawn;

    public CalendarWidget() : base(TimeSpan.FromMinutes(5))
    {
        var previous = WidgetParts.Button("‹", () => Show(_month.AddMonths(-1)));
        var next = WidgetParts.Button("›", () => Show(_month.AddMonths(1)));
        next.Margin = new Thickness(0);
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
        DockPanel.SetDock(next, Dock.Right);
        DockPanel.SetDock(previous, Dock.Right);
        header.Children.Add(next);
        header.Children.Add(previous);
        header.Children.Add(_title);
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.MouseLeftButtonUp += (_, _) => Show(DateTime.Today);
        Content = new StackPanel { Width = 238, Children = { header, _days } };
    }

    protected override void Tick()
    {
        if (_drawn != DateTime.Today)
        {
            Show(_month);
        }
    }

    private void Show(DateTime month)
    {
        _month = new DateTime(month.Year, month.Month, 1);
        _drawn = DateTime.Today;
        _title.Text = _month.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        _days.Children.Clear();
        DayOfWeek first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            var name = WidgetParts.Text(11, subtle: true);
            name.Text = CultureInfo.CurrentCulture.DateTimeFormat.ShortestDayNames[((int)first + i) % 7];
            name.HorizontalAlignment = HorizontalAlignment.Center;
            _days.Children.Add(name);
        }

        int lead = ((int)_month.DayOfWeek - (int)first + 7) % 7;
        for (int i = 0; i < lead; i++)
        {
            _days.Children.Add(new Border());
        }

        for (int day = 1; day <= DateTime.DaysInMonth(_month.Year, _month.Month); day++)
        {
            var number = WidgetParts.Text(13);
            number.Text = day.ToString(CultureInfo.CurrentCulture);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            number.VerticalAlignment = VerticalAlignment.Center;
            var cell = new Border { Height = 30, Width = 30, CornerRadius = new CornerRadius(15), Child = number };
            if (_month.AddDays(day - 1) == DateTime.Today)
            {
                cell.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                number.Foreground = Brushes.White;
                number.FontWeight = FontWeights.SemiBold;
            }

            _days.Children.Add(cell);
        }
    }
}

internal sealed class NotesWidget : ContentControl
{
    public NotesWidget()
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "Notes";
        var box = new TextBox
        {
            Text = Settings.Instance.NotesText,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.Wrap,
            Width = 240,
            MinHeight = 120,
            MaxHeight = 400,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Margin = new Thickness(0, 6, 0, 0),
        };
        box.SetResourceReference(Control.ForegroundProperty, "Foreground");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        box.SetResourceReference(Control.FontFamilyProperty, "BarFont");
        box.TextChanged += (_, _) => Settings.Instance.NotesText = box.Text;
        Content = new StackPanel { Children = { title, box } };
    }
}

internal sealed class PomodoroWidget : TickingWidget
{
    private readonly TextBlock _time = WidgetParts.Text(44, weight: FontWeights.Light);
    private readonly TextBlock _phase = WidgetParts.Text(13, subtle: true);
    private readonly Button _start;
    private bool _break;
    private DateTime? _ends;
    private TimeSpan _left;

    public PomodoroWidget() : base(TimeSpan.FromSeconds(1), pausable: false)
    {
        _start = WidgetParts.Button("Start", Toggle);
        var reset = WidgetParts.Button("Reset", () => Reset(false));
        var skip = WidgetParts.Button("Skip", () => Reset(!_break));
        Content = new StackPanel
        {
            Width = 210,
            Children = { _phase, _time, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0), Children = { _start, reset, skip } } },
        };
        Reset(false);
    }

    private static TimeSpan Length(bool rest) => TimeSpan.FromMinutes(rest ? Settings.Instance.PomodoroBreakMinutes : Settings.Instance.PomodoroMinutes);

    private void Toggle()
    {
        if (_ends is { } ends)
        {
            _left = ends - DateTime.UtcNow;
            _ends = null;
        }
        else
        {
            _ends = DateTime.UtcNow + _left;
        }

        Show();
    }

    private void Reset(bool rest)
    {
        _break = rest;
        _ends = null;
        _left = Length(rest);
        Show();
    }

    protected override void Tick()
    {
        if (_ends is { } ends && ends <= DateTime.UtcNow)
        {
            SystemSounds.Exclamation.Play();
            Reset(!_break);
            _ends = DateTime.UtcNow + _left;
        }

        Show();
    }

    private void Show()
    {
        TimeSpan left = _ends is { } ends ? ends - DateTime.UtcNow : _left;
        if (left < TimeSpan.Zero)
        {
            left = TimeSpan.Zero;
        }

        _time.Text = $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
        _phase.Text = _break ? "Break" : "Focus";
        _start.Content = _ends == null ? "Start" : "Pause";
    }
}
