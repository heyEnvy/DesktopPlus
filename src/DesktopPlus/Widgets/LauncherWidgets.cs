using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DesktopPlus.Config;
using DesktopPlus.Launcher;
using DesktopPlus.Tasks;

namespace DesktopPlus.Widgets;

/// <summary>A grid of favourite apps, kept in Settings.QuickLaunch as launch paths like the taskbar pins.</summary>
internal sealed class QuickLaunchWidget : ContentControl
{
    private const int PerRow = 4; // 48 px a cell in a 232 px widget
    private readonly StackPanel _grid = new() { Width = 232 };
    private readonly TextBlock _hint = WidgetParts.Text(12, subtle: true);
    private readonly TextBlock _title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
    private readonly Border _gap = new() { Height = 8 };

    public QuickLaunchWidget()
    {
        _hint.Text = "Click + or drop apps here.";
        _hint.Margin = new Thickness(0, 6, 0, 0);
        Content = new StackPanel { Children = { _title, _gap, _grid, _hint } };
        AllowDrop = true;
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (string file in files.Where(f => !Settings.Instance.QuickLaunch.Contains(f, StringComparer.OrdinalIgnoreCase)))
                {
                    Settings.Instance.QuickLaunch.Add(file);
                }
            }
        };
        Loaded += (_, _) =>
        {
            Settings.Instance.QuickLaunch.CollectionChanged += Changed;
            Settings.Instance.PropertyChanged += Option;
            Rebuild();
        };
        Unloaded += (_, _) =>
        {
            Settings.Instance.QuickLaunch.CollectionChanged -= Changed;
            Settings.Instance.PropertyChanged -= Option;
        };
    }

    private void Changed(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Rebuild();

    private void Option(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Settings.QuickLaunchTitle) or nameof(Settings.QuickLaunchAdd))
        {
            Rebuild();
        }
    }

    private void Rebuild()
    {
        _grid.Children.Clear();
        var cells = new List<UIElement>();
        _title.Text = Settings.Instance.QuickLaunchTitle;
        _title.Visibility = _gap.Visibility = _title.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (string path in Settings.Instance.QuickLaunch.ToList())
        {
            var icon = new Image { Source = CrispIcon(path) ?? Apps.IconOf(path) ?? FileIcon(path), Width = 36, Height = 36 };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            string name = Apps.DisplayNameOf(path);
            Button button = WidgetParts.Plain(new Border { Padding = new Thickness(6), Child = icon }, () => Apps.Launch(path), name);
            var remove = new MenuItem { Header = "Remove" };
            remove.Click += (_, _) => Settings.Instance.QuickLaunch.Remove(path);
            button.ContextMenu = new ContextMenu { Items = { remove } };
            cells.Add(button);
        }

        var add = new TextBlock { Text = "+", FontSize = 22, Width = 36, Height = 36, TextAlignment = TextAlignment.Center, Padding = new Thickness(0, 2, 0, 0) };
        add.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        if (Settings.Instance.QuickLaunchAdd || Settings.Instance.QuickLaunch.Count == 0)
        {
            Button plus = null!;
            plus = WidgetParts.Plain(new Border { Padding = new Thickness(6), Child = add }, () => ShowAddMenu(plus), "Add an app");
            cells.Add(plus);
        }

        // Each row is centred on its own, so a short last row sits in the middle too.
        foreach (UIElement[] row in cells.Chunk(PerRow))
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (UIElement cell in row)
            {
                line.Children.Add(cell);
            }

            _grid.Children.Add(line);
        }

        _hint.Visibility = Settings.Instance.QuickLaunch.Count == 0 && Settings.Instance.QuickLaunchAdd ? Visibility.Visible : Visibility.Collapsed;
    }

    // Ask the shell for a big icon of the target itself: a .lnk would bring the small shortcut arrow, and the 32px icon gets soft at 36 DIPs.
    private static ImageSource? CrispIcon(string path)
    {
        try
        {
            string source = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target = ManagedShell.ShellFolders.ShellLinkHelper.GetLinkTarget(IntPtr.Zero, path);
                if (System.IO.File.Exists(target))
                {
                    source = target;
                }
            }

            Guid id = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(source, IntPtr.Zero, ref id, out IShellItemImageFactory factory);
            factory.GetImage(new Size32 { Cx = 128, Cy = 128 }, 1 | 4, out IntPtr bitmap); // BIGGERSIZEOK | ICONONLY
            try
            {
                System.Windows.Media.Imaging.BitmapSource image = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or System.IO.IOException)
        {
            return null;
        }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid, out IShellItemImageFactory factory);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Size32
    {
        public int Cx, Cy;
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(Size32 size, int flags, out IntPtr bitmap);
    }

    // The shell item has no icon for some plain files; ask Windows for the one Explorer would show.
    private static ImageSource? FileIcon(string path)
    {
        try
        {
            using System.Drawing.Icon? icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            return icon == null ? null : System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
        }
        catch (Exception ex) when (ex is ArgumentException or System.IO.IOException)
        {
            return null;
        }
    }

    // Store apps such as Terminal and Claude have no exe to browse to, so offer every installed app, grouped by first letter.
    private static async void ShowAddMenu(Button target)
    {
        if (AppIndex.Apps.Count == 0 || AppIndex.IsStale)
        {
            await Task.Run(AppIndex.Load);
        }

        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom };
        var installed = new MenuItem { Header = "Installed apps" };
        foreach (IGrouping<string, LauncherApp> group in AppIndex.Apps.GroupBy(a => char.IsLetter(a.Name[0]) ? char.ToUpperInvariant(a.Name[0]).ToString() : "#"))
        {
            var letter = new MenuItem { Header = group.Key };
            foreach (LauncherApp app in group)
            {
                var item = new MenuItem { Header = new TextBlock { Text = app.Name } };
                item.Click += (_, _) =>
                {
                    if (!Settings.Instance.QuickLaunch.Contains(app.LaunchPath, StringComparer.OrdinalIgnoreCase))
                    {
                        Settings.Instance.QuickLaunch.Add(app.LaunchPath);
                    }
                };
                letter.Items.Add(item);
            }

            installed.Items.Add(letter);
        }

        var browse = new MenuItem { Header = "Browse for a file…" };
        browse.Click += (_, _) => Pick();
        menu.Items.Add(installed);
        menu.Items.Add(browse);
        menu.IsOpen = true;
    }

    private static void Pick()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Add an app", Filter = "Apps and shortcuts|*.exe;*.lnk|All files|*.*", Multiselect = true };
        if (dialog.ShowDialog() == true)
        {
            foreach (string file in dialog.FileNames.Where(f => !Settings.Instance.QuickLaunch.Contains(f, StringComparer.OrdinalIgnoreCase)))
            {
                Settings.Instance.QuickLaunch.Add(file);
            }
        }
    }
}

