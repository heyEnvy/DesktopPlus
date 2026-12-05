using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using DuskBar.Bar;
using DuskBar.Config;
using DuskBar.Input;
using DuskBar.Tasks;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Launcher;

/// <summary>An app in the launcher. <see cref="Item"/> loads its icon lazily for the bindings.</summary>
/// <summary>A launcher entry: an installed app (with its shell item), or a settings page (no item).</summary>
public sealed record LauncherApp(string Name, string LaunchPath, ShellItem? Item, IReadOnlyList<string> Keywords)
{
    public LauncherApp(string name, string launchPath, ShellItem item) : this(name, launchPath, item, []) { }

    public bool IsSetting => Item == null;
}

/// <summary>
/// DuskBar's Start: pinned apps, every installed app (desktop and Store, the same list Windows Start
/// uses), instant search and power options. Created once and hidden between uses so it opens instantly.
/// </summary>
public partial class LauncherWindow : Window
{
    private static readonly TimeSpan IndexMaxAge = TimeSpan.FromMinutes(10);

    private ShellFolder? _appsFolder;
    private List<LauncherApp> _apps = new();
    private DateTime _indexedAt = DateTime.MinValue;

    public LauncherWindow()
    {
        InitializeComponent();
        UserName.Text = Environment.UserName;
        SourceInitialized += (_, _) => Dwm.RoundCorners(new WindowInteropHelper(this).Handle);
    }

    public void ShowFor(Taskbar bar)
    {
        if (_apps.Count == 0)
        {
            LoadIndex();
        }

        Query.Text = "";
        ShowHome();
        Scroller.ScrollToTop();

        Show();
        Place(bar);
        BringToForeground();
        Query.Focus();

        // A stale list still opens instantly; it's refreshed once the launcher is on screen.
        if (DateTime.Now - _indexedAt > IndexMaxAge)
        {
            Dispatcher.BeginInvoke(LoadIndex, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void LoadIndex()
    {
        try
        {
            _appsFolder?.Dispose();
            _appsFolder = new ShellFolder("shell:AppsFolder", IntPtr.Zero, false, false);
            _apps = _appsFolder.Files
                .Where(f => !string.IsNullOrWhiteSpace(f.DisplayName))
                .Select(f => new LauncherApp(f.DisplayName, Apps.AppsFolderPrefix + f.Path, f))
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _indexedAt = DateTime.Now;
            AllList.ItemsSource = _apps;
        }
        catch (Exception ex)
        {
            Log.Error("App index failed", ex);
        }
    }

    private void ShowHome()
    {
        var pinned = Settings.Instance.LauncherPinned
            .Select(p => new LauncherApp(Apps.DisplayNameOf(p), p, Apps.ItemOf(p)))
            .ToList();
        PinnedList.ItemsSource = pinned;
        PinnedEmpty.Visibility = pinned.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HomeView.Visibility = Visibility.Visible;
        Results.Visibility = Visibility.Collapsed;
    }

    private void Place(Taskbar bar)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        double scale = bar.DpiScale;
        // Anchor to the bar's live rectangle; the screen's cached work area predates the bar.
        var screen = bar.Screen.Bounds;
        var edge = bar.WindowRect;
        int w = (int)(ActualWidth * scale), h = (int)(ActualHeight * scale), gap = (int)(12 * scale);
        bool centered = Settings.Instance.Alignment == TaskAlignment.Center;

        int x = centered ? screen.Left + (screen.Width - w) / 2 : screen.Left + gap;
        int y = edge.Top - h - gap;
        switch (Settings.Instance.Edge)
        {
            case AppBarEdge.Top:
                y = edge.Bottom + gap;
                break;
            case AppBarEdge.Left:
                x = edge.Right + gap;
                y = centered ? screen.Top + (screen.Height - h) / 2 : screen.Top + gap;
                break;
            case AppBarEdge.Right:
                x = edge.Left - w - gap;
                y = centered ? screen.Top + (screen.Height - h) / 2 : screen.Top + gap;
                break;
        }

        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, (int)(SetWindowPosFlags.SWP_NOSIZE | SetWindowPosFlags.SWP_NOZORDER));
    }

    // Windows only lets the process that got the last input take the foreground. A tapped
    // unassigned key makes that us when opened from the Win key hook.
    private void BringToForeground()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (!SetForegroundWindow(hwnd))
        {
            ShellKeys.Tap(ShellKeys.MaskKey);
            SetForegroundWindow(hwnd);
        }

        Activate();
    }

