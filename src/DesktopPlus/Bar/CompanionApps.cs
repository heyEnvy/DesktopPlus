using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows.Input;
using ManagedShell.Common.Helpers;
using Microsoft.Win32;

namespace DesktopPlus.Bar;

/// <summary>One item of an app's tray menu. Texts are what the real menu may call it; a trailing * matches any ending.</summary>
internal sealed record TrayEntry(string Display, params string[] Texts);

/// <summary>A small separate Windows tool that Desktop+ can find, start, stop and download. Repo is null until it has a GitHub release.</summary>
internal sealed record Companion(string Name, string Blurb, string Exe, string? Repo, TrayEntry[] Menu);

internal static class CompanionApps
{
    private const string Owner = "heyEnvy";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static readonly TrayEntry Startup = new("Start with Windows", "Start with Windows");

    public static readonly Companion[] All =
    [
        new("CleanLink", "Strips tracking junk from links as you copy them. Lives in the tray.", "CleanLink.exe", "CleanLink",
        [
            new("Pause or resume", "Pause", "Start"),
            new("Open inclusive list", "Open inclusive list*"),
            new("Open exclusive list", "Open exclusive list*"),
            Startup,
            new("Quit", "Quit"),
        ]),
        new("ColorPick", "Press Ctrl+Alt+C, click any pixel, and its #RRGGBB color is copied.", "colorpick.exe", null,
        [
            new("Pick color", "Pick color*"),
            Startup,
            new("Exit", "Exit"),
        ]),
        new("SnapSet", "Snap windows into layouts with a keyboard-first picker. Alt+Z by default.", "SnapSet.exe", "SnapSet",
        [
            new("Open the picker", "Open*"),
            new("Settings…", "Settings*"),
            new("Exit", "Exit"),
        ]),
        new("unLocked", "Shows what is locking a file, folder or drive, and helps you free it.", "unLocked.exe", "unLocked",
        [
            new("Ports in use…", "Ports in use*"),
            Startup,
            new("Exit", "Exit"),
        ]),
    ];

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    private static string InstallDir(Companion app) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopPlus", "Apps", app.Name);

    public static bool IsRunning(Companion app) => Processes(app).Length > 0;

    /// <summary>Where the exe is: the running copy, then a startup entry that points at it, then the folder Desktop+ installs into.</summary>
    public static string? FindExe(Companion app)
    {
        foreach (Process p in Processes(app))
        {
            try
            {
                if (p.MainModule?.FileName is { } running)
                {
                    return running;
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // An elevated copy hides its path from us; fall through to the other places.
            }
        }

        using (RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey))
        {
            foreach (string name in run?.GetValueNames() ?? [])
            {
                if (run!.GetValue(name) is string command && command.Contains(app.Exe, StringComparison.OrdinalIgnoreCase))
                {
                    string path = command.Trim().Trim('"');
                    int end = path.IndexOf(app.Exe, StringComparison.OrdinalIgnoreCase) + app.Exe.Length;
                    path = path[..end].Trim('"');
                    if (File.Exists(path))
                    {
                        return path;
                    }
                }
            }
        }

        string installed = Path.Combine(InstallDir(app), app.Exe);
        return File.Exists(installed) ? installed : null;
    }

