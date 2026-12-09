using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPlus.Bar;
using DesktopPlus.Config;
using DesktopPlus.Glass;
using DesktopPlus.Tasks;
using DesktopPlus.Themes;
using Microsoft.VisualBasic.FileIO;

namespace DesktopPlus.Explorer;

public sealed partial class ExplorerWindow : Window
{
    private sealed record SideItem(string Name, string Path)
    {
        public ManagedShell.ShellFolders.ShellItem? Item => ExplorerEntry.ItemOf(Path, true, true);
    }

    private static ExplorerWindow? _open;

    private readonly WindowGlass _glass;
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly List<string> _history = [];
    private int _at = -1, _pendingAt = -1;
    private string _path = ExplorerPath.ThisPc;
    private List<ExplorerEntry> _all = [];
    private SortColumn _sort = SortColumn.Name;
    private bool _descending, _showHidden, _syncingSide;
    private CancellationTokenSource? _load;
    private double? _keepScroll;
    private FileSystemWatcher? _watcher;
    private ResourceDictionary? _theme;
    private string _themeName = "";

    private ExplorerWindow()
    {
        InitializeComponent();
        _glass = new WindowGlass(this, Glass);

        SourceInitialized += (_, _) => Dwm.RoundCorners(new WindowInteropHelper(this).Handle);
        Activated += (_, _) => ApplyTheme();
        SizeChanged += (_, _) => UpdateGlass();
        LocationChanged += (_, _) => UpdateGlass();
        StateChanged += (_, _) =>
        {
            // WindowChrome overhangs the screen by the resize border when maximized.
            Root.Margin = WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            UpdateGlass();
        };
        Settings.Instance.PropertyChanged += Settings_Changed;
        Closed += (_, _) =>
        {
            Settings.Instance.PropertyChanged -= Settings_Changed;
            _load?.Cancel();
            _watcher?.Dispose();
            _debounce.Stop();
            _glass.Dispose();
            _open = null;
        };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Reload();
        };