    private void Window_Deactivated(object? sender, EventArgs e) => Hide();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                e.Handled = true;
                break;
            case Key.Down when Results.IsVisible:
                Results.SelectedIndex = Math.Min(Results.Items.Count - 1, Results.SelectedIndex + 1);
                Results.ScrollIntoView(Results.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up when Results.IsVisible:
                Results.SelectedIndex = Math.Max(0, Results.SelectedIndex - 1);
                Results.ScrollIntoView(Results.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter when Results.IsVisible && Results.SelectedItem is LauncherApp app:
                Launch(app, asAdmin: Keyboard.Modifiers.HasFlag(ModifierKeys.Control | ModifierKeys.Shift));
                e.Handled = true;
                break;
        }
    }

    private void Query_TextChanged(object sender, TextChangedEventArgs e)
    {
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Query.Text.Trim().Length == 0)
        {
            ShowHome();
            return;
        }

        HomeView.Visibility = Visibility.Collapsed;
        Results.Visibility = Visibility.Visible;
        Results.ItemsSource = AppSearch.Rank(_apps.Concat(SettingsCatalog.Pages), a => a.Name, a => a.Keywords, Query.Text);
        Results.SelectedIndex = 0;
        Scroller.ScrollToTop();
    }

    private void App_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is LauncherApp app)
        {
            Launch(app, asAdmin: false);
        }
    }

    private void Launch(LauncherApp app, bool asAdmin)
    {
        Hide();
        if (app.LaunchPath == SettingsCatalog.DuskBarSettings)
        {
            SettingsWindow.Open();
            return;
        }

        Apps.Launch(app.LaunchPath, asAdmin: asAdmin);
    }

    private void App_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var button = (Button)sender;
        if (button.DataContext is not LauncherApp app)
        {
            return;
        }

        var menu = button.ContextMenu;
        menu.Items.Clear();
        if (app.IsSetting)
        {
            // Settings pages aren't apps: nothing to pin or locate.
            e.Handled = true;
            return;
        }

        var start = Settings.Instance.LauncherPinned;
        var bar = Settings.Instance.Pinned;
        menu.Items.Add(start.Contains(app.LaunchPath)
            ? TaskButton.Item("Unpin from Start", () => { start.Remove(app.LaunchPath); ShowHome(); })
            : TaskButton.Item("Pin to Start", () => { start.Add(app.LaunchPath); ShowHome(); }));
        menu.Items.Add(bar.Contains(app.LaunchPath)
            ? TaskButton.Item("Unpin from taskbar", () => bar.Remove(app.LaunchPath))
            : TaskButton.Item("Pin to taskbar", () => bar.Add(app.LaunchPath)));
        menu.Items.Add(new Separator());
        menu.Items.Add(TaskButton.Item("Run as administrator", () => Launch(app, asAdmin: true)));
        menu.Items.Add(TaskButton.Item("Open file location", () => { Hide(); Apps.OpenFileLocation(app.LaunchPath); }));
    }

    private void Explorer_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        Apps.Launch("explorer.exe");
    }

    private void SettingsApp_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        Apps.Launch("ms-settings:");
    }

    private void Power_Click(object sender, RoutedEventArgs e)
    {
        var menu = PowerButton.ContextMenu;
        menu.Items.Clear();
        menu.Items.Add(TaskButton.Item("Lock", ShellHelper.Lock));
        menu.Items.Add(TaskButton.Item("Sign out", ShellHelper.Logoff));
        menu.Items.Add(new Separator());
        if (PowerHelper.CanSleep())
        {
            menu.Items.Add(TaskButton.Item("Sleep", PowerHelper.Sleep));
        }

        if (PowerHelper.CanHibernate())
        {
            menu.Items.Add(TaskButton.Item("Hibernate", PowerHelper.Hibernate));
        }

        menu.Items.Add(TaskButton.Item("Restart", PowerHelper.Reboot));
        menu.Items.Add(TaskButton.Item("Shut down", PowerHelper.Shutdown));
        menu.PlacementTarget = PowerButton;
        menu.IsOpen = true;
    }
}
