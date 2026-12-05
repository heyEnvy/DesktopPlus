using DuskBar.Safety;

namespace DuskBar;

internal static class Program
{
    private static Mutex? _instanceMutex;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--watchdog" && int.TryParse(args[1], out int pid))
        {
            return TaskbarGuard.RunWatchdog(pid);
        }

        _instanceMutex = new Mutex(true, "DuskBar.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            return 1;
        }


        // A taskbar left behind from an earlier crash is put back before anything else runs.
        TaskbarGuard.RestoreIfNeeded();
        TaskbarGuard.StartWatchdog();

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
