using DesktopPlus.Config;
using DesktopPlus.Safety;

namespace DesktopPlus;

internal static class Program
{
    private static Mutex? _instanceMutex;

    public static string? PendingExplore { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--watchdog" && int.TryParse(args[1], out int pid))
        {
            return TaskbarGuard.RunWatchdog(pid);
        }

        _instanceMutex = new Mutex(true, "DesktopPlus.SingleInstance", out bool isFirst);
        string? explore = ExplorerDefault.PathFrom(args);
        if (!isFirst)
        {
            return explore != null && ExplorerLink.Send(explore) ? 0 : 1;
        }

        PendingExplore = explore;
        WaitForExplorer();

        if (!TaskbarGuard.ConsumeKeepHidden())
        {
            TaskbarGuard.RestoreIfNeeded();
        }

        TaskbarGuard.StartWatchdog();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static void WaitForExplorer()
    {
        for (int waited = 0; waited < 30_000; waited += 50)
        {
            if (ManagedShell.Interop.NativeMethods.FindWindow("Shell_TrayWnd", null) != IntPtr.Zero &&
                ManagedShell.Interop.NativeMethods.GetShellWindow() != IntPtr.Zero)
            {
                return;
            }

            Thread.Sleep(50);
        }
    }
}
