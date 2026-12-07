using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Widgets;

namespace DesktopPlus.Bar;

internal sealed class SystemMeter : TextBlock
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly SystemStats _cpu = new();
    private bool _vertical;
    private string _cpuText = "--";

    public SystemMeter()
    {
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        TextAlignment = TextAlignment.Center;
        Margin = new Thickness(8, 0, 8, 0);
        SetResourceReference(StyleProperty, "BarTextStyle");
        ToolTip = "CPU and memory use";
        _timer.Tick += (_, _) => Update();
        Loaded += (_, _) =>
        {
            Update();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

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
            Margin = value ? new Thickness(0, 6, 0, 6) : new Thickness(8, 0, 8, 0);
            Update();
        }
    }

    private void Update()
    {
        if (Performance.Current == PerformanceMode.Extreme && Text.Length > 0)
        {
            return;
        }

        if (_cpu.Next() is double busy)
        {
            _cpuText = $"{busy:P0}";
        }

        string cpu = _cpuText;
        string ram = SystemStats.MemoryLoad() is double load ? $"{load:P0}" : "--";
        Text = _vertical ? $"CPU\n{cpu}\nRAM\n{ram}" : $"CPU {cpu}   RAM {ram}";
    }
}
