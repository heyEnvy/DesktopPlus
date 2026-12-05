using System.Windows;
using System.Windows.Threading;
using DuskBar.Config;
using DuskBar.Safety;
using ManagedShell;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;

namespace DuskBar;

public partial class App : Application
{
    private ShellManager? _shell;
    private bool _exited;

    public static ShellManager Shell => ((App)Current)._shell!;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Error("Fatal", args.ExceptionObject as Exception);
            TaskbarGuard.RestoreIfNeeded();
        };

        Settings.Load();

        EnvironmentHelper.IsAppRunningAsShell = NativeMethods.GetShellWindow() == IntPtr.Zero;

        // Must run before ShellManager creates its own Shell_TrayWnd, so the real one is found.
        TaskbarGuard.SaveOriginalState();

        ShellConfig config = ShellManager.DefaultShellConfig;
        config.PinnedNotifyIcons = Settings.Instance.PinnedTrayIcons.ToArray();
        _shell = new ShellManager(config);
        _shell.ExplorerHelper.HideExplorerTaskbar = true;

        Log.Info("Started");
    }

    public void Quit() => Shutdown();

    private void OnExit(object sender, ExitEventArgs e) => Cleanup();

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e) => Cleanup();

    private void Cleanup()
    {
        if (_exited)
        {
            return;
        }

        _exited = true;
        Settings.Instance.SaveNow();

        try
        {
            if (_shell != null)
            {
                _shell.AppBarManager.SignalGracefulShutdown();
                _shell.ExplorerHelper.HideExplorerTaskbar = false;
                _shell.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Shutdown", ex);
        }

        // After ManagedShell's own tray window is gone, so only Explorer's is found.
        TaskbarGuard.RestoreIfNeeded();
        Log.Info("Exited");
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled", e.Exception);

        // A broken render thread can't recover; anything else is logged and the bar keeps running.
        if (e.Exception.Message.StartsWith("UCEERR_RENDERTHREADFAILURE"))
        {
            Cleanup();
            System.Diagnostics.Process.Start(AppPaths.ExePath);
            Environment.Exit(1);
        }

        e.Handled = true;
    }
}
