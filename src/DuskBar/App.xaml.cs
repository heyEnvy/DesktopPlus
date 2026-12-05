using System.Windows;
using System.Windows.Threading;
using DuskBar.Bar;
using DuskBar.Config;
using DuskBar.Safety;
using DuskBar.Themes;
using ManagedShell;
using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTray;

namespace DuskBar;

public partial class App : Application
{
    private ShellManager? _shell;
    private BarManager? _bars;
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

        // Set DUSKBAR_DEBUG=1 to get ManagedShell's own trace (tray, tasks, appbar) next to duskbar.log.
        if (Environment.GetEnvironmentVariable("DUSKBAR_DEBUG") == "1")
        {
            var trace = new ManagedShell.Common.Logging.Observers.FileLog(Path.Combine(AppPaths.DataDir, "managedshell.log"));
            trace.Open();
            ManagedShell.Common.Logging.ShellLogger.Severity = ManagedShell.Common.Logging.LogSeverity.Debug;
            ManagedShell.Common.Logging.ShellLogger.Attach(trace);
        }

        ApplyFirstRunDefaults();
        ThemeManager.Apply(Settings.Instance.Theme);

        ShellConfig config = ShellManager.DefaultShellConfig;
        config.PinnedNotifyIcons = Settings.Instance.PinnedTrayIcons.ToArray();
        config.MultiMonAwareTasksService = true;
        config.TaskIconSize = IconSize.Large;
        _shell = new ShellManager(config);
        _shell.ExplorerHelper.HideExplorerTaskbar = true;
        Settings.Instance.PinnedTrayIcons.CollectionChanged += (_, _) =>
            _shell.NotificationArea.SetPinnedIcons(Settings.Instance.PinnedTrayIcons.ToArray());

        // If DuskBar runs as admin, Windows blocks normal apps from sending it tray icons. Let them through.
        ChangeWindowMessageFilterEx(_shell.NotificationArea.Handle, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero);

        _bars = new BarManager(_shell);

        Settings.Instance.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Settings.RunAtStartup))
            {
                Config.Startup.Apply(Settings.Instance.RunAtStartup);
            }
        };

        // Keeps the startup entry pointing at this exe if DuskBar was moved or updated.
        if (Settings.Instance.RunAtStartup)
        {
            Config.Startup.Apply(true);
        }

        Log.Info("Started");
    }

    /// <summary>On first run, start from what Windows already had: its taskbar pins and visible tray icons.</summary>
    private static void ApplyFirstRunDefaults()
    {
        Settings s = Settings.Instance;
        if (!s.WindowsSettingsImported)
        {
            // Start out looking like the user's Windows taskbar: same edge, alignment, buttons and options.
            WindowsTaskbarSettings.Read(TaskbarGuard.OriginalAutoHide()).ApplyTo(s);
            s.WindowsSettingsImported = true;
        }

        if (s.PinsImported)
        {
            return;
        }

        foreach (string pin in Tasks.Apps.WindowsTaskbarPins())
        {
            s.Pinned.Add(pin);
        }

        foreach (string icon in NotificationArea.DEFAULT_PINNED)
        {
            s.PinnedTrayIcons.Add(icon);
        }

        s.PinsImported = true;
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
            _bars?.Dispose();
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

    private const uint WM_COPYDATA = 0x004A;
    private const uint MSGFLT_ALLOW = 1;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr changeInfo);
}
