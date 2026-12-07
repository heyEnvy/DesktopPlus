using System.Diagnostics;
using System.Runtime.InteropServices;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Safety;

internal static class TaskbarGuard
{
    private static readonly object FileLock = new();
    private static string RestoreFile => Path.Combine(AppPaths.DataDir, "taskbar-restore.txt");

    private static string KeepHiddenFile => Path.Combine(AppPaths.DataDir, "taskbar-keep-hidden");

    public static bool? OriginalAutoHide()
    {
        lock (FileLock)
        {
            return File.Exists(RestoreFile) && int.TryParse(File.ReadAllText(RestoreFile), out int saved)
                ? (saved & (int)ABState.AutoHide) != 0
                : null;
        }
    }

    public static void SaveOriginalState()
    {
        lock (FileLock)
        {
            if (!File.Exists(RestoreFile))
            {
                File.WriteAllText(RestoreFile, ((int)GetState(FindWindow("Shell_TrayWnd", null))).ToString());
            }
        }
    }

    public static void KeepHiddenUntilNextLaunch()
    {
        lock (FileLock)
        {
            File.WriteAllText(KeepHiddenFile, "");
            IntPtr tray = ExplorerTray();
            if (tray != IntPtr.Zero)
            {
                SetState(tray, ABState.AutoHide);
            }

            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3", true);
                if (key?.GetValue("Settings") is byte[] { Length: > 8 } bytes)
                {
                    bytes[8] |= 1;
                    key.SetValue("Settings", bytes, Microsoft.Win32.RegistryValueKind.Binary);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not persist taskbar auto-hide", ex);
            }
        }
    }

    public static bool ConsumeKeepHidden()
    {
        lock (FileLock)
        {
            if (!File.Exists(KeepHiddenFile))
            {
                return false;
            }

            File.Delete(KeepHiddenFile);
            return true;
        }
    }

    public static void RestoreIfNeeded()
    {
        lock (FileLock)
        {
            if (!File.Exists(RestoreFile) || File.Exists(KeepHiddenFile))
            {
                return;
            }

            ABState state = int.TryParse(File.ReadAllText(RestoreFile), out int saved) ? (ABState)saved : ABState.Default;

            IntPtr tray = FindWindow("Shell_TrayWnd", null);
            if (tray != IntPtr.Zero)
            {
                SetState(tray, state);
                Show(tray);
            }

            for (IntPtr secondary = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null);
                 secondary != IntPtr.Zero;
                 secondary = FindWindowEx(IntPtr.Zero, secondary, "Shell_SecondaryTrayWnd", null))
            {
                Show(secondary);
            }

            SendNotifyMessage(HWND_BROADCAST, (uint)RegisterWindowMessage("TaskbarCreated"), UIntPtr.Zero, IntPtr.Zero);

            File.Delete(RestoreFile);
        }
    }

    public static void StartWatchdog()
    {
        try
        {
            Process.Start(new ProcessStartInfo(AppPaths.ExePath, $"--watchdog {Environment.ProcessId}") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            Log.Error("Could not start watchdog; a hard kill would leave the taskbar hidden until next launch", ex);
        }
    }

    public static int RunWatchdog(int pid)
    {
        try
        {
            using Process bar = Process.GetProcessById(pid);
            bar.WaitForExit();
        }
        catch (ArgumentException)
        {
        }

        RestoreIfNeeded();
        return 0;
    }

    private static IntPtr ExplorerTray()
    {
        for (IntPtr tray = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
             tray != IntPtr.Zero;
             tray = FindWindowEx(IntPtr.Zero, tray, "Shell_TrayWnd", null))
        {
            _ = GetWindowThreadProcessId(tray, out uint pid);
            if (pid != Environment.ProcessId)
            {
                return tray;
            }
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    private static ABState GetState(IntPtr tray)
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = tray };
        return (ABState)SHAppBarMessage((int)ABMsg.ABM_GETSTATE, ref abd);
    }

    private static void SetState(IntPtr tray, ABState state)
    {
        var abd = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = tray, lParam = (IntPtr)state };
        SHAppBarMessage((int)ABMsg.ABM_SETSTATE, ref abd);
    }

    private static void Show(IntPtr hwnd) =>
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            (int)(SetWindowPosFlags.SWP_SHOWWINDOW | SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
                  SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_NOZORDER));
}
