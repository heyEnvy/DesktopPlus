using System.Management;
using System.Runtime.InteropServices;

namespace DesktopPlus.Widgets;

internal sealed class SystemStats
{
    private (ulong Idle, ulong Total)? _last;

    public double? Next()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user))
        {
            return null;
        }

        ulong total = (ulong)(kernel + user);
        double? busy = null;
        if (_last is { } last && total > last.Total)
        {
            busy = Math.Clamp(1 - (double)((ulong)idle - last.Idle) / (total - last.Total), 0, 1);
        }

        _last = ((ulong)idle, total);
        return busy;
    }

    public static double? MemoryLoad() => Memory()?.Load;

    public static (double Load, double UsedGb, double TotalGb)? Memory()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory))
        {
            return null;
        }

        const double gb = 1024.0 * 1024 * 1024;
        return (memory.MemoryLoad / 100.0, (memory.TotalPhys - memory.AvailPhys) / gb, memory.TotalPhys / gb);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}

/// <summary>
/// Graphics card load like Task Manager shows it: Windows counts time per engine (3D, video, copy...) for every process;
/// add up each engine type per card and report the busiest. Asked on a worker thread because WMI can take a moment.
/// </summary>
internal sealed class GpuStats
{
    private volatile int _busy = -2; // -2 not asked yet, -1 not available
    private int _running;

    public double? Latest => _busy < 0 ? null : _busy / 100.0;

    public bool Pending => _busy == -2;

    public void Refresh()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return;
        }

        Task.Run(() =>
        {
            try
            {
                _busy = Query();
            }
            catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
            {
                _busy = -1;
            }
            finally
            {
                _running = 0;
            }
        });
    }

    private static int Query()
    {
        using var search = new ManagementObjectSearcher("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine");
        var perEngineType = new Dictionary<string, double>();
        foreach (ManagementBaseObject row in search.Get())
        {
            // Names look like pid_4242_luid_0x00000000_0x0000E5B5_phys_0_eng_0_engtype_3D.
            string name = (string)row["Name"];
            int card = name.IndexOf("luid_", StringComparison.Ordinal), engine = name.IndexOf("_eng_", StringComparison.Ordinal), type = name.IndexOf("engtype_", StringComparison.Ordinal);
            if (card < 0 || engine < card || type < engine)
            {
                continue;
            }

            string key = name[card..engine] + name[type..];
            perEngineType[key] = perEngineType.GetValueOrDefault(key) + Convert.ToDouble(row["UtilizationPercentage"]);
        }

        return perEngineType.Count == 0 ? -1 : (int)Math.Round(Math.Min(100, perEngineType.Values.Max()));
    }
}