    public static void Start(string exe)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)! });
        }
        catch (Exception ex)
        {
            Log.Error($"Could not start {exe}", ex);
        }
    }

    /// <summary>False when a copy could not be closed, which is the case for one running as administrator.</summary>
    public static bool Stop(Companion app)
    {
        bool all = true;
        foreach (Process p in Processes(app))
        {
            try
            {
                p.Kill();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                all = false;
            }
        }

        return all;
    }

    /// <summary>Downloads the latest release exe from GitHub into Desktop+'s own folder and returns its path.</summary>
    public static async Task<string> InstallAsync(Companion app)
    {
        string url = $"https://github.com/{Owner}/{app.Repo}/releases/latest/download/{app.Exe}";
        byte[] bytes = await Http.GetByteArrayAsync(url);
        if (bytes.Length < 1024)
        {
            throw new IOException("The download was empty.");
        }

        string folder = InstallDir(app);
        Directory.CreateDirectory(folder);
        string exe = Path.Combine(folder, app.Exe);
        string temp = exe + ".download";
        await File.WriteAllBytesAsync(temp, bytes);
        File.Move(temp, exe, overwrite: true);
        return exe;
    }

    /// <summary>Right-clicks the app's own tray icon so it shows its real tray menu (pause, settings, exit...) at the cursor.</summary>
    public static bool OpenTrayMenu(Companion app)
    {
        var icon = App.Shell.NotificationArea.TrayIcons.FirstOrDefault(i => string.Equals(System.IO.Path.GetFileName(i.Path), app.Exe, StringComparison.OrdinalIgnoreCase));
        if (icon == null)
        {
            return false;
        }

        foreach (Process p in Processes(app))
        {
            AllowSetForegroundWindow(p.Id); // lets the app's menu take focus, so it closes when you click away
        }

        uint cursor = MouseHelper.GetCursorPositionParam();
        int doubleClick = System.Windows.Forms.SystemInformation.DoubleClickTime;
        icon.IconMouseDown(MouseButton.Right, cursor, doubleClick);
        icon.IconMouseUp(MouseButton.Right, cursor, doubleClick);
        return true;
    }

    /// <summary>Opens the app's real tray menu, finds the item by its text and selects it with the keyboard, so the app runs its own command.</summary>
    public static async Task<bool> ChooseTrayItemAsync(Companion app, TrayEntry entry)
    {
        if (!OpenTrayMenu(app))
        {
            return false;
        }

        var pids = Processes(app).Select(p => (uint)p.Id).ToHashSet();
        IntPtr popup = IntPtr.Zero;
        for (int i = 0; i < 30 && popup == IntPtr.Zero; i++)
        {
            await Task.Delay(50);
            popup = FindPopup(pids);
        }

        if (popup == IntPtr.Zero)
        {
            return false;
        }

        IntPtr menu = SendMessage(popup, MN_GETHMENU, IntPtr.Zero, IntPtr.Zero);
        int steps = 0;
        bool found = false;
        for (int i = 0, count = menu == IntPtr.Zero ? 0 : GetMenuItemCount(menu); i < count && !found; i++)
        {
            var info = new MENUITEMINFO { cbSize = Marshal.SizeOf<MENUITEMINFO>(), fMask = MIIM_FTYPE | MIIM_STRING, dwTypeData = new string('\0', 256), cch = 255 };
            if (!GetMenuItemInfo(menu, i, true, ref info) || (info.fType & MFT_SEPARATOR) != 0)
            {
                continue;
            }

            steps++; // keyboard navigation skips separators, so only real items count
            string text = info.dwTypeData.Split('\0')[0].Split('\t')[0];
            found = entry.Texts.Any(t => t.EndsWith('*') ? text.StartsWith(t[..^1], StringComparison.OrdinalIgnoreCase) : text.Equals(t, StringComparison.OrdinalIgnoreCase));
        }

        for (int i = 0; i < (found ? steps : 1); i++)
        {
            Key(found ? VK_DOWN : VK_ESCAPE);
        }

        if (found)
        {
            Key(VK_RETURN);
        }

        return found;
    }

    /// <summary>True when the exe has a Windows startup entry, which is what its "Start with Windows" item shows.</summary>
    public static bool StartsWithWindows(Companion app)
    {
        using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
        return (run?.GetValueNames() ?? []).Any(n => run!.GetValue(n) is string c && c.Contains(app.Exe, StringComparison.OrdinalIgnoreCase));
    }

    private static IntPtr FindPopup(HashSet<uint> pids)
    {
        IntPtr w = IntPtr.Zero;
        while ((w = FindWindowEx(IntPtr.Zero, w, "#32768", null)) != IntPtr.Zero)
        {
            GetWindowThreadProcessId(w, out uint pid);
            if (IsWindowVisible(w) && pids.Contains(pid))
            {
                return w;
            }
        }

        return IntPtr.Zero;
    }

    private static void Key(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 2, UIntPtr.Zero);
    }

    private const uint MN_GETHMENU = 0x01E1, MIIM_FTYPE = 0x100, MIIM_STRING = 0x40, MFT_SEPARATOR = 0x800;
    private const byte VK_DOWN = 0x28, VK_RETURN = 0x0D, VK_ESCAPE = 0x1B;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MENUITEMINFO
    {
        public int cbSize;
        public uint fMask, fType, fState, wID;
        public IntPtr hSubMenu, hbmpChecked, hbmpUnchecked, dwItemData;
        public string dwTypeData;
        public int cch;
        public IntPtr hbmpItem;
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMenuItemInfo(IntPtr menu, int item, bool byPosition, ref MENUITEMINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    public static string SourceOf(Companion app) => $"github.com/{Owner}/{app.Repo}";

    private static Process[] Processes(Companion app) => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app.Exe));
}
