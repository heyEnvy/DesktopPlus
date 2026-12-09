using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace DesktopPlus.Config;

public enum PerformanceMode { Off, Minimal, Extreme }

internal static class Performance
{
    private static bool _fullScreen;

    public static PerformanceMode Current { get; private set; }

    /// <summary>A fullscreen app or game is running.</summary>
    public static bool FullScreen => _fullScreen;

    public static bool Animations => Current == PerformanceMode.Off;

    public static event Action? Changed;

    public static void Start()
    {
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.StatusChange)
            {
                Application.Current.Dispatcher.BeginInvoke(Update);
            }
        };
        Settings.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Settings.PerformancePluggedIn) or nameof(Settings.PerformanceOnBattery) or nameof(Settings.PerformanceOnSaver))
            {
                Update();
            }
        };
        Update();

        var trim = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        trim.Tick += (_, _) =>
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
        };
        trim.Start();
    }

    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr process);

    public static void SetFullScreen(bool fullScreen)
    {
        _fullScreen = fullScreen;
        Update();
    }

    internal static PerformanceMode Resolve(bool fullScreen, bool hasBattery, bool onAc, bool saver, Settings s) =>
        fullScreen ? PerformanceMode.Extreme
        : saver ? s.PerformanceOnSaver
        : hasBattery && !onAc ? s.PerformanceOnBattery
        : s.PerformancePluggedIn;

    private static void Update()
    {
        GetSystemPowerStatus(out PowerStatus power);
        bool hasBattery = (power.BatteryFlag & 128) == 0 && power.BatteryFlag != 255;
        var mode = Resolve(_fullScreen, hasBattery, power.ACLineStatus != 0, power.SystemStatusFlag == 1, Settings.Instance);
        if (mode != Current)
        {
            Current = mode;
            Log.Info($"Performance mode {mode}");
            Changed?.Invoke();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);
}
