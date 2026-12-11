using System.Globalization;
using System.Media;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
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

/// <summary>Free space on each local drive, with a bar for how full it is. Click a drive to open it.</summary>
internal sealed class StorageWidget : TickingWidget
{
    private const double RowWidth = 220;
    private readonly StackPanel _rows = new();

    public StorageWidget() : base(TimeSpan.FromMinutes(1))
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "Storage";
        Content = new StackPanel { Width = RowWidth, Children = { title, _rows } };
    }

    protected override void Tick()
    {
        _rows.Children.Clear();
        // Network and optical drives are skipped: asking an offline share or an empty tray can hang for seconds.
        foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady))
        {
            long total = drive.TotalSize, free = drive.AvailableFreeSpace;
            if (total <= 0)
            {
                continue;
            }

            var name = WidgetParts.Text(13, weight: FontWeights.SemiBold);
            name.Text = drive.Name.TrimEnd('\\') + (drive.VolumeLabel is { Length: > 0 } label ? $"  {label}" : "");
            var space = WidgetParts.Text(12, subtle: true);
            space.Text = $"{Size(free)} free of {Size(total)}";
            space.HorizontalAlignment = HorizontalAlignment.Right;
            var line = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(space, Dock.Right);
            line.Children.Add(space);
            line.Children.Add(name);

            Border bar = WidgetParts.Bar(out Border fill, RowWidth);
            fill.Width = RowWidth * (total - free) / total;
            string root = drive.RootDirectory.FullName;
            Button row = WidgetParts.Plain(new StackPanel { Children = { line, bar } }, () => Tasks.Apps.OpenFolder(root), $"Open {drive.Name}");
            row.Margin = new Thickness(0, 10, 0, 0);
            _rows.Children.Add(row);
        }
    }

    public static string Size(long bytes) => bytes switch
    {
        >= 1L << 40 => $"{bytes / (double)(1L << 40):0.0} TB",
        >= 100L << 30 => $"{bytes / (double)(1L << 30):0} GB",
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        _ => $"{bytes / (double)(1L << 20):0} MB",
    };
}

/// <summary>This month, with today marked and events and goals highlighted in their own color. Click a day to add or remove them.</summary>
internal sealed class CalendarWidget : TickingWidget
{
    public static readonly string[] Palette = ["#FF5C5C", "#FF9F43", "#FFD93D", "#4ADE80", "#22D3EE", "#4C8DFF", "#A78BFA", "#F472B6"];

