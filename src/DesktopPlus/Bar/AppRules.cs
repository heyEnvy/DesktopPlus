using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DesktopPlus.Config;

namespace DesktopPlus.Bar;

internal sealed class AppRules : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;
    private readonly WinEventProc _proc;
    private readonly IntPtr _hook;
    private string _app = "";

    public AppRules()
    {
        _proc = (_, _, hwnd, _, _, _, _) => Check(hwnd);
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        Settings.Instance.PropertyChanged += Settings_PropertyChanged;
        Check(GetForegroundWindow());
    }

    public event Action? Changed;

    public AppRule? Active { get; private set; }

    public static AppRule? Match(IEnumerable<AppRule> rules, string app) =>
        rules.FirstOrDefault(r => string.Equals(Path.GetFileNameWithoutExtension(r.App.Trim()), app, StringComparison.OrdinalIgnoreCase));

    public void Dispose()
    {
        Settings.Instance.PropertyChanged -= Settings_PropertyChanged;
        UnhookWinEvent(_hook);
    }

    private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Settings.AppRules))
        {
            Update(_app);
        }
    }

    private void Check(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var name = new StringBuilder(64);
        GetClassName(hwnd, name, name.Capacity);
        GetWindowThreadProcessId(hwnd, out uint pid);
        // The bar, the desktop and our own windows keep the current rule.
        if (name.ToString() is "Shell_TrayWnd" or "Progman" or "WorkerW" || pid == Environment.ProcessId)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById((int)pid);
            Update(process.ProcessName);
        }
        catch (ArgumentException)
        {
        }
    }

    private void Update(string app)
    {
        _app = app;
        AppRule? rule = Match(Settings.Instance.AppRules, app);
        if (rule != Active)
        {
            Active = rule;
            Changed?.Invoke();
        }
    }

    private delegate void WinEventProc(IntPtr hook, uint type, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
}
