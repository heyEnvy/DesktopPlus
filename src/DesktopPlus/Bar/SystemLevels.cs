using System.Management;
using System.Runtime.InteropServices;

namespace DesktopPlus.Bar;

internal static class SystemLevels
{
    public static float? ChangeVolume(float delta)
    {
        try
        {
            if (Endpoint() is not { } endpoint || endpoint.GetMasterVolumeLevelScalar(out float level) != 0)
            {
                return null;
            }

            level = Math.Clamp(level + delta, 0, 1);
            if (delta > 0)
            {
                endpoint.SetMute(false, IntPtr.Zero);
            }

            endpoint.SetMasterVolumeLevelScalar(level, IntPtr.Zero);
            return level;
        }
        catch (COMException ex)
        {
            Log.Info($"Volume change failed: {ex.Message}");
            return null;
        }
    }

    public static int? ChangeBrightness(IntPtr monitor, int delta) =>
        ChangeBuiltIn(delta) ?? ChangeExternal(monitor, delta);

    private static IAudioEndpointVolume? Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(0, 1, out IMMDevice device) != 0)
        {
            return null;
        }

        Guid id = typeof(IAudioEndpointVolume).GUID;
        return device.Activate(ref id, 1, IntPtr.Zero, out object volume) == 0 ? (IAudioEndpointVolume)volume : null;
    }

    private static int? ChangeBuiltIn(int delta)
    {
        try
        {
            using var levels = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            int? current = levels.Get().Cast<ManagementObject>().Select(m => (int?)Convert.ToInt32(m["CurrentBrightness"])).FirstOrDefault();
            if (current is not int now)
            {
                return null;
            }

            int next = Math.Clamp(now + delta, 0, 100);
            using var methods = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject method in methods.Get().Cast<ManagementObject>())
            {
                method.InvokeMethod("WmiSetBrightness", [1u, (byte)next]);
            }

            return next;
        }
        catch (ManagementException)
        {
            return null;
        }
    }

    private static int? ChangeExternal(IntPtr monitor, int delta)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) || count == 0)
        {
            return null;
        }

        var screens = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, screens))
        {
            return null;
        }

        try
        {
            int? result = null;
            foreach (PhysicalMonitor screen in screens)
            {
                if (GetMonitorBrightness(screen.Handle, out uint min, out uint now, out uint max) && max > min)
                {
                    int percent = (int)Math.Round((now - min) * 100.0 / (max - min));
                    int next = Math.Clamp(percent + delta, 0, 100);
                    SetMonitorBrightness(screen.Handle, (uint)(min + (max - min) * next / 100));
                    result = next;
                }
            }

            return result;
        }
        finally
        {
            DestroyPhysicalMonitors(count, screens);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float level, IntPtr context);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, IntPtr context);

        int GetMasterVolumeLevel(out float level);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);

        int SetChannelVolumeLevel(uint channel, float level, IntPtr context);
        int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        int GetChannelVolumeLevel(uint channel, out float level);
        int GetChannelVolumeLevelScalar(uint channel, out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public IntPtr Handle;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll")] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitors(uint count, PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] private static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(IntPtr monitor, uint brightness);
}
