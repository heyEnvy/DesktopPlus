using System.Diagnostics;
using System.Runtime.InteropServices;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Safety;

/// <summary>
/// Keeps one promise: the Windows taskbar always comes back, however DuskBar exits.
/// While DuskBar runs, a restore file holds the taskbar's original auto-hide state.
/// A clean exit, a crash handler, the watchdog process and the next launch all
/// call <see cref="RestoreIfNeeded"/>; whichever runs first restores and deletes the file.
/// </summary>
internal static class TaskbarGuard
{
    private static readonly object FileLock = new();
    private static string RestoreFile => Path.Combine(AppPaths.DataDir, "taskbar-restore.txt");

    /// <summary>Whether the Windows taskbar auto-hid before DuskBar took over, or null if unknown.</summary>
    public static bool? OriginalAutoHide()
    {
        lock (FileLock)
        {
            return File.Exists(RestoreFile) && int.TryParse(File.ReadAllText(RestoreFile), out int saved)
                ? (saved & (int)ABState.AutoHide) != 0
                : null;
        }
    }

    /// <summary>Call before hiding the Windows taskbar. An existing file is kept: it holds the true original.</summary>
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

    /// <summary>Shows the Windows taskbar again with its original state. No-op when nothing is hidden.</summary>
    public static void RestoreIfNeeded()
    {
        lock (FileLock)
        {
            if (!File.Exists(RestoreFile))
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

            // Tray icon apps re-add their icons to Explorer when they see this message.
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

    /// <summary>Waits for the DuskBar process to end by any means, then restores the taskbar if it did not.</summary>
    public static int RunWatchdog(int pid)
    {
        try
        {
            using Process bar = Process.GetProcessById(pid);
            bar.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        RestoreIfNeeded();
        return 0;
    }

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
