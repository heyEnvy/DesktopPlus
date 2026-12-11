using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Media;

namespace DesktopPlus.Widgets;

internal static class WidgetManager
{
    private static readonly Dictionary<string, DesktopWidget> Open = new();
    private static readonly DispatcherTimer Clock = new();
    private static readonly DispatcherTimer SystemTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private static TextBlock? _time, _date, _cpu, _ram;
    private static Border? _cpuBar, _ramBar;
    private static SystemStats _cpuSampler = new();
    private static readonly GpuStats Gpu = new();
    private static StackPanel? _systemPanel;
    private static TextBlock? _gpuText;
    private static Border? _gpuBar;

    public static void Start()
    {
        Clock.Tick += (_, _) => UpdateClock();
        SystemTimer.Tick += (_, _) => UpdateSystem();
        Settings.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Settings.ClockWidget) or nameof(Settings.SystemWidget) or nameof(Settings.MediaWidget)
                or nameof(Settings.WeatherWidget) or nameof(Settings.CalendarWidget) or nameof(Settings.NotesWidget)
                or nameof(Settings.NetworkWidget) or nameof(Settings.BatteryWidget) or nameof(Settings.PomodoroWidget)
                or nameof(Settings.QuickLaunchWidget) or nameof(Settings.TodoWidget) or nameof(Settings.VolumeWidget)
                or nameof(Settings.GalleryWidget) or nameof(Settings.StorageWidget))
            {
                Sync();
            }
            else if (e.PropertyName == nameof(Settings.GalleryFrame))
            {
                // Framed or bare is fixed when the window is made: make it again.
                Toggle("gallery", false, 12, () => new GalleryWidget());
                Sync();
            }
            else if (e.PropertyName is nameof(Settings.SystemMemoryDetail) or nameof(Settings.SystemGpu) && _systemPanel != null)
            {
                BuildSystemRows();
                UpdateSystem();
            }
            else if (e.PropertyName is nameof(Settings.WeatherCity) or nameof(Settings.WeatherUnit) && Open.TryGetValue("weather", out DesktopWidget? weather))
            {
                ((WeatherWidget)weather.Body).Refresh();
            }
            else if (e.PropertyName is nameof(Settings.WidgetTheme) or nameof(Settings.LockWidgets) or nameof(Settings.WidgetFont)
                     or nameof(Settings.WidgetShape) or nameof(Settings.WidgetAutoContrast) or nameof(Settings.WidgetAccent)
                     || (e.PropertyName == nameof(Settings.Theme) && Settings.Instance.WidgetTheme == DesktopWidget.MatchTaskbar))
            {
                foreach (DesktopWidget widget in Open.Values)
                {
                    widget.ApplyLook();
                }
            }
        };
        Performance.Changed += UpdateTimers;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == Microsoft.Win32.UserPreferenceCategory.Desktop)
            {
                Application.Current.Dispatcher.BeginInvoke(RecolorAll);
            }
        };
        // Over a live wallpaper the text color comes from the video, which only has a picture a moment after the widgets load.
        Wallpaper.LiveWallpaper.SurfacesChanged += RecolorAll;
        MediaSession.Instance.PropertyChanged += Media_Changed;
        Sync();
    }

    private static void RecolorAll()
    {
        foreach (DesktopWidget widget in Open.Values)
        {
            widget.Recolor();
        }
    }

    public static void Reattach()
    {
        foreach (DesktopWidget widget in Open.Values)
        {
            widget.Attach();
        }
    }

    private static void Sync()
    {
        Settings s = Settings.Instance;
        Toggle("clock", s.ClockWidget, 0, ClockContent);
        Toggle("system", s.SystemWidget, 1, SystemContent);
        if (s.MediaWidget)
        {
            MediaSession.Instance.Start();
        }

        Toggle("media", s.MediaWidget && MediaSession.Instance.HasSession, 2, () => new MediaPanel());
        Toggle("weather", s.WeatherWidget, 3, () => new WeatherWidget());
        Toggle("calendar", s.CalendarWidget, 4, () => new CalendarWidget());
        Toggle("notes", s.NotesWidget, 5, () => new NotesWidget());
        Toggle("network", s.NetworkWidget, 6, () => new NetworkWidget());
        Toggle("battery", s.BatteryWidget, 7, () => new BatteryWidget());
        Toggle("pomodoro", s.PomodoroWidget, 8, () => new PomodoroWidget());
        Toggle("quicklaunch", s.QuickLaunchWidget, 9, () => new QuickLaunchWidget());
        Toggle("todo", s.TodoWidget, 10, () => new TodoWidget());
        Toggle("volume", s.VolumeWidget, 11, () => new VolumeWidget());
        Toggle("gallery", s.GalleryWidget, 12, () => new GalleryWidget(), bare: !s.GalleryFrame);
        Toggle("storage", s.StorageWidget, 13, () => new StorageWidget());
        UpdateTimers();
    }

    private static void Toggle(string key, bool on, int index, Func<UIElement> content, bool bare = false)
    {
        if (on && !Open.ContainsKey(key))
        {
            var widget = new DesktopWidget(key, content(), bare) { Index = index, Typing = key is "notes" or "todo" or "calendar" };
            Open[key] = widget;
            widget.Show();
        }
        else if (!on && Open.Remove(key, out DesktopWidget? widget))
        {
            widget.Close();
            if (key == "clock")
            {
                _time = _date = null;
            }
            else if (key == "system")
            {
                _cpu = _ram = _gpuText = null;
                _cpuBar = _ramBar = _gpuBar = null;
                _systemPanel = null;
                _cpuSampler = new SystemStats();
            }
        }
    }

    private static void Media_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaSession.HasSession))
        {
            Sync();
        }
    }

    private static void UpdateTimers()
    {
        bool running = Performance.Current != PerformanceMode.Extreme;
        foreach (DesktopWidget widget in Open.Values)
        {
            widget.SetPaused(!running);
            // Behind a fullscreen game nothing is seen, so stop drawing the windows at all. They never take focus when they come back.
            widget.Visibility = Performance.FullScreen ? Visibility.Hidden : Visibility.Visible;
        }

        if (running && _time != null)
        {
            UpdateClock();
        }
        else
        {
            Clock.Stop();
        }

        if (running && _cpu != null)
        {
            UpdateSystem();
            SystemTimer.Start();
        }
        else
        {
            SystemTimer.Stop();
        }
    }

    private static UIElement ClockContent()
    {
        _time = new TextBlock { FontSize = 54, FontWeight = FontWeights.Light };
        _date = new TextBlock { FontSize = 14, Margin = new Thickness(2, 0, 0, 0) };
        _date.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        return new StackPanel { Children = { _time, _date } };
    }

    private static void UpdateClock()
    {
        if (_time == null || _date == null)
        {
            return;
        }

        DateTime now = DateTime.Now;
        _time.Text = now.ToString("t");
        _date.Text = now.ToString("dddd, MMMM d");
        Clock.Interval = TimeSpan.FromSeconds(60 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond) + TimeSpan.FromMilliseconds(50);
        Clock.Start();
    }

    private static UIElement SystemContent()
    {
        _systemPanel = new StackPanel { Width = 220 };
        BuildSystemRows();
        return _systemPanel;
    }

    private static void BuildSystemRows()
    {
        StackPanel panel = _systemPanel!;
        panel.Children.Clear();
        (_cpu, _cpuBar) = Meter(panel, "CPU");
        (_ram, _ramBar) = Meter(panel, "Memory");
        (_gpuText, _gpuBar) = Settings.Instance.SystemGpu ? Meter(panel, "GPU") : (null, null);
    }

    private static (TextBlock Value, Border Fill) Meter(StackPanel panel, string name)
    {
        var value = new TextBlock { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Right };
        var label = new DockPanel { Margin = new Thickness(0, panel.Children.Count == 0 ? 0 : 12, 0, 6) };
        DockPanel.SetDock(value, Dock.Right);
        label.Children.Add(value);
        label.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold });
        var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Child = fill };
        track.SetResourceReference(Border.BackgroundProperty, "WidgetTrack");
        panel.Children.Add(label);
        panel.Children.Add(track);
        return (value, fill);
    }

    private static void UpdateSystem()
    {
        if (_cpu == null || _ram == null || _cpuBar == null || _ramBar == null)
        {
            return;
        }

        if (_cpuSampler.Next() is double busy)
        {
            Show(_cpu, _cpuBar, busy);
        }

        if (SystemStats.Memory() is var (load, used, total))
        {
            Show(_ram, _ramBar, load);
            if (Settings.Instance.SystemMemoryDetail)
            {
                _ram.Text = $"{used:0.0} / {total:0.#} GB";
            }
        }

        if (_gpuText != null && _gpuBar != null)
        {
            Gpu.Refresh();
            if (Gpu.Latest is double gpu)
            {
                Show(_gpuText, _gpuBar, gpu);
            }
            else
            {
                _gpuText.Text = Gpu.Pending ? "…" : "n/a";
                _gpuBar.Width = 0;
            }
        }
    }

    private static void Show(TextBlock value, Border fill, double ratio)
    {
        value.Text = $"{ratio:P0}";
        fill.Width = 220 * ratio;
    }
}