/// <summary>Tasks you tick off. Saved in Settings.TodoText, one per line: a status character, a space, the text.</summary>
internal sealed class TodoWidget : ContentControl
{
    private readonly StackPanel _rows = new();
    private readonly TextBox _entry;

    public TodoWidget()
    {
        var title = WidgetParts.Text(13, weight: FontWeights.SemiBold);
        title.Text = "To do";
        _entry = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 14, Margin = new Thickness(0, 6, 0, 0), MaxLength = 200 };
        _entry.SetResourceReference(Control.ForegroundProperty, "Foreground");
        _entry.SetResourceReference(TextBoxBase.CaretBrushProperty, "Foreground");
        _entry.SetResourceReference(Control.FontFamilyProperty, "BarFont");
        var placeholder = WidgetParts.Text(14, subtle: true);
        placeholder.Text = "Add a task…";
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(5, 6, 0, 0);
        _entry.TextChanged += (_, _) => placeholder.Visibility = _entry.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _entry.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _entry.Text.Trim().Length > 0)
            {
                Save([.. Items(), (false, _entry.Text.Trim())]);
                _entry.Clear();
                e.Handled = true;
            }
        };
        var scroll = new ScrollViewer { MaxHeight = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows };
        Content = new StackPanel { Width = 250, Children = { title, scroll, new Grid { Children = { _entry, placeholder } } } };
        Loaded += (_, _) =>
        {
            Settings.Instance.PropertyChanged += Changed;
            Rebuild();
        };
        Unloaded += (_, _) => Settings.Instance.PropertyChanged -= Changed;
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Settings.TodoText))
        {
            Rebuild();
        }
    }

    private static List<(bool Done, string Text)> Items() => [.. Settings.Instance.TodoText
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Where(line => line.Length > 2)
        .Select(line => (line[0] == 'x', line[2..].TrimEnd('\r')))];

    private static void Save(IEnumerable<(bool Done, string Text)> items) =>
        Settings.Instance.TodoText = string.Join('\n', items.Select(i => (i.Done ? "x " : "- ") + i.Text));

    private void Rebuild()
    {
        List<(bool Done, string Text)> items = Items();
        _rows.Children.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            int index = i;
            (bool done, string text) = items[i];
            var ring = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.6), VerticalAlignment = VerticalAlignment.Center };
            ring.SetResourceReference(Border.BorderBrushProperty, done ? "AccentBrush" : "SubtleForeground");
            if (done)
            {
                ring.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            }

            Button tick = WidgetParts.Plain(new Border { Padding = new Thickness(0, 0, 8, 0), Child = ring }, () => Save(items.Select((x, n) => n == index ? (!x.Done, x.Text) : x)), done ? "Mark as not done" : "Mark as done");
            var label = WidgetParts.Text(14, subtle: done);
            label.Text = text;
            label.TextWrapping = TextWrapping.Wrap;
            label.TextTrimming = TextTrimming.None;
            label.VerticalAlignment = VerticalAlignment.Center;
            if (done)
            {
                label.TextDecorations = TextDecorations.Strikethrough;
            }

            var cross = WidgetParts.Text(13, subtle: true);
            cross.Text = "✕";
            cross.Margin = new Thickness(8, 0, 0, 0);
            Button remove = WidgetParts.Plain(cross, () => Save(items.Where((_, n) => n != index)), "Remove");
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            DockPanel.SetDock(tick, Dock.Left);
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(tick);
            row.Children.Add(remove);
            row.Children.Add(label);
            _rows.Children.Add(row);
        }
    }
}
