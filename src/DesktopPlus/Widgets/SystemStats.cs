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

    public static double? MemoryLoad()
    {
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref memory) ? memory.MemoryLoad / 100.0 : null;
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
