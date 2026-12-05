using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using DuskBar.Bar;
using DuskBar.Tasks;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Launcher;

public partial class SearchWindow : Window
{
    private DateTime _hiddenAt;

    public SearchWindow()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _hiddenAt = DateTime.Now;
            }
        };
    }

    public void Toggle(Taskbar bar)
    {
        if (IsVisible || DateTime.Now - _hiddenAt < TimeSpan.FromMilliseconds(250))
        {
            Hide();
            return;
        }

        if (AppIndex.Apps.Count == 0)
        {
            AppIndex.Load();
        }

        Query.Text = "";
        Show();
        Place(bar);
        AppIndex.BringToForeground(this);
        Query.Focus();
        RiseIn();

        if (AppIndex.IsStale)
        {
            Dispatcher.BeginInvoke(AppIndex.Load, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    private void Place(Taskbar bar)
    {
        var screen = bar.Screen.Bounds;
        int w = (int)(ActualWidth * bar.DpiScale);
        int x = screen.Left + (screen.Width - w) / 2;
        int y = screen.Top + screen.Height / 4;
        SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0,
            (int)(SetWindowPosFlags.SWP_NOSIZE | SetWindowPosFlags.SWP_NOZORDER));
    }

    private void RiseIn()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        Rise.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void Query_TextChanged(object sender, TextChangedEventArgs e)
    {
        bool empty = Query.Text.Trim().Length == 0;
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ResultsPanel.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (empty)
        {
            Results.ItemsSource = null;
            return;
        }

        var found = AppIndex.Search(Query.Text);
        Results.ItemsSource = found;
        Results.SelectedIndex = 0;
        NoResults.Visibility = found.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (found.Count > 0)
        {
            Results.ScrollIntoView(found[0]);
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e) => Hide();

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        int count = Results.Items.Count;
        switch (e.Key)
        {
            case Key.Escape:
                Hide();
                break;
            case Key.Down when count > 0:
                Select((Results.SelectedIndex + 1) % count);
                break;
            case Key.Up when count > 0:
                Select((Results.SelectedIndex - 1 + count) % count);
                break;
            case Key.Enter when Results.SelectedItem is LauncherApp app:
                if (Keyboard.Modifiers == ModifierKeys.Control && !app.IsSetting)
                {
                    Hide();
                    Apps.OpenFileLocation(app.LaunchPath);
                }
                else
                {
                    Open(app, asAdmin: Keyboard.Modifiers.HasFlag(ModifierKeys.Control | ModifierKeys.Shift));
                }

                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Select(int index)
    {
        Results.SelectedIndex = index;
        Results.ScrollIntoView(Results.SelectedItem);
    }

    private void Results_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is LauncherApp app)
        {
            Open(app, asAdmin: false);
        }
    }

    private void Open(LauncherApp app, bool asAdmin)
    {
        Hide();
        AppIndex.Launch(app, asAdmin);
    }
}
