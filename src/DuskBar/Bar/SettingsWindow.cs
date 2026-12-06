using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Media;
using DuskBar.Launcher;
using DuskBar.Config;
using DuskBar.Themes;
using ManagedShell.AppBar;
using ShellNotifyIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace DuskBar.Bar;

public sealed partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private readonly ListBox _nav = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(12, 0, 12, 12) };
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(32, 28, 32, 28) };
    private StackPanel _rows = new();
    private string _pageTitle = "";

    private SettingsWindow()
    {
        Title = "DuskBar settings";
        Width = 920;
        Height = 680;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemeManager.PinDark(this);
        SetResourceReference(BackgroundProperty, "PopupBackground");
        SetResourceReference(ForegroundProperty, "Foreground");
        SetResourceReference(FontFamilyProperty, "BarFont");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _nav.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "NavItemStyle");
        _nav.SelectionChanged += (_, _) =>
        {
            if (_nav.SelectedItem is ListBoxItem { Tag: StackPanel page })
            {
                _page.Content = page;
                _page.ScrollToTop();
            }
        };

        var side = new DockPanel { Width = 240, Background = new SolidColorBrush(Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF)) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 26, 24, 22) };
        brand.Children.Add(new Viewbox { Width = 22, Height = 22, Child = new Grid { Width = 20, Height = 20, Children = { new System.Windows.Shapes.Path { Data = ShellIcons.Start(StartIcon.Moon), Fill = new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)) } } } });
        brand.Children.Add(new TextBlock { Text = "DuskBar", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(brand, Dock.Top);
        side.Children.Add(brand);
        var search = SearchBox();
        DockPanel.SetDock(search, Dock.Top);
        side.Children.Add(search);
        side.Children.Add(_nav);

        var root = new DockPanel();
        DockPanel.SetDock(side, Dock.Left);
        root.Children.Add(side);
        root.Children.Add(_page);
        Content = root;

        Closed += (_, _) => _open = null;
        SourceInitialized += (_, _) => Dwm.DarkTitleBar(this);
        Build();
        _nav.SelectedIndex = 0;
    }

    public static void Open()
    {
        _open ??= new SettingsWindow();
        _open.Show();
        _open.Activate();
    }

    private void Build()
    {
        Page("Taskbar", "");
        Choice<AppBarEdge>("Position on screen", nameof(Settings.Edge));
        Choice<BarSize>("Size", nameof(Settings.Size));
        Choice<TaskAlignment>("Alignment", nameof(Settings.Alignment));
        Choice<ShellButtonsPlace>("Start and search buttons", nameof(Settings.ShellButtonsPlace), "Bar start puts Start, Search and the other shell buttons at the left (or top) end, with your apps staying centered.");
        OffsetRow();
        Choice<TaskAnimation>("Animate icons when apps open or close", nameof(Settings.TaskAnimation), "The icons slide to their new place instead of jumping.");
        Toggle("Window tabs", nameof(Settings.ShowWindowTabs), "A tab for each window of the app you are using. Click one to switch to it.");
        Toggle("Automatically hide the taskbar", nameof(Settings.AutoHide));
        Toggle("Show taskbar on all displays", nameof(Settings.ShowOnAllMonitors));
        Choice<MultiMonitorTasks>("With several displays, show apps on", nameof(Settings.MultiMonitorTasks));

        Page("Appearance", "");
        ThemeRow();
        ColorRow(nameof(Settings.BarColor), "Bar color", "Pick one, or type a hex color like #1E1E2E. Add alpha in front (#80000000) to see through it.");
        Choice<AccentSource>("Accent color", nameof(Settings.AccentSource), "Wallpaper picks a color from your wallpaper and follows it when it changes.");
        Choice<StartIcon>("Start icon", nameof(Settings.StartIcon), preview: true);
        IconFileRow("Custom Start icon", nameof(Settings.StartIconFile), "start");
        Toggle("Force theme icons", nameof(Settings.ForceThemeIcons), "Themes with their own Start icon use it, like the flag on Windows XP, Vista and 7. This wins over a custom Start icon.");
        Choice<SearchIcon>("Search button", nameof(Settings.SearchIcon), "A search box shows as a magnifier on a vertical bar.", preview: true);
        IconFileRow("Custom Search icon", nameof(Settings.SearchIconFile), "search");
        Toggle("Magnify icons under the mouse", nameof(Settings.MagnifyOnHover), "The hovered icon grows, its two neighbors a little. Like the macOS Dock.");
        Choice<MagnifyStrength>("Magnify strength", nameof(Settings.MagnifyStrength), "Subtle 20% / 5%, Medium 30% / 8%, Strong 45% / 12%.");

        Page("Start and search", "");
        Toggle("Start button", nameof(Settings.ShowStart));
        Choice<StartAction>("Start opens", nameof(Settings.StartAction));
        Choice<WinKeyAction>("Windows key opens", nameof(Settings.WinKey), "Search opens the DuskBar search bar. Windows Start leaves the key to Windows.");
        Toggle("Search button", nameof(Settings.ShowSearch));
        Choice<SearchAction>("Search opens", nameof(Settings.SearchAction), "DuskBar search finds apps, files and settings. Start with = to calculate or / to search the web.");
        Toggle("Task View", nameof(Settings.ShowTaskView));
        Toggle("Widgets", nameof(Settings.ShowWidgets));
        Toggle("Copilot", nameof(Settings.ShowCopilot));

        Page("Task buttons", "");
        Choice<CombineMode>("Combine buttons and hide labels", nameof(Settings.Combine));
        Toggle("Show labels on uncombined buttons", nameof(Settings.ShowLabels));
        Toggle("Window previews on hover", nameof(Settings.ShowThumbnails));
        Toggle("Progress bars", nameof(Settings.ShowProgress));
        Toggle("Badges", nameof(Settings.ShowBadges), "Unread counts and status icons apps put on their button.");
        Toggle("Flashing", nameof(Settings.ShowFlashing), "Apps that need your attention.");
        Toggle("End task in right-click menu", nameof(Settings.ShowEndTask));
        Choice<MiddleClickAction>("Middle click", nameof(Settings.MiddleClick));
        Toggle("Win+1 to Win+9 open taskbar apps", nameof(Settings.WinNumberHotkeys));

        Page("Taskbar corner", "");
        Toggle("Media controls", nameof(Settings.ShowMedia), "What's playing, with play, pause and skip. Works with Spotify, browsers and most players.");
        Toggle("System tray", nameof(Settings.ShowTray));
        Toggle("Wi-Fi, volume and battery open Quick Settings", nameof(Settings.SystemIconsOpenQuickSettings));
        Toggle("Input language", nameof(Settings.ShowLanguage));
        Toggle("Clock", nameof(Settings.ShowClock));
        Toggle("Date", nameof(Settings.ShowDate));
        Toggle("Seconds", nameof(Settings.ShowSeconds));
        Toggle("Show desktop button", nameof(Settings.ShowDesktopButton));
        Toggle("Peek at desktop when hovering it", nameof(Settings.PeekDesktop));

        Page("Tray icons", "", "Icons that always show. The rest go in the overflow menu.");
        TrayIconRows();

        Page("Dock", "\uEAD7", "A second bar you fill with anything, in any order, with its own look. Items you put on the Dock leave the taskbar.");
        Toggle("Show the Dock", nameof(Settings.SecondBar));
        Choice<AppBarEdge>("Position on screen", nameof(Settings.SecondBarEdge), "On the same edge as the taskbar, the two bars stack.");
        DockItemRows();
        Choice<DockWidth>("Width", nameof(Settings.DockWidth), "Fit shrinks the Dock to its items so it floats. Full spans the edge; spacers then push items apart.");
        Choice<DockAlign>("Position when it fits", nameof(Settings.DockAlign));
        DockThemeRow();
        ColorRow(nameof(Settings.DockColor), "Dock color", "Leave on Theme default to use the Dock theme's color.");
        NumberRow("Height", nameof(Settings.DockSize), 2, v => $"{v} px");
        NumberRow("Gap from the screen edge", nameof(Settings.DockGap), 2, v => $"{v} px", "Adds space around the Dock so it floats off the edge.");
        NumberRow("Corner roundness", nameof(Settings.DockRadius), 2, v => v < 0 ? "Theme" : $"{v} px");
        NumberRow("Background opacity", nameof(Settings.DockOpacity), 5, v => $"{v}%", "Lower it to see through the Dock. Icons and text stay solid.");
        Toggle("Keep windows out of the Dock", nameof(Settings.DockReserve), "Off lets windows go under the Dock, like a floating dock.");
        Toggle("Automatically hide the Dock", nameof(Settings.DockAutoHide));

        Page("Widgets", "", "Widgets sit on your desktop, under your windows. Drag one to move it, or drag its corner to resize it.");
        WidgetThemeRow();
        WidgetFontRow();
        Choice<WidgetShape>("Widget shape", nameof(Settings.WidgetShape), "Theme uses the theme's corners. Leaf rounds two opposite corners; Bubble keeps one corner sharp, like a chat bubble.");
        Toggle("Auto contrast", nameof(Settings.WidgetAutoContrast), "Looks at the wallpaper behind each widget and switches the text to black or white when the theme's color would be hard to read. Updates when you move a widget or change the wallpaper.");
        Toggle("Lock position and size", nameof(Settings.LockWidgets), "Widgets can't be moved or resized. Also on each widget's right-click menu.");
        Toggle("Clock", nameof(Settings.ClockWidget), "Large time and date.");
        Toggle("System monitor", nameof(Settings.SystemWidget), "CPU and memory use, updated every 2 seconds.");
        Toggle("Media", nameof(Settings.MediaWidget), "What's playing, with play, pause and skip. Shows only while something plays.");

        Page("Live wallpaper", "", "A looping video behind your desktop icons. It plays muted and pauses when a window covers the screen, when the PC is locked and in Extreme performance mode, so it uses almost nothing while you work.");
        FileRow(System.Windows.Forms.Screen.AllScreens.Length > 1 ? "Video (main display)" : "Video", nameof(Settings.LiveWallpaper), Wallpaper.LiveWallpaper.Filter, path => File.Exists(path) ? path : null,
            "That file can't be found.",
            "MP4 (H.264 or HEVC) at your screen's resolution, 30 fps, is lightest. The file stays where it is. Clear goes back to your normal wallpaper.");
        int number = 2;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary))
        {
            ScreenVideoRow(screen, number++);
        }

        Choice<Wallpaper.VideoFit>("Fit", nameof(Settings.LiveWallpaperFit), "Fill crops to cover the screen. Fit shows the whole video with bars.");
        Toggle("Pause when a window covers the screen", nameof(Settings.LiveWallpaperPauseCovered), "A maximized or fullscreen window pauses it. Off keeps it playing all the time.");

        Page("Performance", "", "Turn off effects to save power. Fullscreen games and videos always get Extreme.");
        Choice<PerformanceMode>("Plugged in", nameof(Settings.PerformancePluggedIn), "Minimal stops animations. Extreme also pauses glass and widget updates.");
        Choice<PerformanceMode>("On battery", nameof(Settings.PerformanceOnBattery));
        Choice<PerformanceMode>("With energy saver on", nameof(Settings.PerformanceOnSaver));

        Page("General", "");
        Toggle("Start DuskBar when I sign in", nameof(Settings.RunAtStartup),
            "Starts right at sign-in, before other startup apps, and keeps the Windows taskbar hidden in between.");
        var copy = new Button { Content = "Copy" };
        copy.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        copy.Click += (_, _) => WindowsTaskbarSettings.Read(Safety.TaskbarGuard.OriginalAutoHide()).ApplyTo(Settings.Instance);
        AddLabeled("Copy settings from the Windows taskbar", copy, "Edge, alignment, combining and the other options it shares with DuskBar.");
    }

    private FrameworkElement SearchBox()
    {
        var box = new TextBox { Height = 34, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(34, 0, 10, 0), BorderThickness = new Thickness(1), FontSize = 13 };
        box.SetResourceReference(ForegroundProperty, "Foreground");
        box.SetResourceReference(TextBox.CaretBrushProperty, "Foreground");
        box.Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        box.BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
        AutomationProperties.SetName(box, "Search settings");

        var glyph = new TextBlock { Text = "", FontSize = 13, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        glyph.SetResourceReference(FontFamilyProperty, "GlyphFont");
        var hint = Subtle("Search settings", new Thickness(35, 0, 0, 0));
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Filter(box.Text);
        };
        return new Grid { Margin = new Thickness(16, 0, 16, 12), Children = { box, glyph, hint } };
    }

    private void Filter(string query)
    {
        string[] words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ListBoxItem? first = null;
        foreach (ListBoxItem item in _nav.Items)
        {
            bool any = false;
            foreach (Card card in ((StackPanel)item.Tag).Children.OfType<Card>())
            {
                bool hit = words.All(card.SearchText.Contains);
                card.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
                any |= hit;
            }

            item.Visibility = any || words.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (any && first == null)
            {
                first = item;
            }
        }

        if (_nav.SelectedItem is ListBoxItem { Visibility: not Visibility.Visible } && first != null)
        {
            _nav.SelectedItem = first;
        }
    }

    private void Page(string title, string glyph, string? description = null)
    {
        _pageTitle = title;
        _rows = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        _rows.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, description == null ? 18 : 4) });
        if (description != null)
        {
            _rows.Children.Add(Subtle(description, new Thickness(0, 0, 0, 18)));
        }

        var entry = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = new TextBlock { Text = glyph, FontSize = 15, Width = 30, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(FontFamilyProperty, "GlyphFont");
        entry.Children.Add(icon);
        entry.Children.Add(new TextBlock { Text = title, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        _nav.Items.Add(new ListBoxItem { Content = entry, Tag = _rows });
    }

    private void Toggle(string label, string property, string? description = null)
    {
        var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
        box.SetResourceReference(StyleProperty, "SwitchStyle");
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(property) { Source = Settings.Instance });
        AutomationProperties.SetName(box, label);
        Card row = AddLabeled(label, box, description);

        row.MouseLeftButtonUp += (_, e) =>
        {
            if (!box.IsMouseOver)
            {
                box.IsChecked = box.IsChecked != true;
            }
        };
        row.Cursor = System.Windows.Input.Cursors.Hand;
    }

    private void Choice<TEnum>(string label, string property, string? description = null, bool preview = false) where TEnum : struct, Enum
    {
        var combo = new ComboBox
        {
            Width = 240,
            ItemsSource = Enum.GetValues<TEnum>(),
            ItemTemplate = new DataTemplate { VisualTree = EnumText(preview) },
        };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(property) { Source = Settings.Instance });
        AutomationProperties.SetName(combo, label);
        AddLabeled(label, combo, description);
    }

    private void OffsetRow()
    {
        var value = new TextBlock { Width = 70, TextAlignment = TextAlignment.Center, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        value.SetBinding(TextBlock.TextProperty, new Binding(nameof(Settings.TaskOffset)) { Source = Settings.Instance, StringFormat = "{0} px" });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(StepButton("", "Move left", () => Settings.Instance.TaskOffset -= 10));
        row.Children.Add(value);
        row.Children.Add(StepButton("", "Move right", () => Settings.Instance.TaskOffset += 10));
        row.Children.Add(StepButton("", "Reset", () => Settings.Instance.TaskOffset = 0));
        AddLabeled("Icon offset", row, "Moves the app icons along the bar, 10 px a step.");
    }

    private void IconFileRow(string label, string property, string name) =>
        FileRow(label, property, CustomIcon.Filter, path => CustomIcon.Import(path, name),
            "DuskBar can't read that picture. Use a PNG, ICO, JPG or BMP file.",
            "Square PNG with a transparent background works best: 256 x 256 px, at least 64 x 64. ICO, JPG and BMP also work. SVG doesn't.");

    private void FileRow(string label, string property, string filter, Func<string, string?> store, string unreadable, string description)
    {
        var info = typeof(Settings).GetProperty(property)!;
        var file = new TextBlock { Width = 150, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
        file.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        void Show() => file.Text = info.GetValue(Settings.Instance) is string { Length: > 0 } path ? Path.GetFileName(path) : "None";
        Show();
        Watch(property, Show);

        var choose = new Button { Content = "Choose" };
        choose.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        choose.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = label };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            string? stored = store(dialog.FileName);
            if (stored == null)
            {
                MessageBox.Show(this, unreadable, "DuskBar", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            info.SetValue(Settings.Instance, stored);
        };
        var clear = new Button { Content = "Clear", Margin = new Thickness(8, 0, 0, 0) };
        clear.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        clear.Click += (_, _) => info.SetValue(Settings.Instance, "");

        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { file, choose, clear } };
        AddLabeled(label, row, description);
    }

    private void ScreenVideoRow(System.Windows.Forms.Screen screen, int number)
    {
        string device = screen.DeviceName;
        var file = new TextBlock { Width = 150, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
        file.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        void Show() => file.Text = Settings.Instance.LiveWallpaperScreens.TryGetValue(device, out string? own)
            ? own.Length > 0 ? Path.GetFileName(own) : "None"
            : "Same as main";
        Show();
        Watch(nameof(Settings.LiveWallpaperScreens), Show);

        void Pick(string? video)
        {
            var screens = new Dictionary<string, string>(Settings.Instance.LiveWallpaperScreens);
            if (video == null)
            {
                screens.Remove(device);
            }
            else
            {
                screens[device] = video;
            }

            Settings.Instance.LiveWallpaperScreens = screens;
        }

        Button Make(string text, string name, Action click)
        {
            var button = new Button { Content = text, Margin = new Thickness(file.Parent == null ? 0 : 8, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, "SettingsButtonStyle");
            AutomationProperties.SetName(button, $"{name}, display {number}");
            button.Click += (_, _) => click();
            return button;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { file } };
        row.Children.Add(Make("Choose", "Choose video", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Wallpaper.LiveWallpaper.Filter, Title = $"Video for display {number}" };
            if (dialog.ShowDialog(this) == true)
            {
                Pick(dialog.FileName);
            }
        }));
        row.Children.Add(Make("Same", "Same as main", () => Pick(null)));
        row.Children.Add(Make("None", "No video", () => Pick("")));
        AddLabeled($"Video (display {number})", row, $"{screen.Bounds.Width} x {screen.Bounds.Height}. Same shows the main video, decoded once for both. None keeps your normal wallpaper there.");
    }

    private static Button StepButton(string glyph, string name, Action click)
    {
        var button = new Button { Content = glyph, Width = 34, Height = 30, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0) };
        button.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        button.SetResourceReference(FontFamilyProperty, "GlyphFont");
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static readonly (string Name, string Value)[] Swatches =
    [
        ("Theme default", ""), ("Black", "#000000"), ("Graphite", "#1C1C1F"), ("Midnight", "#0E1A33"),
        ("Plum", "#2A1240"), ("Forest", "#0F2A1E"), ("Wine", "#3A0F17"), ("Smoke", "#80000000"),
    ];

    private void ColorRow(string property, string label, string description)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, value) in Swatches)
        {
            var swatch = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name };
            var face = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)) };
            face.Background = Taskbar.ParseColor(value) is Color c ? new SolidColorBrush(c) : new LinearGradientBrush(Colors.Black, Colors.White, 45);
            swatch.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
            swatch.Content = face;
            AutomationProperties.SetName(swatch, name);
            swatch.Click += (_, _) => typeof(Settings).GetProperty(property)!.SetValue(Settings.Instance, value);
            row.Children.Add(swatch);
        }

        var custom = new TextBox { Width = 96, Height = 28, Margin = new Thickness(6, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1) };
        custom.SetResourceReference(ForegroundProperty, "Foreground");
        custom.SetResourceReference(TextBox.CaretBrushProperty, "Foreground");
        custom.Background = new SolidColorBrush(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        custom.BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
        custom.SetBinding(TextBox.TextProperty, new Binding(property) { Source = Settings.Instance, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        custom.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                custom.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            }
        };
        AutomationProperties.SetName(custom, "Custom " + label.ToLowerInvariant());
        row.Children.Add(custom);
        AddLabeled(label, row, description);
    }

    private void Watch(string property, Action changed)
    {
        void Handler(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == property)
            {
                changed();
            }
        }

        Settings.Instance.PropertyChanged += Handler;
        Closed += (_, _) => Settings.Instance.PropertyChanged -= Handler;
    }

    private void NumberRow(string label, string property, int step, Func<int, string> format, string? description = null)
    {
        var info = typeof(Settings).GetProperty(property)!;
        var value = new TextBlock { Width = 70, TextAlignment = TextAlignment.Center, FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
        void Show() => value.Text = format((int)info.GetValue(Settings.Instance)!);
        Show();
        Watch(property, Show);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(StepButton("\uEAF2", "Less", () => info.SetValue(Settings.Instance, (int)info.GetValue(Settings.Instance)! - step)));
        row.Children.Add(value);
        row.Children.Add(StepButton("\uEB0B", "More", () => info.SetValue(Settings.Instance, (int)info.GetValue(Settings.Instance)! + step)));
        AddLabeled(label, row, description);
    }

    private void DockThemeRow()
    {
        const string same = "Same as taskbar";
        var combo = new ComboBox { Width = 200 };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        void Fill()
        {
            combo.ItemsSource = ThemeManager.Available().Prepend(same).ToList();
            combo.SelectedItem = Settings.Instance.DockTheme.Length == 0 ? same : Settings.Instance.DockTheme;
        }

        Fill();
        combo.DropDownOpened += (_, _) => Fill();
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string name)
            {
                Settings.Instance.DockTheme = name == same ? "" : name;
            }
        };
        AddLabeled("Dock theme", combo, "Give the Dock a different theme from the taskbar.");
    }

    private static readonly Dictionary<DockItem, string> DockItemNames = new()
    {
        [DockItem.TaskView] = "Task View",
        [DockItem.Apps] = "App icons",
        [DockItem.Tabs] = "Window tabs",
        [DockItem.Media] = "Media controls",
        [DockItem.Tray] = "Tray icons",
        [DockItem.Language] = "Input language",
        [DockItem.ShowDesktop] = "Show desktop",
        [DockItem.System] = "CPU and memory",
        [DockItem.Spacer] = "Spacer",
    };

    private static string DockItemName(DockItem item) => DockItemNames.TryGetValue(item, out string? name) ? name : Words(item.ToString());

    private void DockItemRows()
    {
        var add = new ComboBox { Width = 200, ItemsSource = Enum.GetValues<DockItem>(), ItemTemplate = new DataTemplate { VisualTree = DockItemText() } };
        add.SetResourceReference(StyleProperty, "ComboStyle");
        AutomationProperties.SetName(add, "Add to the Dock");
        add.SelectionChanged += (_, _) =>
        {
            if (add.SelectedItem is DockItem item)
            {
                Settings.Instance.DockItems = [.. Settings.Instance.DockItems, item];
                add.SelectedItem = null;
            }
        };
        AddLabeled("Add to the Dock", add, "Items run left to right, or top to bottom on a side Dock. Spacers and separators can be added more than once.");

        var list = new StackPanel();
        _rows.Children.Add(list);
        void Build()
        {
            list.Children.Clear();
            List<DockItem> items = Settings.Instance.DockItems;
            for (int i = 0; i < items.Count; i++)
            {
                int index = i;
                var buttons = new StackPanel { Orientation = Orientation.Horizontal };
                buttons.Children.Add(StepButton("\uEA62", "Move up", () => Move(index, -1)));
                buttons.Children.Add(StepButton("\uEA5F", "Move down", () => Move(index, 1)));
                buttons.Children.Add(StepButton("\uEB55", "Remove", () =>
                {
                    var next = new List<DockItem>(Settings.Instance.DockItems);
                    next.RemoveAt(index);
                    Settings.Instance.DockItems = next;
                }));
                var row = new DockPanel();
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                row.Children.Add(new TextBlock { Text = $"{index + 1}.  {DockItemName(items[index])}", FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                list.Children.Add(new Card { Child = row, SearchText = $"dock {DockItemName(items[index])}".ToLowerInvariant() });
            }

            if (items.Count == 0)
            {
                list.Children.Add(new Card { Child = Subtle("The Dock is empty. Add items above.", new Thickness(0)), SearchText = "dock" });
            }
        }

        static void Move(int index, int by)
        {
            var next = new List<DockItem>(Settings.Instance.DockItems);
            int target = index + by;
            if (target < 0 || target >= next.Count)
            {
                return;
            }

            (next[index], next[target]) = (next[target], next[index]);
            Settings.Instance.DockItems = next;
        }

        Build();
        Watch(nameof(Settings.DockItems), Build);
    }

    private static FrameworkElementFactory DockItemText()
    {
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding { Converter = new FuncConverter(v => v is DockItem item ? DockItemName(item) : "") });
        text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        return text;
    }

    private void WidgetFontRow()
    {
        const string theme = "Theme font";
        var combo = new ComboBox { Width = 200, IsTextSearchEnabled = true };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        combo.ItemsSource = new[] { theme }.Concat(Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)).ToList();
        combo.SelectedItem = Settings.Instance.WidgetFont.Length > 0 ? Settings.Instance.WidgetFont : theme;
        combo.SelectionChanged += (_, _) => Settings.Instance.WidgetFont = combo.SelectedItem as string is { } name && name != theme ? name : "";
        AutomationProperties.SetName(combo, "Widget font");
        AddLabeled("Widget font", combo, "Any font installed on this PC. Theme font uses the widget theme's own font.");
    }

    private void WidgetThemeRow()
    {
        var combo = new ComboBox { Width = 200 };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        combo.ItemsSource = new[] { Widgets.DesktopWidget.MatchTaskbar }.Concat(Widgets.WidgetLook.Names).Concat(ThemeManager.Available()).Distinct().ToList();
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(Settings.WidgetTheme)) { Source = Settings.Instance });
        AutomationProperties.SetName(combo, "Widget theme");
        AddLabeled("Widget theme", combo, "Any taskbar theme, glass included, or a widget-only look. Match taskbar follows the taskbar's theme.");
    }

    private void ThemeRow()
    {
        var combo = new ComboBox { Width = 160, ItemsSource = ThemeManager.Available() };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(Settings.Theme)) { Source = Settings.Instance });
        combo.DropDownOpened += (_, _) => combo.ItemsSource = ThemeManager.Available();
        var folder = new Button { Content = "Open folder", Margin = new Thickness(8, 0, 0, 0) };
        folder.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        folder.Click += (_, _) => Tasks.Apps.Launch(AppPaths.UserThemesDir);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(combo);
        row.Children.Add(folder);
        AddLabeled("Theme", row, "Your own themes go in the themes folder.");
    }

    private void TrayIconRows()
    {
        var area = App.Shell.NotificationArea;
        var pinned = Settings.Instance.PinnedTrayIcons;
        foreach (ShellNotifyIcon icon in area.TrayIcons.Where(i => !string.IsNullOrEmpty(i.Title)).OrderBy(i => i.Title))
        {
            string id = icon.Identifier;
            var box = new CheckBox { IsChecked = pinned.Contains(id), VerticalAlignment = VerticalAlignment.Center };
            box.SetResourceReference(StyleProperty, "SwitchStyle");
            box.Checked += (_, _) => { if (!pinned.Contains(id)) pinned.Add(id); };
            box.Unchecked += (_, _) => pinned.Remove(id);
            AutomationProperties.SetName(box, FirstLine(icon.Title));
            Card card = AddLabeled(FirstLine(icon.Title), box, icon: new Image { Source = icon.Icon, Width = 20, Height = 20, Margin = new Thickness(0, 0, 14, 0) });
            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) => { if (!box.IsMouseOver) box.IsChecked = box.IsChecked != true; };
        }
    }

    private Card AddLabeled(string label, FrameworkElement control, string? description = null, FrameworkElement? icon = null)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 24, 0) };
        text.Children.Add(new TextBlock { Text = label, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (description != null)
        {
            text.Children.Add(Subtle(description, new Thickness(0, 3, 0, 0)));
        }

        var row = new DockPanel();
        control.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        if (icon != null)
        {
            icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
        }

        row.Children.Add(text);
        var card = new Card { Child = row, SearchText = $"{_pageTitle} {label} {description}".ToLowerInvariant() };
        _rows.Children.Add(card);
        return card;
    }

    private static TextBlock Subtle(string text, Thickness margin)
    {
        var block = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = margin };
        block.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        return block;
    }

    private static FrameworkElementFactory EnumText(bool preview)
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        if (preview)
        {
            var picture = new FrameworkElementFactory(typeof(ContentPresenter));
            picture.SetBinding(ContentPresenter.ContentProperty, new Binding { Converter = new FuncConverter(v => v == null ? "" : ShellIcons.Preview(v)) });
            picture.SetValue(WidthProperty, 30.0);
            picture.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            picture.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(picture);
        }

        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding { Converter = new FuncConverter(v => Words(v?.ToString() ?? "")) });
        text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        row.AppendChild(text);
        return row;
    }

    private sealed class Card : Border
    {
        public string SearchText { get; init; } = "";

        private static readonly Brush Rest = Frozen(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF));
        private static readonly Brush Hover = Frozen(Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF));
        private static readonly Brush Edge = Frozen(Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));

        public Card()
        {
            Background = Rest;
            BorderBrush = Edge;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(18, 14, 18, 14);
            MinHeight = 64;
            Margin = new Thickness(0, 0, 0, 4);
            MouseEnter += (_, _) => Background = Hover;
            MouseLeave += (_, _) => Background = Rest;
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }

    private static string Words(string name)
    {
        string spaced = CamelBoundary().Replace(name, " $1").ToLowerInvariant();
        return char.ToUpperInvariant(spaced[0]) + spaced[1..];
    }

    private static string FirstLine(string text) => text.Split('\n')[0].Trim();

    [GeneratedRegex("(?<=[a-z])([A-Z])")]
    private static partial Regex CamelBoundary();

    private sealed class FuncConverter(Func<object?, object> convert) : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => convert(value);

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
    }
}
