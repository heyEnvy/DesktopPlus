using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DesktopPlus.Bar;
using ManagedShell.ShellFolders;
using static ManagedShell.Interop.NativeMethods;

namespace DesktopPlus.Launcher;

public partial class SearchWindow : Window
{
    private readonly DispatcherTimer _fileDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly List<ShellItem> _fileItems = [];
    private DateTime _hiddenAt;
    private int _queryVersion;
    private SearchCategory _category;
    private long _instantMs;

    public SearchWindow()
    {
        InitializeComponent();
        Themes.ThemeManager.PinDark(this);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _hiddenAt = DateTime.Now;
            }
        };
        _fileDelay.Tick += (_, _) =>
        {
            _fileDelay.Stop();
            SearchFiles();
        };
        Task.Run(() => SearchSources.Files("warm", SearchCategory.All));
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

        ((RadioButton)Categories.Children[0]).IsChecked = true;
        Query.Text = "";
        Show();
        Place(bar);
        AppIndex.BringToForeground(this);
        Query.Focus();
        RiseIn();

        if (AppIndex.IsStale)
        {
            Dispatcher.BeginInvoke(AppIndex.Load, DispatcherPriority.ApplicationIdle);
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
        if (!DesktopPlus.Config.Performance.Animations)
        {
            Body.BeginAnimation(OpacityProperty, null);
            Rise.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        Rise.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void Query_TextChanged(object sender, TextChangedEventArgs e)
    {
        Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }

    private void Category_Checked(object sender, RoutedEventArgs e)
    {
        _category = Enum.Parse<SearchCategory>((string)((RadioButton)sender).Tag);
        if (IsLoaded)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        _queryVersion++;
        _fileDelay.Stop();
        if (Query.Text.Trim().Length == 0)
        {
            ShowHits([]);
            return;
        }

        var clock = Stopwatch.StartNew();
        var hits = SearchSources.Instant(Query.Text, _category);
        _instantMs = clock.ElapsedMilliseconds;
        ShowHits(hits);
        ShowStats(hits.Count, _instantMs);
        if (SearchSources.WantsFiles(Query.Text, _category))
        {
            _fileDelay.Start();
        }
    }

    private void ShowStats(int count, long ms)
    {
        long ram = Process.GetCurrentProcess().PrivateMemorySize64 / (1024 * 1024);
        Stats.Text = $"{count} {(count == 1 ? "result" : "results")} in {ms} ms  ·  {ram} MB RAM";
    }

    private async void SearchFiles()
    {
        int version = _queryVersion;
        string query = Query.Text;
        SearchCategory category = _category;
        var clock = Stopwatch.StartNew();
        var files = await Task.Run(() => SearchSources.Files(query, category));
        if (version != _queryVersion || files.Count == 0)
        {
            return;
        }

        var hits = files.Select(f => SearchSources.FromFile(f.Path, f.Name, f.Folder)).Where(h => SearchSources.Fits(h, category)).ToList();
        int selected = Results.SelectedIndex;
        List<SearchHit> all = [.. SearchSources.Instant(query, category), .. hits];
        ShowHits(all, hits);
        ShowStats(all.Count, _instantMs + clock.ElapsedMilliseconds);
        if (selected > 0 && selected < Results.Items.Count)
        {
            Select(selected);
        }
    }

    private void ShowHits(IReadOnlyList<SearchHit> hits, IReadOnlyList<SearchHit>? fileHits = null)
    {
        foreach (var item in _fileItems)
        {
            item.Dispose();
        }

        _fileItems.Clear();
        _fileItems.AddRange(fileHits?.Select(h => h.Item).OfType<ShellItem>() ?? []);

        ResultsPanel.Visibility = Query.Text.Trim().Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Results.ItemsSource = hits;
        NoResults.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (hits.Count > 0)
        {
            Results.SelectedIndex = 0;
            Results.ScrollIntoView(hits[0]);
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
            case Key.Tab:
                int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
                int chips = Categories.Children.Count;
                ((RadioButton)Categories.Children[((int)_category + step + chips) % chips]).IsChecked = true;
                break;
            case Key.Down when count > 0:
                Select((Results.SelectedIndex + 1) % count);
                break;
            case Key.Up when count > 0:
                Select((Results.SelectedIndex - 1 + count) % count);
                break;
            case Key.Enter when Results.SelectedItem is SearchHit hit:
                var modifiers = Keyboard.Modifiers;
                Hide();
                Action action = modifiers switch
                {
                    ModifierKeys.Control | ModifierKeys.Shift when hit.Admin != null => hit.Admin,
                    ModifierKeys.Control when hit.Reveal != null => hit.Reveal,
                    _ => hit.Open,
                };
                action();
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
        if ((e.OriginalSource as FrameworkElement)?.DataContext is SearchHit hit)
        {
            Hide();
            hit.Open();
        }
    }
}