    private readonly TextBlock _title = WidgetParts.Text(15, weight: FontWeights.SemiBold);
    private readonly UniformGrid _days = new() { Columns = 7 };
    private readonly StackPanel _editor = new() { Margin = new Thickness(0, 10, 0, 0) };
    private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _drawn;
    private DateOnly? _open;
    private bool _focusEntry;
    // The last kind and color picked, so adding several in a row needs no re-picking.
    private static CalendarMark _kind = CalendarMark.Event;
    private static string _color = Palette[5];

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
        Content = new StackPanel { Width = 238, Children = { header, _days, _editor } };
        Loaded += (_, _) => Settings.Instance.PropertyChanged += Changed;
        Unloaded += (_, _) => Settings.Instance.PropertyChanged -= Changed;
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Settings.CalendarEntries))
        {
            Show(_month);
        }
    }

    private static List<CalendarEntry> On(DateOnly date) => [.. Settings.Instance.CalendarEntries.Where(e => e.Date == date)];

    private void Open(DateOnly date)
    {
        _open = _open == date ? null : date;
        _focusEntry = _open != null;
        Show(new DateTime(date.Year, date.Month, 1));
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
        if (_open is { } open && (open.Year != _month.Year || open.Month != _month.Month))
        {
            _open = null;
        }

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
            _days.Children.Add(Day(DateOnly.FromDateTime(_month.AddDays(day - 1))));
        }

        ShowEditor();
    }

    // Events are filled circles and goals filled rounded squares, in their own color. Today keeps the accent fill and wears its mark as a ring.
    private Button Day(DateOnly date)
    {
        var number = WidgetParts.Text(13);
        number.Text = date.Day.ToString(CultureInfo.CurrentCulture);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.VerticalAlignment = VerticalAlignment.Center;
        var cell = new Border { Height = 30, Width = 30, CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(2), Child = number };
        List<CalendarEntry> marks = On(date);
        bool today = date == DateOnly.FromDateTime(DateTime.Today);
        if (marks.Count > 0 && Bar.Taskbar.ParseColor(marks[0].Color) is Color mark)
        {
            if (marks.All(m => m.Kind == CalendarMark.Goal))
            {
                cell.CornerRadius = new CornerRadius(8);
            }

            if (today)
            {
                cell.BorderBrush = new SolidColorBrush(mark);
            }
            else
            {
                cell.Background = new SolidColorBrush(mark);
                Color text = WidgetContrast.Pick(Colors.White, (WidgetContrast.Luminance(mark), WidgetContrast.Luminance(mark), WidgetContrast.Luminance(mark)));
                number.Foreground = new SolidColorBrush(text);
                number.FontWeight = FontWeights.SemiBold;
            }
        }

        if (today)
        {
            cell.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            number.Foreground = Brushes.White;
            number.FontWeight = FontWeights.SemiBold;
        }

        if (_open == date && cell.BorderBrush == null)
        {
            cell.SetResourceReference(Border.BorderBrushProperty, "SubtleForeground");
        }

        string? tip = marks.Count == 0 ? null : string.Join("\n", marks.Select(m => $"{m.Kind}: {m.Text}"));
        return WidgetParts.Plain(cell, () => Open(date), tip);
    }

    private static Border Dot(CalendarEntry entry, double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(entry.Kind == CalendarMark.Goal ? size / 4 : size / 2),
        Background = Bar.Taskbar.ParseColor(entry.Color) is Color c ? new SolidColorBrush(c) : Brushes.Gray,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 0),
    };

    // The open day's events and goals, with a box to add one: type it, pick Event or Goal and a color, press Enter.
    private void ShowEditor()
    {
        _editor.Children.Clear();
        _editor.Visibility = _open == null ? Visibility.Collapsed : Visibility.Visible;
        if (_open is not DateOnly date)
        {
            return;
        }

        var heading = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        heading.Text = date.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
        var closeGlyph = WidgetParts.Text(13, subtle: true);
        closeGlyph.Text = "✕";
        Button close = WidgetParts.Plain(closeGlyph, () => Open(date), "Close");
        DockPanel.SetDock(close, Dock.Right);
        _editor.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 4), Children = { close, heading } });

        foreach (CalendarEntry entry in On(date))
        {
            var cross = WidgetParts.Text(12, subtle: true);
            cross.Text = "✕";
            Button remove = WidgetParts.Plain(cross, () => Settings.Instance.CalendarEntries = [.. Settings.Instance.CalendarEntries.Where(e => !ReferenceEquals(e, entry))], "Remove");
            DockPanel.SetDock(remove, Dock.Right);
            var text = WidgetParts.Text(13);
            text.Text = entry.Text;
            text.ToolTip = entry.Kind.ToString();
            _editor.Children.Add(new DockPanel { Margin = new Thickness(0, 2, 0, 2), Children = { remove, Dot(entry, 10), text } });
        }

        var box = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 13, Margin = new Thickness(0, 6, 0, 0), MaxLength = 100 };
        box.SetResourceReference(Control.ForegroundProperty, "Foreground");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        box.SetResourceReference(Control.FontFamilyProperty, "BarFont");
        var placeholder = WidgetParts.Text(13, subtle: true);
        placeholder.Text = "Add an event or goal…";
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(3, 7, 0, 0);
        box.TextChanged += (_, _) => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        void Add()
        {
            if (box.Text.Trim() is { Length: > 0 } text)
            {
                _focusEntry = true;
                Settings.Instance.CalendarEntries = [.. Settings.Instance.CalendarEntries, new CalendarEntry(date, _kind, text, _color)];
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Add();
                e.Handled = true;
            }
        };
        _editor.Children.Add(new Grid { Children = { box, placeholder } });

        var kinds = new List<(CalendarMark Kind, Button Button)>();
        var swatches = new List<(string Color, Border Ring)>();
        void Mark()
        {
            kinds.ForEach(k => k.Button.Opacity = k.Kind == _kind ? 1 : 0.45);
            foreach (var (color, ring) in swatches)
            {
                if (color.Equals(_color, StringComparison.OrdinalIgnoreCase))
                {
                    ring.SetResourceReference(Border.BorderBrushProperty, "Foreground");
                }
                else
                {
                    ring.BorderBrush = Brushes.Transparent;
                }
            }
        }

        var choices = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        foreach (CalendarMark kind in Enum.GetValues<CalendarMark>())
        {
            Button button = WidgetParts.Button(kind.ToString(), () =>
            {
                _kind = kind;
                Mark();
            });
            kinds.Add((kind, button));
            choices.Children.Add(button);
        }

        Button add = WidgetParts.Button("Add", Add);
        add.Margin = new Thickness(0);
        choices.Children.Add(add);
        _editor.Children.Add(choices);

        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (string color in Palette)
        {
            var ring = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 3, 0) };
            ring.Child = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Bar.Taskbar.ParseColor(color)!.Value) };
            swatches.Add((color, ring));
            colors.Children.Add(WidgetParts.Plain(ring, () =>
            {
                _color = color;
                Mark();
            }, color));
        }

        // Any other color as a hex code, like #00B894.
        var hex = new TextBox { Width = 64, Background = Brushes.Transparent, BorderThickness = new Thickness(0, 0, 0, 1), FontSize = 12, MaxLength = 9, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Any color as a hex code, like #00B894" };
        hex.SetResourceReference(Control.ForegroundProperty, "Foreground");
        hex.SetResourceReference(Control.BorderBrushProperty, "SubtleForeground");
        hex.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        hex.Text = Palette.Contains(_color, StringComparer.OrdinalIgnoreCase) ? "" : _color;
        hex.TextChanged += (_, _) =>
        {
            string value = hex.Text.Trim().StartsWith('#') ? hex.Text.Trim() : "#" + hex.Text.Trim();
            if (value.Length is 7 or 9 && Bar.Taskbar.ParseColor(value) is not null)
            {
                _color = value.ToUpperInvariant();
                Mark();
            }
        };
        colors.Children.Add(hex);
        _editor.Children.Add(colors);
        Mark();

        if (_focusEntry)
        {
            _focusEntry = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => box.Focus());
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
            MaxHeight = 400, // one line when short, growing with each line, then scrolling

            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Margin = new Thickness(0, 6, 0, 0),
        };
        box.SetResourceReference(Control.ForegroundProperty, "Foreground");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        box.SetResourceReference(Control.FontFamilyProperty, "BarFont");
        var placeholder = WidgetParts.Text(14, subtle: true);
        placeholder.Text = "Add a note…";
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(3, 7, 0, 0);
        void ShowPlaceholder() => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowPlaceholder();
        box.TextChanged += (_, _) =>
        {
            Settings.Instance.NotesText = box.Text;
            ShowPlaceholder();
        };
        Content = new StackPanel { Children = { title, new Grid { Children = { box, placeholder } } } };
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
