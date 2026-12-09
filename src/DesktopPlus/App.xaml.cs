using System.Windows;
using System.Windows.Threading;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Safety;
using DesktopPlus.Themes;
using ManagedShell;
using ManagedShell.Common.Enums;
using ManagedShell.Common.Helpers;
using ManagedShell.Interop;
using ManagedShell.WindowsTray;

namespace DesktopPlus;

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

        TaskbarGuard.SaveOriginalState();

        if (Environment.GetEnvironmentVariable("DESKTOPPLUS_DEBUG") == "1")
        {
            var trace = new ManagedShell.Common.Logging.Observers.FileLog(Path.Combine(AppPaths.DataDir, "managedshell.log"));
            trace.Open();
            ManagedShell.Common.Logging.ShellLogger.Severity = ManagedShell.Common.Logging.LogSeverity.Debug;
            ManagedShell.Common.Logging.ShellLogger.Attach(trace);
        }

        ApplyFirstRunDefaults();
        ThemeManager.Apply(Settings.Instance.Theme);
        AccentColor.Start();
        Performance.Start();

        ShellConfig config = ShellManager.DefaultShellConfig;
        config.PinnedNotifyIcons = Settings.Instance.PinnedTrayIcons.ToArray();
        config.MultiMonAwareTasksService = true;
        config.TaskIconSize = IconSize.Large;
        _shell = new ShellManager(config);
        _shell.ExplorerHelper.HideExplorerTaskbar = true;
        Settings.Instance.PinnedTrayIcons.CollectionChanged += (_, _) =>
            _shell.NotificationArea.SetPinnedIcons(Settings.Instance.PinnedTrayIcons.ToArray());

        ChangeWindowMessageFilterEx(_shell.NotificationArea.Handle, WM_COPYDATA, MSGFLT_ALLOW, IntPtr.Zero);

        _bars = new BarManager(_shell);
        Widgets.WidgetManager.Start();
        Wallpaper.LiveWallpaper.Start();

        ExplorerLink.Listen(path => Dispatcher.BeginInvoke(() => OpenFolder(path)));
        if (Program.PendingExplore != null)
        {
            OpenFolder(Program.PendingExplore);
        }

        // Also when off: a leftover override would send every folder double-click through Desktop+ and back to Windows Explorer as a new tab.
        bool explorerDefault = Settings.Instance.ExplorerDefault && Settings.Instance.ExplorerEnabled;
        Task.Run(() => ExplorerDefault.Apply(explorerDefault));

        Settings.Instance.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(Settings.ExplorerDefault) or nameof(Settings.ExplorerEnabled))
            {
                bool on = Settings.Instance.ExplorerDefault && Settings.Instance.ExplorerEnabled;
                Task.Run(() => ExplorerDefault.Apply(on));
            }

            if (args.PropertyName == nameof(Settings.RunAtStartup))
            {
                bool enabled = Settings.Instance.RunAtStartup;
                Task.Run(() => Config.Startup.Apply(enabled));
            }
        };

        if (Settings.Instance.RunAtStartup)
        {
            Task.Run(() => Config.Startup.Apply(true));
        }

        Log.Info("Started");
    }

    private static void OpenFolder(string path) =>
        Explorer.ExplorerWindow.Open(File.Exists(path) ? Path.GetDirectoryName(path) : path);

    private static void ApplyFirstRunDefaults()
    {
        Settings s = Settings.Instance;
        if (!s.WindowsSettingsImported)
        {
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

    private void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        if (Settings.Instance.RunAtStartup)
        {
            Settings.Instance.SaveNow();
            TaskbarGuard.KeepHiddenUntilNextLaunch();
            Log.Info("Session ending; Windows taskbar kept hidden");
            return;
        }

        Cleanup();
    }

    private void Cleanup()
    {
        if (_exited)
        {
            return;
        }

        _exited = true;
        Settings.Instance.SaveNow();

        TaskbarGuard.ConsumeKeepHidden();
        Wallpaper.LiveWallpaper.Stop();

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

        TaskbarGuard.RestoreIfNeeded();
        Log.Info("Exited");
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Unhandled", e.Exception);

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
