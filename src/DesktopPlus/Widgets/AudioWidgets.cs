using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPlus.Config;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace DesktopPlus.Widgets;

/// <summary>A horizontal bar you click or drag, 0 to 1. A RangeBase so the widget does not take the drag as a move.</summary>
internal sealed class BarSlider : RangeBase
{
    public bool Dragging { get; private set; }

    public BarSlider(double width)
    {
        Width = width;
        Height = 22;
        Minimum = 0;
        Maximum = 1;
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;
        ValueChanged += (_, _) => InvalidateVisual();
        Loaded += (_, _) => InvalidateVisual(); // the widget's accent is only found once it is in the window
    }

    protected override void OnRender(DrawingContext dc)
    {
        double y = ActualHeight / 2 - 3;
        Brush track = TryFindResource("WidgetTrack") as Brush ?? Brushes.Gray, fill = TryFindResource("AccentBrush") as Brush ?? Brushes.White;
        dc.DrawRoundedRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight), 0, 0);
        dc.DrawRoundedRectangle(track, null, new Rect(0, y, ActualWidth, 6), 3, 3);
        dc.DrawRoundedRectangle(fill, null, new Rect(0, y, Math.Max(6, ActualWidth * Value), 6), 3, 3);
        dc.DrawEllipse(fill, null, new Point(Math.Clamp(ActualWidth * Value, 6, ActualWidth - 6), ActualHeight / 2), 7, 7);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Dragging = true;
        CaptureMouse();
        Set(e);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Dragging)
        {
            Set(e);
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        Dragging = false;
        ReleaseMouseCapture();
    }

    private void Set(MouseEventArgs e) => Value = Math.Clamp(e.GetPosition(this).X / Math.Max(ActualWidth, 1), 0, 1);
}

/// <summary>Master volume, a switch between output devices, and a slider for each app making sound.</summary>
internal sealed class VolumeWidget : TickingWidget
{
    private const double Width = 240;
    private readonly MMDeviceEnumerator _devices = new();
    private readonly TextBlock _percent = WidgetParts.Text(13, subtle: true);
    private readonly BarSlider _master = new(Width);
    private readonly Button _mute, _output;
    private readonly StackPanel _apps = new();
    private MMDevice? _device;
    private string _signature = "";
    private readonly List<(AudioSessionControl Session, BarSlider Bar)> _sessions = [];

    public VolumeWidget() : base(TimeSpan.FromSeconds(1))
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "Volume";
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
        DockPanel.SetDock(_percent, Dock.Right);
        header.Children.Add(_percent);
        header.Children.Add(title);
        _mute = WidgetParts.Button("Mute", ToggleMute);
        _output = WidgetParts.Button("Output", ChooseOutput);
        _output.Margin = new Thickness(0);
        _master.ValueChanged += (_, _) =>
        {
            if (_master.Dragging && _device != null)
            {
                _device.AudioEndpointVolume.MasterVolumeLevelScalar = (float)_master.Value;
                _device.AudioEndpointVolume.Mute = false;
            }
        };
        Content = new StackPanel
        {
            Width = Width,
            Children =
            {
                header,
                _master,
                new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 8), Children = { _mute, _output } },
                _apps,
            },
        };
        Unloaded += (_, _) => Release();
    }

    protected override void Tick()
    {
        try
        {
            MMDevice device = _devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (_device?.ID != device.ID)
            {
                Release();
                _device = device;
            }
            else
            {
                device.Dispose();
            }

            AudioEndpointVolume volume = _device!.AudioEndpointVolume;
            if (!_master.Dragging)
            {
                _master.Value = volume.MasterVolumeLevelScalar;
            }

            _percent.Text = volume.Mute ? "Muted" : $"{volume.MasterVolumeLevelScalar:P0}";
            ((Button)_mute).Content = volume.Mute ? "Unmute" : "Mute";
            ((Button)_output).Content = Short(_device.FriendlyName);
            ShowApps();
            _master.InvalidateVisual();
            foreach ((_, BarSlider bar) in _sessions)
            {
                bar.InvalidateVisual();
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            _percent.Text = "No output";
        }
    }

    private static string Short(string name) => name.Length > 24 ? name[..23] + "…" : name;

    private void ShowApps()
    {
        AudioSessionManager manager = _device!.AudioSessionManager;
        manager.RefreshSessions();
        var found = new List<(AudioSessionControl Session, string Name)>();
        for (int i = 0; i < manager.Sessions.Count; i++)
        {
            AudioSessionControl session = manager.Sessions[i];
            if (session.IsSystemSoundsSession || session.State == AudioSessionState.AudioSessionStateExpired)
            {
                continue;
            }

            string name = AppName(session);
            if (name.Length > 0 && !found.Any(f => f.Name == name))
            {
                found.Add((session, name));
            }
        }

        string signature = _device.ID + "|" + string.Join('|', found.Select(f => f.Name));
        if (signature != _signature)
        {
            _signature = signature;
            _sessions.Clear();
            _apps.Children.Clear();
            foreach ((AudioSessionControl session, string name) in found.Take(6))
            {
                var label = WidgetParts.Text(12, subtle: true);
                label.Text = name;
                var bar = new BarSlider(Width);
                AudioSessionControl captured = session;
                bar.ValueChanged += (_, _) =>
                {
                    if (bar.Dragging)
                    {
                        captured.SimpleAudioVolume.Volume = (float)bar.Value;
                    }
                };
                _apps.Children.Add(label);
                _apps.Children.Add(bar);
                _sessions.Add((session, bar));
            }
        }

        foreach ((AudioSessionControl session, BarSlider bar) in _sessions)
        {
            if (!bar.Dragging)
            {
                bar.Value = session.SimpleAudioVolume.Volume;
            }
        }
    }

    private static string AppName(AudioSessionControl session)
    {
        try
        {
            string name = Process.GetProcessById((int)session.GetProcessID).ProcessName;
            return name.Length == 0 ? "" : char.ToUpperInvariant(name[0]) + name[1..];
        }
        catch (ArgumentException)
        {
            return session.DisplayName ?? "";
        }
    }

    private void ToggleMute()
    {
        if (_device != null)
        {
            _device.AudioEndpointVolume.Mute = !_device.AudioEndpointVolume.Mute;
            Tick();
        }
    }

    private void ChooseOutput()
    {
        var menu = new ContextMenu { PlacementTarget = _output };
        foreach (MMDevice device in _devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            string id = device.ID;
            var item = new MenuItem { Header = device.FriendlyName, IsChecked = id == _device?.ID };
            item.Click += (_, _) =>
            {
                AudioPolicy.SetDefault(id);
                Tick();
            };
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    private void Release()
    {
        _sessions.Clear();
        _signature = "";
        _device?.Dispose();
        _device = null;
    }
}

/// <summary>Switches the default playback device. Windows has no public call for this; IPolicyConfig is what the Sound settings page uses.</summary>
internal static class AudioPolicy
{
    public static void SetDefault(string deviceId)
    {
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            foreach (int role in new[] { 0, 1, 2 })
            {
                policy.SetDefaultEndpoint(deviceId, role);
            }
        }
        catch (COMException ex)
        {
            Log.Info($"Switching the output failed: {ex.Message}");
        }
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient;

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string name, int isDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string name);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string name, int isDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string name, int bFxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string name, int bFxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string name, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string name, int visible);
    }
}