        _showHidden = Settings.Instance.ExplorerShowHidden;
        HiddenBox.IsChecked = _showHidden;
        ApplyOptions();
        QuickList.ItemsSource = QuickAccess();
        LoadDrives();
    }

    private static string StartFolder() => Settings.Instance.ExplorerStart switch
    {
        ExplorerStart.ThisPc => ExplorerPath.ThisPc,
        ExplorerStart.Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        ExplorerStart.Downloads => ExplorerPath.Downloads(),
        ExplorerStart.Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        _ => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    };

    // Explorer+ settings: column, row and sidebar choices go through window resources so the rows pick them up without a reload.
    private void ApplyOptions()
    {
        Settings s = Settings.Instance;
        void Column(string name, bool show, double width)
        {
            Resources[name + "Col"] = new GridLength(show ? width : 0);
            Resources[name + "Vis"] = show ? Visibility.Visible : Visibility.Collapsed;
        }

        Column("Date", s.ExplorerShowDate, 160);
        Column("Type", s.ExplorerShowType, 130);
        Column("Size", s.ExplorerShowSize, 110);
        Resources["RowHeight"] = s.ExplorerRows switch { ExplorerRows.Compact => 24.0, ExplorerRows.Spacious => 38.0, _ => 30.0 };
        SideCol.Width = new GridLength(s.ExplorerSidebar ? 220 : 0);
        SideRule.Width = new GridLength(s.ExplorerSidebar ? 1 : 0);
        SidePane.Visibility = s.ExplorerSidebar ? Visibility.Visible : Visibility.Collapsed;
        ApplyTheme();
    }

    private void Settings_Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName?.StartsWith("Explorer", StringComparison.Ordinal) != true)
        {
            return;
        }

        if (e.PropertyName == nameof(Settings.ExplorerShowHidden))
        {
            if (_showHidden != Settings.Instance.ExplorerShowHidden)
            {
                _showHidden = Settings.Instance.ExplorerShowHidden;
                HiddenBox.IsChecked = _showHidden;
                Reload();
            }
        }
        else
        {
            ApplyOptions();
        }
    }

    /// <summary>Opens the Desktop+ file explorer, or brings the open one forward. Without a path it starts in the user's folder.</summary>
    public static void Open(string? path = null)
    {
        if (!Settings.Instance.ExplorerEnabled)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", path == null ? "" : $"\"{path}\"") { UseShellExecute = true });
            return;
        }

        _open ??= new ExplorerWindow();
        ExplorerWindow window = _open;
        if (!window.IsVisible)
        {
            window.ApplyTheme();
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        if (path != null || window._at < 0)
        {
            window.Navigate(path ?? StartFolder());
        }
    }

    // Glass themes get glass behind the title bar and toolbar only; the file list stays a solid panel so text stays readable.
    private void ApplyTheme()
    {
        string name = Settings.Instance.ExplorerTheme;
        if (name != _themeName)
        {
            if (_theme != null)
            {
                Resources.MergedDictionaries.Remove(_theme);
                _theme = null;
            }

            if (name.Length > 0)
            {
                _theme = ThemeManager.ForWindow(name);
                Resources.MergedDictionaries.Add(_theme);
            }

            _themeName = name;
        }

        bool glass = _glass.Apply(0, Settings.Instance.ExplorerGlass && TryFindResource("PopupGlassBackground") != null);
        ChromeBg.SetResourceReference(Border.BackgroundProperty, glass ? "PopupGlassBackground" : "PopupBackground");
        UpdateGlass();
    }

    private void UpdateGlass() => _glass.Update(IsVisible && WindowState != WindowState.Minimized, (int)(130 * VisualTreeHelper.GetDpi(this).DpiScaleY));

    private static List<SideItem> QuickAccess()
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new (string, string)[]
        {
            ("Home", profile),
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            ("Downloads", ExplorerPath.Downloads()),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
        }
        .Where(f => f.Item2.Length > 0 && Directory.Exists(f.Item2))
        .Select(f => new SideItem(f.Item1, f.Item2))
        .ToList();
    }

    private async void LoadDrives()
    {
        try
        {
            List<ExplorerEntry> drives = await Task.Run(() => ExplorerEntry.Drives(CancellationToken.None));
            DriveList.ItemsSource = drives.Select(d => new SideItem(d.Name, d.FullPath)).Prepend(new SideItem("All drives", ExplorerPath.ThisPc)).ToList();
            SyncSide();
        }
        catch (Exception ex)
        {
            Log.Error("Explorer drives", ex);
        }
    }

    private async void Navigate(string path, bool record = true, string? select = null)
    {
        _load?.Cancel();
        var load = _load = new CancellationTokenSource();
        List<ExplorerEntry> entries;
        try
        {
            entries = await Task.Run(() => path == ExplorerPath.ThisPc
                ? ExplorerEntry.Drives(load.Token)
                : ExplorerEntry.List(path, _showHidden, load.Token), load.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            if (!load.IsCancellationRequested)
            {
                Status.Text = ex is UnauthorizedAccessException ? "Access to this folder was denied." : ex.Message;
                Address.Text = DisplayPath(_path);
            }

            return;
        }

        if (load.IsCancellationRequested)
        {
            return;
        }

        if (record)
        {
            _history.RemoveRange(_at + 1, _history.Count - _at - 1);
            _history.Add(path);
            _at = _history.Count - 1;
        }
        else if (_pendingAt >= 0)
        {
            _at = _pendingAt;
        }

        _pendingAt = -1;

        bool sameFolder = path == _path && _at >= 0;
        _path = path;
        _all = entries;
        Address.Text = DisplayPath(path);
        string name = path == ExplorerPath.ThisPc ? "This PC" : Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } leaf ? leaf : path;
        TitleText.Text = name;
        Title = $"{name} - Files";
        if (!sameFolder)
        {
            Filter.Text = "";
        }

        Watch(path);
        Present(select);
        SyncSide();
        BackButton.IsEnabled = _at > 0;
        ForwardButton.IsEnabled = _at < _history.Count - 1;
        UpButton.IsEnabled = ExplorerPath.Parent(path) != null;
    }

    private static string DisplayPath(string path) => path == ExplorerPath.ThisPc ? "This PC" : path;

    private void Reload()
    {
        _keepScroll = ScrollerOf(Files)?.VerticalOffset;
        Navigate(_path, record: false, select: (Files.SelectedItem as ExplorerEntry)?.FullPath);
    }

    private static ScrollViewer? ScrollerOf(DependencyObject node)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            if (child is ScrollViewer viewer || ScrollerOf(child) is { } found && (viewer = found) != null)
            {
                return viewer;
            }
        }

        return null;
    }

    // Applies the filter and sort to the loaded folder and shows it.
    private void Present(string? select = null)
    {
        string filter = Filter.Text.Trim();
        var rows = _all.Where(e => filter.Length == 0 || e.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        rows.Sort(ExplorerEntry.Order(_sort, _descending));
        Files.ItemsSource = rows;
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = filter.Length > 0 ? "Nothing matches the filter." : "This folder is empty.";

        int folders = rows.Count(r => r.IsFolder);
        Status.Text = $"{rows.Count} item{(rows.Count == 1 ? "" : "s")}" + (rows.Count > 0 && !_all.All(a => a.IsDrive) ? $"  ·  {folders} folder{(folders == 1 ? "" : "s")}" : "");

        SortName.Text = Arrow("Name", SortColumn.Name);
        SortModified.Text = Arrow("Date modified", SortColumn.Modified);
        SortType.Text = Arrow("Type", SortColumn.Type);
        SortSize.Text = Arrow("Size", SortColumn.Size);

        ExplorerEntry? target = select == null ? null : rows.FirstOrDefault(r => r.FullPath.Equals(select, StringComparison.OrdinalIgnoreCase));
        if (target != null)
        {
            Files.SelectedItem = target;
        }

        if (_keepScroll is { } offset)
        {
            // A refresh (file watcher, F5) leaves the view where it was.
            _keepScroll = null;
            Dispatcher.BeginInvoke(() => ScrollerOf(Files)?.ScrollToVerticalOffset(offset), DispatcherPriority.Loaded);
        }
        else if (target != null)
        {
            Files.ScrollIntoView(target);
        }
        else if (rows.Count > 0)
        {
            Files.ScrollIntoView(rows[0]);
        }
    }

    private string Arrow(string label, SortColumn column) => _sort == column ? $"{label} {(_descending ? "▼" : "▲")}" : label;

    private void SyncSide()
    {
        _syncingSide = true;
        QuickList.SelectedItem = (QuickList.ItemsSource as List<SideItem>)?.FirstOrDefault(i => i.Path.Equals(_path, StringComparison.OrdinalIgnoreCase));
        DriveList.SelectedItem = (DriveList.ItemsSource as List<SideItem>)?.FirstOrDefault(i => i.Path.Equals(_path, StringComparison.OrdinalIgnoreCase));
        _syncingSide = false;
    }

    private void Watch(string path)
    {
        _watcher?.Dispose();
        _watcher = null;
        if (path == ExplorerPath.ThisPc)
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            FileSystemEventHandler changed = (_, _) => Dispatcher.BeginInvoke(() =>
            {
                _debounce.Stop();
                _debounce.Start();
            });
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Changed += changed;
            watcher.Renamed += (_, _) => changed(null!, null!);
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Log.Error($"Explorer watch '{path}'", ex);
        }
    }

    private void Go(int delta)
    {
        int target = _at + delta;
        if (target >= 0 && target < _history.Count)
        {
            _pendingAt = target;
            Navigate(_history[target], record: false);
        }
    }

    private void GoUp()
    {
        if (ExplorerPath.Parent(_path) is { } parent)
        {
            Navigate(parent, select: _path);
        }
    }

    private void OpenEntry(ExplorerEntry entry)
    {
        if (entry.IsFolder)
        {
            Navigate(entry.FullPath);
        }
        else
        {
            Apps.Launch(entry.FullPath);
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e) => Go(-1);

    private void Forward_Click(object sender, RoutedEventArgs e) => Go(1);

    private void Up_Click(object sender, RoutedEventArgs e) => GoUp();

    private void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Hidden_Click(object sender, RoutedEventArgs e)
    {
        Settings.Instance.ExplorerShowHidden = HiddenBox.IsChecked == true; // Settings_Changed reloads
    }

    private void Side_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSide || ((ListBox)sender).SelectedItem is not SideItem item)
        {
            return;
        }

        (sender == QuickList ? DriveList : QuickList).SelectedItem = null;
        Navigate(item.Path);
    }

    private void Sort_Click(object sender, RoutedEventArgs e)
    {
        var column = Enum.Parse<SortColumn>((string)((Button)sender).Tag);
        _descending = column == _sort && !_descending;
        _sort = column;
        Present((Files.SelectedItem as ExplorerEntry)?.FullPath);
    }

    private void Filter_TextChanged(object sender, TextChangedEventArgs e)
    {
        FilterHint.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (IsLoaded)
        {
            Present((Files.SelectedItem as ExplorerEntry)?.FullPath);
        }
    }

    private void Address_GotFocus(object sender, KeyboardFocusChangedEventArgs e) => Dispatcher.BeginInvoke(() => Address.SelectAll());

    private void Address_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            string text = Address.Text.Trim();
            if (text.Equals("This PC", StringComparison.OrdinalIgnoreCase))
            {
                Navigate(ExplorerPath.ThisPc);
            }
            else if (ExplorerPath.IsShell(text))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{text}\"") { UseShellExecute = true });
            }
            else if (ExplorerPath.Resolve(text) is { } folder)
            {
                Navigate(folder);
            }
            else
            {
                Status.Text = $"Can't find a folder called '{text}'.";
                return;
            }

            Files.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Address.Text = DisplayPath(_path);
            Files.Focus();
            e.Handled = true;
        }
    }

    private void Files_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemUnder(e.OriginalSource) is { } entry)
        {
            OpenEntry(entry);
        }
    }

    private static ExplorerEntry? ItemUnder(object source)
    {
        var node = source as DependencyObject;
        while (node != null && node is not ListBoxItem)
        {
            node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return (node as ListBoxItem)?.DataContext as ExplorerEntry;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool typing = e.OriginalSource is TextBox;
        var selected = Files.SelectedItem as ExplorerEntry;

        switch (key)
        {
            case Key.Left when alt:
                Go(-1);
                break;
            case Key.Right when alt:
                Go(1);
                break;
            case Key.Up when alt:
                GoUp();
                break;
            case Key.F5:
                Reload();
                break;
            case Key.L when ctrl:
            case Key.D when alt:
                Address.Focus();
                break;
            case Key.F when ctrl:
            case Key.E when ctrl:
                Filter.Focus();
                break;
            case Key.N when ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift):
                NewFolder();
                break;
            case Key.Escape when Filter.Text.Length > 0:
                Filter.Text = "";
                Files.Focus();
                break;
            case Key.Back when !typing:
                GoUp();
                break;
            case Key.Enter when !typing && selected != null:
                OpenEntry(selected);
                break;
            case Key.F2 when !typing && selected is { IsDrive: false }:
                Rename(selected);
                break;
            case Key.Delete when !typing && selected is { IsDrive: false }:
                Recycle(selected);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void Files_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        ExplorerEntry? entry = ItemUnder(e.OriginalSource);
        if (entry != null)
        {
            Files.SelectedItem = entry;
        }

        ContextMenu menu = Files.ContextMenu;
        menu.Items.Clear();
        if (entry is { IsDrive: false } && !_path.Equals(ExplorerPath.ThisPc, StringComparison.Ordinal))
        {
            // Real Windows menu so shell extensions (Open with, 7-Zip, Send to...) show up. Falls back to ours on failure.
            e.Handled = true;
            Dispatcher.BeginInvoke(() => ShowShellMenu(entry));
            return;
        }

        if (entry == null)
        {
            if (_path == ExplorerPath.ThisPc)
            {
                e.Handled = true;
                return;
            }

            menu.Items.Add(TaskButton.Item("New folder", NewFolder));
            menu.Items.Add(TaskButton.Item("Refresh", Reload));
            menu.Items.Add(new Separator());
            menu.Items.Add(TaskButton.Item("Copy folder path", () => Clipboard.SetText(_path)));
            menu.Items.Add(TaskButton.Item("Open in Windows Explorer", () => Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_path}\"") { UseShellExecute = true })));
            return;
        }

        menu.Items.Add(TaskButton.Item("Open", () => OpenEntry(entry)));
        if (!entry.IsFolder)
        {
            menu.Items.Add(TaskButton.Item("Show in Windows Explorer", () => Apps.OpenFileLocation(entry.FullPath)));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(TaskButton.Item("Copy path", () => Clipboard.SetText(entry.FullPath)));
        if (!entry.IsDrive)
        {
            menu.Items.Add(TaskButton.Item("Rename", () => Rename(entry)));
            menu.Items.Add(TaskButton.Item("Move to Recycle Bin", () => Recycle(entry)));
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(TaskButton.Item("Properties", () => Properties(entry.FullPath)));
    }

    private void ShowShellMenu(ExplorerEntry entry)
    {
        try
        {
            string? dir = Path.GetDirectoryName(entry.FullPath);
            if (dir == null)
            {
                return;
            }

            var parent = new ManagedShell.ShellFolders.ShellFolder(dir, IntPtr.Zero, false, false);
            var item = new ManagedShell.ShellFolders.ShellItem(entry.FullPath);
            // The shell runs rename/open itself unless we claim the verb: rename needs our inline editor, folders open in this window.
            bool Handle(string verb, ManagedShell.ShellFolders.ShellItem[] items, bool allFolders)
            {
                switch (verb.ToLowerInvariant())
                {
                    case "rename":
                        Dispatcher.BeginInvoke(() => Rename(entry));
                        return true;
                    case "open" when entry.IsFolder:
                        Dispatcher.BeginInvoke(() => OpenEntry(entry));
                        return true;
                    default:
                        return false; // the file watcher refreshes the list
                }
            }

            _ = new ManagedShell.ShellFolders.ShellItemContextMenu(
                [item], parent, new System.Windows.Interop.WindowInteropHelper(this).Handle, Handle, true);
        }
        catch (Exception ex)
        {
            Log.Error($"Shell menu '{entry.FullPath}'", ex);
        }
    }

    private static void Properties(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { Verb = "properties", UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error($"Properties '{path}'", ex);
        }
    }

    private void NewFolder()
    {
        if (_path == ExplorerPath.ThisPc)
        {
            return;
        }

        try
        {
            string created = Path.Combine(_path, ExplorerPath.UniqueName(_path, "New folder"));
            Directory.CreateDirectory(created);
            Navigate(_path, record: false, select: created);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Couldn't create the folder: {ex.Message}";
        }
    }

    private void Rename(ExplorerEntry entry)
    {
        string? name = Prompt.Ask(this, "Rename", entry.Name);
        if (name == null || name == entry.Name)
        {
            return;
        }

        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Status.Text = "That name isn't allowed.";
            return;
        }

        string target = Path.Combine(Path.GetDirectoryName(entry.FullPath)!, name);
        try
        {
            if (entry.IsFolder)
            {
                Directory.Move(entry.FullPath, target);
            }
            else
            {
                File.Move(entry.FullPath, target);
            }

            Navigate(_path, record: false, select: target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Couldn't rename: {ex.Message}";
        }
    }

    // The shell's delete and confirmation dialogs expect a single-threaded apartment, which the thread pool isn't.
    private static Task OnStaThread(Action work)
    {
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try
            {
                work();
                done.SetResult();
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    // Always the Recycle Bin; the shell asks for confirmation itself where a drive has none.
    private async void Recycle(ExplorerEntry entry)
    {
        try
        {
            await OnStaThread(() =>
            {
                if (entry.IsFolder)
                {
                    FileSystem.DeleteDirectory(entry.FullPath, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
                }
                else
                {
                    FileSystem.DeleteFile(entry.FullPath, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
                }
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Couldn't delete: {ex.Message}";
        }

        Reload();
    }
}

/// <summary>A one-line text prompt in the current theme.</summary>
internal static class Prompt
{
    public static string? Ask(Window owner, string title, string initial)
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 0, 0, 14), Padding = new Thickness(8, 6, 8, 6), MinWidth = 320 };
        box.SetResourceReference(Control.BackgroundProperty, "SearchBoxBackground");
        box.SetResourceReference(Control.ForegroundProperty, "Foreground");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        box.SetResourceReference(Control.BorderBrushProperty, "PopupBorderBrush");

        var window = new Window
        {
            Title = title,
            Owner = owner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        window.SetResourceReference(Control.BackgroundProperty, "PopupBackground");
        window.SetResourceReference(Control.ForegroundProperty, "Foreground");
        window.SetResourceReference(Control.FontFamilyProperty, "BarFont");

        string? result = null;
        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 80 };
        ok.Click += (_, _) =>
        {
            result = box.Text.Trim();
            window.Close();
        };
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                box,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } },
            },
        };
        window.Loaded += (_, _) =>
        {
            box.Focus();
            int dot = initial.LastIndexOf('.');
            box.Select(0, dot > 0 ? dot : initial.Length);
        };
        window.ShowDialog();
        return result;
    }
}
