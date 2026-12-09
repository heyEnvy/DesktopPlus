using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Glass;
using DesktopPlus.Tasks;
using ManagedShell.AppBar;
using ManagedShell.Common.Helpers;
using ManagedShell.ShellFolders;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Launcher;

public sealed record LauncherApp(string Name, string LaunchPath, ShellItem? Item, IReadOnlyList<string> Keywords)
{
    public LauncherApp(string name, string launchPath, ShellItem item) : this(name, launchPath, item, []) { }

    public bool IsSetting => Item == null;
}

public partial class LauncherWindow : Window
{
    // Transparent margin around the card, for the shadow and the glass halo (matches the XAML).
    private const double Gutter = 32;

    private readonly WindowGlass _glass;

    public LauncherWindow()
    {
        InitializeComponent();
        UserName.Text = HeaderName.Text = Environment.UserName;
        _glass = new WindowGlass(this, Glass);
        LocationChanged += (_, _) => _glass.Update(IsVisible);
        IsVisibleChanged += (_, _) => _glass.Update(IsVisible);
        Closed += (_, _) => _glass.Dispose();
    }

    // Themes opt in with PopupGlassBackground (glass), PopupSheen / PopupInnerBorder (Aero gloss, also used by the Explorer),
    // and LauncherHeaderBackground / LauncherFooterBackground / LauncherHeaderRule (XP-style header and footer).
    private void ApplyTheme()
    {
        double radius = TryFindResource("PopupCornerRadius") is CornerRadius corner ? corner.TopLeft : 8;
        bool glass = _glass.Apply(radius, TryFindResource("PopupGlassBackground") != null);
        Card.SetResourceReference(Border.BackgroundProperty, glass ? "PopupGlassBackground" : "PopupBackground");
        Shadow.Visibility = glass ? Visibility.Collapsed : Visibility.Visible;

        bool header = TryFindResource("LauncherHeaderBackground") != null;
        Header.Visibility = header ? Visibility.Visible : Visibility.Collapsed;
        FooterUser.Visibility = header ? Visibility.Collapsed : Visibility.Visible;
    }

    public void ShowFor(Taskbar bar)
    {
        if (AppIndex.Apps.Count == 0)
        {
            LoadIndex();
        }

        Query.Text = "";
        ShowHome();
        Scroller.ScrollToTop();
        ApplyTheme();

        Show();
        Place(bar);
        _glass.Update(true);
        AppIndex.BringToForeground(this);
        Query.Focus();

        if (AppIndex.IsStale)
        {
            Dispatcher.BeginInvoke(LoadIndex, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void LoadIndex()
    {
        AppIndex.Load();
        AllList.ItemsSource = AppIndex.Apps;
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

        var screen = bar.Screen.Bounds;
        var edge = bar.WindowRect;
        int w = (int)(ActualWidth * scale), h = (int)(ActualHeight * scale), gap = (int)(12 * scale) - (int)(Gutter * scale);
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
        Results.ItemsSource = AppIndex.Search(Query.Text);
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
        AppIndex.Launch(app, asAdmin);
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
        Explorer.ExplorerWindow.Open();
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
