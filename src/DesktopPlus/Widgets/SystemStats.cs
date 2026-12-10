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
/// add up each engine type per card and report the busiest. Read straight from the performance counters (PDH), in this process:
/// asking WMI for them kept its provider process busy at about 1% of a core. Asked on a worker thread because a read can take a moment.
/// </summary>
internal sealed class GpuStats
{
    private volatile int _busy = -2; // -2 not asked yet, -1 not available
    private int _running;
    private IntPtr _query, _counter;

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
            finally
            {
                _running = 0;
            }
        });
    }

    // Utilization is a rate: the first read only starts the clock (still "not asked yet"), each later one covers the time since the last.
    private int Query()
    {
        if (_query == IntPtr.Zero)
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0 ||
                PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _counter) != 0)
            {
                return -1;
            }

            PdhCollectQueryData(_query);
            return -2;
        }

        if (PdhCollectQueryData(_query) != 0)
        {
            return -1;
        }

        uint size = 0;
        if (PdhGetFormattedCounterArray(_counter, PdhFormatDouble, ref size, out _, IntPtr.Zero) != PdhMoreData)
        {
            return -1;
        }

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, PdhFormatDouble, ref size, out uint count, buffer) != 0)
            {
                return -1;
            }

            var perEngineType = new Dictionary<string, double>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + i * Marshal.SizeOf<CounterItem>());
                if (item.Status > 1) // valid or new data only
                {
                    continue;
                }

                // Names look like pid_4242_luid_0x00000000_0x0000E5B5_phys_0_eng_0_engtype_3D.
                string name = Marshal.PtrToStringUni(item.Name) ?? "";
                int card = name.IndexOf("luid_", StringComparison.Ordinal), engine = name.IndexOf("_eng_", StringComparison.Ordinal), type = name.IndexOf("engtype_", StringComparison.Ordinal);
                if (card < 0 || engine < card || type < engine)
                {
                    continue;
                }

                string key = name[card..engine] + name[type..];
                perEngineType[key] = perEngineType.GetValueOrDefault(key) + item.Value;
            }

            return perEngineType.Count == 0 ? -1 : (int)Math.Round(Math.Min(100, perEngineType.Values.Max()));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private const uint PdhFormatDouble = 0x200, PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
}
