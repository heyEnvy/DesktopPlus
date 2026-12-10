using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Media;
using DesktopPlus.Config;
using DesktopPlus.Themes;
using ManagedShell.AppBar;
using ShellNotifyIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace DesktopPlus.Bar;

public sealed partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private readonly ListBox _nav = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(12, 4, 12, 12) };
    private readonly ScrollViewer _page = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(40, 20, 40, 36) };
    private StackPanel _rows = new();
    private StackPanel _pageRoot = new();
    private string _pageTitle = "";
    private readonly TextBlock _title = new() { FontSize = 26, FontWeight = FontWeights.SemiBold };

    // A nav entry whose pages are sub tabs under the title, like Taskbar+ and Widgets.
    private sealed class TabGroup(string prefix)
    {
        public readonly string Prefix = prefix;
        public readonly StackPanel Root = new() { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        public readonly ContentControl Body = new();
        public readonly ListBox Tabs = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        public readonly Border Host = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(2), Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed };
        public readonly List<StackPanel> Pages = [];
        public StackPanel? All;
        public bool Wrap;
    }

    private readonly TabGroup _taskbarTabs = new("Taskbar"), _widgetTabs = new("Widget");
    private TabGroup _group = null!;
    private TabGroup[] Groups => [_taskbarTabs, _widgetTabs];

    private SettingsWindow()
    {
        Title = "Desktop+ settings";
        Width = 980;
        Height = 700;
        MinWidth = 800;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ThemeManager.PinDark(this);
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DesktopPlus;component/Themes/Settings.xaml") });
        SetResourceReference(BackgroundProperty, "SettingsBackground");
        SetResourceReference(ForegroundProperty, "Foreground");
        SetResourceReference(FontFamilyProperty, "BarFont");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        _nav.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "NavItemStyle");
        _nav.SelectionChanged += (_, _) =>
        {
            if (_nav.SelectedItem is ListBoxItem { Tag: StackPanel page } item)
            {
                _page.Content = page;
                _page.ScrollToTop();
                _title.Text = item.Uid;
                foreach (TabGroup g in Groups)
                {
                    g.Host.Visibility = page == g.Root && g.All == null ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        };
        _title.SetResourceReference(FontFamilyProperty, "SettingsDisplayFont");
        foreach (TabGroup g in Groups)
        {
            g.Host.SetResourceReference(Border.BackgroundProperty, "SettingsTrack");
            g.Host.Child = g.Tabs;
        }

        var side = new DockPanel { Width = 232 };
        side.SetResourceReference(BackgroundProperty, "SettingsSky");
        var orb = new Image { Width = 34, Height = 34, Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/DesktopPlus;component/Assets/orb.png")) };
        RenderOptions.SetBitmapScalingMode(orb, BitmapScalingMode.HighQuality);
        var name = new TextBlock { Text = "Desktop+", FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        name.SetResourceReference(FontFamilyProperty, "SettingsDisplayFont");
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 26, 20, 22), Children = { orb, name } };
        DockPanel.SetDock(brand, Dock.Top);
        side.Children.Add(brand);
        var search = SearchBox();
        DockPanel.SetDock(search, Dock.Top);
        side.Children.Add(search);
        side.Children.Add(_nav);

        var edge = new Border { Width = 1, HorizontalAlignment = HorizontalAlignment.Right };
        edge.SetResourceReference(BackgroundProperty, "SettingsHairline");
        var sidebar = new Grid { Children = { side, edge } };

        // Title and sub tabs stay put while the settings scroll under them.
        var header = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(40, 26, 40, 0), Children = { _title, _taskbarTabs.Host, _widgetTabs.Host } };
        DockPanel.SetDock(header, Dock.Top);
        var right = new DockPanel();
        right.Children.Add(header);
        right.Children.Add(_page);
        var root = new DockPanel();
        DockPanel.SetDock(sidebar, Dock.Left);
        root.Children.Add(sidebar);
        root.Children.Add(right);
        Content = root;

        Closed += (_, _) => _open = null;
        SourceInitialized += (_, _) => Dwm.DarkTitleBar(this);
        ContentRendered += (_, _) => Dwm.CaptionColor(this, (Color)FindResource("CaptionColor"));
        Build();
        _taskbarTabs.Tabs.SelectedIndex = 0;
        _widgetTabs.Tabs.SelectedIndex = 0;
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
        TabsPage(_taskbarTabs, "Taskbar+", "");
        SubPage("Layout");
        Choice<AppBarEdge>("Position on screen", nameof(Settings.Edge));
        Choice<BarSize>("Size", nameof(Settings.Size));
        Choice<TaskAlignment>("Alignment", nameof(Settings.Alignment));
        Choice<ShellButtonsPlace>("Start and search buttons", nameof(Settings.ShellButtonsPlace), "Bar start puts Start, Search and the other shell buttons at the left (or top) end, with your apps staying centered.");
        Section("Hiding and displays");
        Toggle("Automatically hide the taskbar", nameof(Settings.AutoHide));
        Toggle("Show taskbar on all displays", nameof(Settings.ShowOnAllMonitors));
        Choice<MultiMonitorTasks>("With several displays, show apps on", nameof(Settings.MultiMonitorTasks));

        SubPage("Appearance");
        ThemeRow();
        ColorRow(nameof(Settings.BarColor), "Bar color", "Pick one, or type a hex color like #1E1E2E. Add alpha in front (#80000000) to see through it.");
        Choice<AccentSource>("Accent color", nameof(Settings.AccentSource), "Wallpaper picks a color from your wallpaper and follows it when it changes.");

        Section("Theme editor", "Make your own theme: pick colors, corners and glass, and see them on the taskbar as you go.");
        ThemeEditorRows();

        SubPage("Start & Search");
        Section("Start");
        Toggle("Start button", nameof(Settings.ShowStart));
        Choice<StartAction>("Start opens", nameof(Settings.StartAction));
        Choice<WinKeyAction>("Windows key opens", nameof(Settings.WinKey), "Search opens the Desktop+ search bar. Windows Start leaves the key to Windows.");
        Choice<StartIcon>("Start icon", nameof(Settings.StartIcon), preview: true);
        IconFileRow("Custom Start icon", nameof(Settings.StartIconFile), "start");
        Toggle("Force theme icons", nameof(Settings.ForceThemeIcons), "Themes with their own Start icon use it, like the flag on Windows XP, Vista and 7. This wins over a custom Start icon.");
        Section("Search");
        Toggle("Search button", nameof(Settings.ShowSearch));
        Choice<SearchAction>("Search opens", nameof(Settings.SearchAction), "Desktop+ search finds apps, files and settings. Start with = to calculate or / to search the web.");
        Choice<SearchIcon>("Search button style", nameof(Settings.SearchIcon), "A search box shows as a magnifier on a vertical bar.", preview: true);
        IconFileRow("Custom Search icon", nameof(Settings.SearchIconFile), "search");
        Section("Other buttons");
        Toggle("Task View", nameof(Settings.ShowTaskView));
        Toggle("Widgets", nameof(Settings.ShowWidgets));
        Toggle("Copilot", nameof(Settings.ShowCopilot));

        SubPage("Buttons");
        Section("Look");
        Choice<CombineMode>("Combine buttons and hide labels", nameof(Settings.Combine));
        Toggle("Show labels on uncombined buttons", nameof(Settings.ShowLabels));
        OffsetRow();
        Toggle("Magnify icons under the mouse", nameof(Settings.MagnifyOnHover), "The hovered icon grows, its two neighbors a little. Like the macOS Dock.");
        Choice<MagnifyStrength>("Magnify strength", nameof(Settings.MagnifyStrength), "Subtle 20% / 5%, Medium 30% / 8%, Strong 45% / 12%.");
        Choice<TaskAnimation>("Animate icons when apps open or close", nameof(Settings.TaskAnimation), "The icons slide to their new place instead of jumping.");
        Section("On the buttons");
        Toggle("Window previews on hover", nameof(Settings.ShowThumbnails));
        Toggle("Window tabs", nameof(Settings.ShowWindowTabs), "A tab for each window of the app you are using. Click one to switch to it.");
        Toggle("Progress bars", nameof(Settings.ShowProgress));
        Toggle("Badges", nameof(Settings.ShowBadges), "Unread counts and status icons apps put on their button.");
        Toggle("Flashing", nameof(Settings.ShowFlashing), "Apps that need your attention.");
        Section("Clicks and keys");
        Choice<MiddleClickAction>("Middle click", nameof(Settings.MiddleClick));
        Toggle("End task in right-click menu", nameof(Settings.ShowEndTask));
        Toggle("Win+1 to Win+9 open taskbar apps", nameof(Settings.WinNumberHotkeys));

        SubPage("Tray & Clock");
        Section("Tray");
        Toggle("Media controls", nameof(Settings.ShowMedia), "What's playing, with play, pause and skip. Works with Spotify, browsers and most players.");
        Toggle("Show lyrics on media", nameof(Settings.ShowLyrics), "Adds the song's lyrics to the media panel for Spotify and other music players. They come from lrclib.net, which is sent only the artist, title and length of the playing song.");
        Toggle("System tray", nameof(Settings.ShowTray));
        Toggle("Wi-Fi, volume and battery open Quick Settings", nameof(Settings.SystemIconsOpenQuickSettings));
        Toggle("Input language", nameof(Settings.ShowLanguage));
        Toggle("Scroll to change volume and brightness", nameof(Settings.ScrollLevels), "Scroll over the tray icons for volume, or over the clock for screen brightness. Brightness works on laptop screens and on monitors with DDC/CI turned on.");
        Section("Clock");
        Toggle("Clock", nameof(Settings.ShowClock));
        Toggle("Date", nameof(Settings.ShowDate));
        Toggle("Seconds", nameof(Settings.ShowSeconds));
        Section("Desktop");
        Toggle("Show desktop button", nameof(Settings.ShowDesktopButton));
        Toggle("Peek at desktop when hovering it", nameof(Settings.PeekDesktop));

        Section("Tray icons", "Icons that always show. The rest go in the overflow menu.");
        TrayIconRows();

        SubPage("Dock", "A second bar you fill with anything, in any order, with its own look. Items you put on the Dock leave the taskbar.");
        Toggle("Show the Dock", nameof(Settings.SecondBar));
        Choice<AppBarEdge>("Position on screen", nameof(Settings.SecondBarEdge), "On the same edge as the taskbar, the two bars stack.");
        DockItemRows();
        Section("Look");
        Choice<DockWidth>("Width", nameof(Settings.DockWidth), "Fit shrinks the Dock to its items so it floats. Full spans the edge; spacers then push items apart.");
        Choice<DockAlign>("Position when it fits", nameof(Settings.DockAlign));
        ThemeRow("Dock theme", nameof(Settings.DockTheme), "Give the Dock a different theme from the taskbar.");
        ColorRow(nameof(Settings.DockColor), "Dock color", "Leave on Theme default to use the Dock theme's color.");
        NumberRow("Height", nameof(Settings.DockSize), 2, v => $"{v} px");
        NumberRow("Gap from the screen edge", nameof(Settings.DockGap), 2, v => $"{v} px", "Adds space around the Dock so it floats off the edge.");
        NumberRow("Corner roundness", nameof(Settings.DockRadius), 2, v => v < 0 ? "Theme" : $"{v} px");
        NumberRow("Background opacity", nameof(Settings.DockOpacity), 5, v => $"{v}%", "Lower it to see through the Dock. Icons and text stay solid.");
        Section("Behavior");
        Toggle("Keep windows out of the Dock", nameof(Settings.DockReserve), "Off lets windows go under the Dock, like a floating dock.");
        Toggle("Automatically hide the Dock", nameof(Settings.DockAutoHide));

        SubPage("App Rules", "Change the taskbar while a certain app is in front: hide it to give the app the whole screen, or switch to another theme. It goes back as soon as you switch to another app.");
        AppRuleRows();

        TabsPage(_widgetTabs, "Widgets", "", wrap: true);
        SubPage("Look", "Widgets sit on your desktop, under your windows. Drag one to move it, or right-click it to resize it.");
        WidgetThemeRow();
        WidgetFontRow();
        ColorRow(nameof(Settings.WidgetAccent), "Accent color", "The color of the bars, today's date, the timer and the lyrics glow. Theme default follows your accent color.", AccentSwatches);
        Choice<WidgetShape>("Widget shape", nameof(Settings.WidgetShape), "Theme uses the theme's corners. Leaf rounds two opposite corners; Bubble keeps one corner sharp, like a chat bubble.");
        Toggle("Auto contrast", nameof(Settings.WidgetAutoContrast), "Looks at the wallpaper behind each widget and switches the text to black or white when the theme's color would be hard to read. Updates when you move a widget or change the wallpaper.");
        NumberRow("Text shadow", nameof(Settings.WidgetTextShadow), 1, n => n == 0 ? "Off" : n.ToString(), "A shadow under widget text and icons so they stay readable over a bright wallpaper. Higher is thicker; Off removes it.");
        Toggle("Lock position and size", nameof(Settings.LockWidgets), "Widgets can't be moved or resized. Also on each widget's right-click menu.");

        SubPage("Clock");
        Toggle("Clock", nameof(Settings.ClockWidget), "Large time and date.");

        SubPage("System");
        Toggle("System monitor", nameof(Settings.SystemWidget), "CPU, memory and graphics card use, updated every 2 seconds.");
        Toggle("Memory used and total", nameof(Settings.SystemMemoryDetail), "Shows how much memory is in use out of what the PC has, like 11.2 of 32 GB, instead of only a percentage.");
        Toggle("Graphics card", nameof(Settings.SystemGpu), "Adds a GPU row. It shows the busiest part of your graphics card, the same way Task Manager does.");

        SubPage("Media");
        Toggle("Media", nameof(Settings.MediaWidget), "What's playing, with play, pause and skip. Shows only while something plays.");
        MediaSourceRow();
        Choice<LyricsStyle>("Lyrics style", nameof(Settings.LyricsStyle), "Large makes the panel wider, with a big glowing line that fills in as it is sung and the lines around it fading out.");
        Toggle("Visualizer", nameof(Settings.MediaVisualizer), "Animated bars under the media widget that move with what your PC plays. Only listens while music is playing.");
        Choice<VisualizerStyle>("Visualizer look", nameof(Settings.VisualizerStyle), "Bars are glass capsules, Mirror grows from the middle, Wave is a smooth ribbon and Dots is a grid of lights.");

        SubPage("Weather");
        Toggle("Weather", nameof(Settings.WeatherWidget), "Temperature, sky and today's high and low from Open-Meteo, updated every 30 minutes.");
        TextRow("Weather city", nameof(Settings.WeatherCity), "Type a city, like Amsterdam or New York. Only the city name is sent to Open-Meteo.");
        Choice<TemperatureUnit>("Temperature", nameof(Settings.WeatherUnit), "Automatic follows your Windows region: Fahrenheit in the US, Celsius almost everywhere else.");

        SubPage("Calendar");
        Toggle("Calendar", nameof(Settings.CalendarWidget), "This month with today marked. Click a day to add an event or a goal in a color you pick; events show as circles and goals as squares. Hover a marked day to see what's on it. Click the month name to jump back to today.");

        SubPage("Notes");
        Toggle("Notes", nameof(Settings.NotesWidget), "A sticky note. Click it to type; it saves as you go. It starts one line tall and grows as you write.");

        SubPage("Network");
        Toggle("Network speed", nameof(Settings.NetworkWidget), "Download and upload speed, updated every 2 seconds.");

        SubPage("Battery");
        Toggle("Battery", nameof(Settings.BatteryWidget), "Charge level and time left.");

        SubPage("Focus timer");
        Toggle("Focus timer", nameof(Settings.PomodoroWidget), "A Pomodoro timer: focus, then a short break, with a sound when each one ends.");
        NumberRow("Focus minutes", nameof(Settings.PomodoroMinutes), 5, m => $"{m} min");
        NumberRow("Break minutes", nameof(Settings.PomodoroBreakMinutes), 1, m => $"{m} min");

        SubPage("Quick launch");
        Toggle("Quick launch", nameof(Settings.QuickLaunchWidget), "A grid of your favourite apps. Click + or drop apps onto it to add them; right-click an icon to remove it.");
        TextRow("Title", nameof(Settings.QuickLaunchTitle), "The heading above the icons. Leave it empty to hide it.");
        Toggle("Show the + button", nameof(Settings.QuickLaunchAdd), "Turn off to hide the + once your apps are set. You can still drop apps onto the widget.");

        SubPage("To-do");
        Toggle("To-do list", nameof(Settings.TodoWidget), "Tasks you can tick off. Type one and press Enter; it saves as you go.");

        SubPage("Volume");
        Toggle("Volume mixer", nameof(Settings.VolumeWidget), "Master volume, a switch between your speakers and headphones, and a volume slider for each app that is making sound.");

        SubPage("Gallery");
        Toggle("Gallery", nameof(Settings.GalleryWidget), "A photo or a video of your choice on the desktop. Right-click it to swap the picture.");
        FileRow("Photo or video", nameof(Settings.GalleryFile), Widgets.GalleryWidget.Filter, path => File.Exists(path) ? path : null,
            "That file can't be found.",
            "Photos are shown at the size you pick, so even big ones use little memory. Videos loop without sound and pause in Extreme performance mode, but a playing video keeps redrawing the widget, which costs some CPU. GIFs show their first frame.");
        NumberRow("Width", nameof(Settings.GallerySize), 40, w => $"{w} px", "The height follows the picture's own shape.");
        NumberRow("Corner radius", nameof(Settings.GalleryRadius), 4, r => r == 0 ? "Square" : $"{r} px");
        NumberRow("Shadow", nameof(Settings.GalleryShadow), 1, n => n == 0 ? "Off" : n.ToString(), "A soft shadow under the picture. Higher is bigger and darker.");
        Toggle("Card", nameof(Settings.GalleryFrame), "Puts the picture on a widget card in your widget theme. Off shows only the picture.");

        Page("Wallpaper+", "\uEA89", "A looping video behind your desktop icons. It plays muted unless you raise the volume, and pauses when a window covers the screen, when the PC is locked and in Extreme performance mode, so it uses almost nothing while you work.");
        FileRow(System.Windows.Forms.Screen.AllScreens.Length > 1 ? "Video (main display)" : "Video", nameof(Settings.LiveWallpaper), Wallpaper.LiveWallpaper.Filter, path => File.Exists(path) ? path : null,
            "That file can't be found.",
            "MP4 (H.264 or HEVC) at your screen's resolution, 30 fps, is lightest. The file stays where it is. Clear goes back to your normal wallpaper.");
        EngineRow();
        int number = 2;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens.Where(s => !s.Primary))
        {
            ScreenVideoRow(screen, number++);
        }

        Choice<Wallpaper.VideoFit>("Fit", nameof(Settings.LiveWallpaperFit), "Fill crops to cover the screen. Fit shows the whole video with bars.");
        Choice<Wallpaper.VideoFlip>("Flip", nameof(Settings.LiveWallpaperFlip), "Mirror the video sideways, upside down or both.");
        NumberRow("Speed", nameof(Settings.LiveWallpaperSpeed), 5, v => $"{v}%", "100% is normal speed. Lower is slow motion.");
        NumberRow("Volume", nameof(Settings.LiveWallpaperVolume), 5, v => v == 0 ? "Muted" : $"{v}%", "Sound from the video. 0 keeps it muted. It pauses with the video.");
        NumberRow("Brightness", nameof(Settings.LiveWallpaperBrightness), 5, v => v > 0 ? $"+{v}%" : $"{v}%", "Makes the video lighter or darker. 0% is the original.");
        NumberRow("Contrast", nameof(Settings.LiveWallpaperContrast), 5, v => $"{v}%", "Pushes lights and darks apart. 100% is the original, lower is flatter.");
        NumberRow("Saturation", nameof(Settings.LiveWallpaperSaturation), 5, v => $"{v}%", "0% is black and white, 100% is the original colour.");
        NumberRow("Vibrance", nameof(Settings.LiveWallpaperVibrance), 5, v => $"{v}%", "Boosts dull colours more than strong ones. Negative mutes them.");
        Toggle("Pause when a window covers the screen", nameof(Settings.LiveWallpaperPauseCovered), "A maximized or fullscreen window pauses it. Off keeps it playing all the time.");

        Page("Explorer+ (Beta)", "\uEAAD", "Options for the Desktop+ file explorer, which opens from the Start menu. They don't change the taskbar.");
        Toggle("Enable Explorer+ (Beta)", nameof(Settings.ExplorerEnabled), "Still in testing and may have bugs. Off opens Windows Explorer instead and puts folder opening back.");
        Section("Opening");
        Choice<ExplorerStart>("Start in", nameof(Settings.ExplorerStart), "Where a new Explorer window opens.");
        Toggle("Show hidden files", nameof(Settings.ExplorerShowHidden), "Also the checkbox at the bottom of the window.");
        Toggle("Open folders with Explorer+", nameof(Settings.ExplorerDefault), "Folders and drives open here instead of Windows Explorer. Off puts it back. Win+E is unchanged.");
        Section("Look");
        ThemeRow("Theme", nameof(Settings.ExplorerTheme), "Give Explorer+ its own theme, separate from the taskbar.");
        Choice<ExplorerRows>("Row height", nameof(Settings.ExplorerRows), "Compact fits more files on screen.");
        Toggle("Sidebar", nameof(Settings.ExplorerSidebar), "Quick access folders and drives on the left.");
        Toggle("Glass title bar", nameof(Settings.ExplorerGlass), "Glass behind the title bar and toolbar on glass themes. Off keeps it flat.");
        Section("Columns");
        Toggle("Date modified", nameof(Settings.ExplorerShowDate));
        Toggle("Type", nameof(Settings.ExplorerShowType));
        Toggle("Size", nameof(Settings.ExplorerShowSize));

        Page("QoL Features", "\uEB4D", "Small tools from the same maker. They run on their own, outside Desktop+, so one crashing never takes the bar down.");
        CompanionRows();

        Page("Performance", "", "Turn off effects to save power. Fullscreen games and videos always get Extreme.");
        Choice<PerformanceMode>("Plugged in", nameof(Settings.PerformancePluggedIn), "Minimal stops animations. Extreme also pauses glass and widget updates.");
        Choice<PerformanceMode>("On battery", nameof(Settings.PerformanceOnBattery));
        Choice<PerformanceMode>("With energy saver on", nameof(Settings.PerformanceOnSaver));

        Page("General", "");
        Toggle("Start Desktop+ when I sign in", nameof(Settings.RunAtStartup),
            "Starts right at sign-in, before other startup apps, and keeps the Windows taskbar hidden in between.");
        var copy = new Button { Content = "Copy" };
        copy.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        copy.Click += (_, _) => WindowsTaskbarSettings.Read(Safety.TaskbarGuard.OriginalAutoHide()).ApplyTo(Settings.Instance);
        AddLabeled("Copy settings from the Windows taskbar", copy, "Edge, alignment, combining and the other options it shares with Desktop+.");
        BackupRow();
    }

    private void BackupRow()
    {
        var export = new Button { Content = "Back up" };
        export.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        export.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = Backup.Filter, FileName = $"Desktop+ {DateTime.Now:yyyy-MM-dd}.desktopplus" };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                Backup.Export(dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, $"The backup couldn't be saved: {ex.Message}", "Desktop+", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        var import = new Button { Content = "Restore", Margin = new Thickness(8, 0, 0, 0) };
        import.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        import.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Backup.Filter };
            if (dialog.ShowDialog(this) != true
                || MessageBox.Show(this, "Replace all your Desktop+ settings with the ones in this backup?", "Desktop+", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                Backup.Import(dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                MessageBox.Show(this, $"That backup can't be restored: {ex.Message}", "Desktop+", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        AddLabeled("Back up and restore", new StackPanel { Orientation = Orientation.Horizontal, Children = { export, import } },
            "Saves all settings, your own themes and custom icons in one .desktopplus file. Live wallpaper videos aren't included; they stay where they are.");
    }

    private FrameworkElement SearchBox()
    {
        var box = new TextBox { Height = 32, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(32, 0, 10, 0), BorderThickness = new Thickness(1), FontSize = 13 };
        box.SetResourceReference(ForegroundProperty, "Foreground");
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
            foreach (StackPanel page in Groups.FirstOrDefault(g => g.Root == item.Tag)?.Pages ?? (IEnumerable<StackPanel>)[(StackPanel)item.Tag])
            {
                foreach (Border box in page.Children.OfType<Border>().Where(b => b.Tag is nameof(Group)))
                {
                    bool shown = false;
                    foreach (Card card in CardsIn(box))
                    {
                        bool hit = words.All(card.SearchText.Contains);
                        card.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
                        shown |= hit;
                    }

                    box.Visibility = shown || words.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                    any |= shown;
                }

                foreach (TextBlock heading in page.Children.OfType<TextBlock>().Where(h => h.Tag is nameof(Section)))
                {
                    heading.Visibility = words.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            item.Visibility = any || words.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (any && first == null)
            {
                first = item;
            }
        }

        ShowAllSubPages(words.Length > 0);

        if (_nav.SelectedItem is ListBoxItem { Visibility: not Visibility.Visible } && first != null)
        {
            _nav.SelectedItem = first;
        }
    }

    private void Page(string title, string glyph, string? description = null)
    {
        NewPage(title, description);
        _nav.Items.Add(NavEntry(title, glyph, _pageRoot));
    }

    // One nav entry whose sub tabs are pages that only show inside it.
    private void TabsPage(TabGroup group, string title, string glyph, bool wrap = false)
    {
        _group = group;
        group.Wrap = wrap;
        group.Root.Children.Add(group.Body);
        group.Tabs.SetResourceReference(ItemsControl.ItemContainerStyleProperty, "SegmentStyle");
        if (wrap)
        {
            group.Tabs.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        }
        else
        {
            group.Tabs.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.UniformGrid)));
            group.Tabs.ItemsPanel.VisualTree.SetValue(System.Windows.Controls.Primitives.UniformGrid.RowsProperty, 1);
        }

        ScrollViewer.SetHorizontalScrollBarVisibility(group.Tabs, ScrollBarVisibility.Disabled);
        group.Tabs.SelectionChanged += (_, _) =>
        {
            if (group.All == null && group.Tabs.SelectedItem is ListBoxItem { Tag: StackPanel page })
            {
                group.Body.Content = page;
            }
        };
        _nav.Items.Add(NavEntry(title, glyph, group.Root));
    }

    private void SubPage(string title, string? description = null)
    {
        NewPage($"{_group.Prefix} {title}", description);
        _group.Pages.Add(_pageRoot);
        _group.Tabs.Items.Add(new ListBoxItem { Content = _group.Wrap ? new TextBlock { Text = title, Margin = new Thickness(11, 0, 11, 0) } : title, Tag = _pageRoot });
    }

    // While searching, every sub tab shows at once so a match is never hidden behind another tab.
    private void ShowAllSubPages(bool on)
    {
        foreach (TabGroup g in Groups)
        {
            if (on && g.All == null)
            {
                g.Body.Content = null;
                g.All = new StackPanel();
                foreach (StackPanel page in g.Pages)
                {
                    g.All.Children.Add(page);
                }

                g.Body.Content = g.All;
                g.Host.Visibility = Visibility.Collapsed;
            }
            else if (!on && g.All != null)
            {
                g.Body.Content = null;
                g.All.Children.Clear();
                g.All = null;
                g.Host.Visibility = _nav.SelectedItem is ListBoxItem { Tag: StackPanel page } && page == g.Root ? Visibility.Visible : Visibility.Collapsed;
                g.Body.Content = (g.Tabs.SelectedItem as ListBoxItem)?.Tag;
            }
        }
    }

    private void NewPage(string title, string? description)
    {
        _pageTitle = title;
        _pageRoot = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        if (description != null)
        {
            var intro = Subtle(description, new Thickness(2, 0, 0, 14));
            intro.Tag = nameof(Section); // hidden while searching, like section headings
            intro.MaxWidth = 620;
            intro.HorizontalAlignment = HorizontalAlignment.Left;
            _pageRoot.Children.Add(intro);
        }

        Group();
    }

    private static ListBoxItem NavEntry(string title, string glyph, StackPanel page)
    {
        var icon = new TextBlock { Text = glyph, FontSize = 16, Width = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(FontFamilyProperty, "GlyphFont");
        var entry = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center } } };
        return new ListBoxItem { Content = entry, Tag = page, Uid = title };
    }

    private void Group()
    {
        _rows = new StackPanel { Margin = new Thickness(0, -1, 0, 0) };
        var box = new Border { Child = _rows, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 8), Tag = nameof(Group) };
        box.SetResourceReference(BackgroundProperty, "SettingsRow");
        box.SetResourceReference(BorderBrushProperty, "SettingsHairline");
        _pageRoot.Children.Add(box);
    }

    private void Section(string title, string? note = null)
    {
        if (_rows.Children.Count == 0)
        {
            _pageRoot.Children.RemoveAt(_pageRoot.Children.Count - 1);
        }

        var heading = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 22, 0, note == null ? 8 : 3), Tag = nameof(Section) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        _pageRoot.Children.Add(heading);
        if (note != null)
        {
            TextBlock text = Subtle(note, new Thickness(4, 0, 0, 8));
            text.Tag = nameof(Section);
            _pageRoot.Children.Add(text);
        }

        Group();
    }

    private static IEnumerable<Card> CardsIn(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(child => child is Card card ? [card] : CardsIn(child));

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

    private void CompanionRows()
    {
        var refreshers = new List<Action>();
        foreach (Companion app in CompanionApps.All)
        {
            var status = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            status.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
            var button = new Button { MinWidth = 84 };
            button.SetResourceReference(StyleProperty, "SettingsButtonStyle");
            AutomationProperties.SetName(button, app.Name);

            void Refresh()
            {
                if (CompanionApps.IsRunning(app))
                {
                    (status.Text, button.Content, button.IsEnabled) = ("Running", "Stop", true);
                }
                else if (CompanionApps.FindExe(app) != null)
                {
                    (status.Text, button.Content, button.IsEnabled) = ("Installed", "Start", true);
                }
                else if (app.Repo == null)
                {
                    (status.Text, button.Content, button.IsEnabled) = ("Not released yet", "Install", false);
                }
                else
                {
                    (status.Text, button.Content, button.IsEnabled) = ("Not installed", "Install", true);
                }
            }

            button.Click += async (_, _) =>
            {
                try
                {
                    if (CompanionApps.IsRunning(app))
                    {
                        if (!CompanionApps.Stop(app))
                        {
                            MessageBox.Show(this, $"{app.Name} runs as administrator, so Desktop+ can't close it. Use Exit in its tray menu.", "Desktop+", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    else if (CompanionApps.FindExe(app) is { } exe)
                    {
                        CompanionApps.Start(exe);
                    }
                    else if (MessageBox.Show(this, $"Download {app.Name} from {CompanionApps.SourceOf(app)} and run it?", "Install " + app.Name, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
                    {
                        button.IsEnabled = false;
                        button.Content = "Installing…";
                        CompanionApps.Start(await CompanionApps.InstallAsync(app));
                    }
                }
                catch (Exception ex)
                {
                    Log.Error($"Installing {app.Name} failed", ex);
                    MessageBox.Show(this, $"Couldn't install {app.Name}: {ex.Message}", "Desktop+", MessageBoxButton.OK, MessageBoxImage.Warning);
                }

                await Task.Delay(700); // the tray app needs a moment to start or exit
                Refresh();
            };

            refreshers.Add(Refresh);
            Refresh();
            AddLabeled(app.Name, new StackPanel { Orientation = Orientation.Horizontal, Children = { status, button } }, app.Blurb);
        }

        Activated += (_, _) => refreshers.ForEach(r => r());
    }

    private void EngineRow()
    {
        var videos = Wallpaper.WallpaperEngine.Installed();
        if (videos.Count == 0)
        {
            return;
        }

        var combo = new ComboBox { Width = 240, ItemsSource = videos, DisplayMemberPath = nameof(Wallpaper.EngineVideo.Title) };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        void Show() => combo.SelectedItem = videos.FirstOrDefault(v => v.Path == Settings.Instance.LiveWallpaper);
        Show();
        var refresh = new Button { Content = "Refresh", Margin = new Thickness(8, 0, 0, 0) };
        refresh.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        refresh.Click += (_, _) =>
        {
            videos = Wallpaper.WallpaperEngine.Installed();
            combo.ItemsSource = videos;
            Show();
        };
        Watch(nameof(Settings.LiveWallpaper), Show);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is Wallpaper.EngineVideo video && video.Path != Settings.Instance.LiveWallpaper)
            {
                Settings.Instance.LiveWallpaper = video.Path;
            }
        };
        AutomationProperties.SetName(combo, "Wallpaper Engine");
        AddLabeled("Wallpaper Engine", new StackPanel { Orientation = Orientation.Horizontal, Children = { combo, refresh } }, $"Your installed video wallpapers. Refresh after subscribing to new ones. Scene and web wallpapers aren't listed because they aren't video files. The files stay in Steam.");
    }

    private void IconFileRow(string label, string property, string name) =>
        FileRow(label, property, CustomIcon.Filter, path => CustomIcon.Import(path, name),
            "Desktop+ can't read that picture. Use a PNG, ICO, JPG or BMP file.",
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
                MessageBox.Show(this, unreadable, "Desktop+", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    private static readonly (string Name, string Value)[] AccentSwatches =
    [
        ("Theme default", ""), ("Red", "#FF5C5C"), ("Orange", "#FF9F43"), ("Yellow", "#FFD93D"), ("Green", "#4ADE80"),
        ("Cyan", "#22D3EE"), ("Blue", "#4C8DFF"), ("Violet", "#A78BFA"), ("Pink", "#F472B6"),
    ];

    private void MediaSourceRow()
    {
        var combo = new ComboBox { Width = 240 };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        var ids = new List<string>();
        bool filling = false;
        void Fill()
        {
            filling = true;
            string chosen = Settings.Instance.MediaSource;
            ids = [""];
            var names = new List<string> { "Automatic" };
            foreach (string id in Media.MediaSession.Instance.Sources())
            {
                ids.Add(id);
                names.Add(Media.MediaSession.Friendly(id));
            }

            if (chosen.Length > 0 && !ids.Any(i => string.Equals(i, chosen, StringComparison.OrdinalIgnoreCase)))
            {
                ids.Add(chosen);
                names.Add(Media.MediaSession.Friendly(chosen) + " (not playing)");
            }

            combo.ItemsSource = names;
            combo.SelectedIndex = Math.Max(0, ids.FindIndex(i => string.Equals(i, chosen, StringComparison.OrdinalIgnoreCase)));
            filling = false;
        }

        Fill();
        combo.DropDownOpened += (_, _) => Fill(); // pick up apps that started playing since this page opened
        combo.SelectionChanged += (_, _) =>
        {
            if (!filling && combo.SelectedIndex >= 0 && combo.SelectedIndex < ids.Count)
            {
                Settings.Instance.MediaSource = ids[combo.SelectedIndex];
            }
        };
        AutomationProperties.SetName(combo, "Media source");
        AddLabeled("Media source", combo, "Which app the media widget and the tray media button follow. Automatic follows whatever Windows says is playing. A browser covers every site in it, YouTube included. Open the list while the app plays so it shows up.");
    }

    private void ColorRow(string property, string label, string description, (string Name, string Value)[]? swatches = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, value) in swatches ?? Swatches)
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

        row.Children.Add(WheelButton(row, property));
        var custom = new TextBox { Width = 96, Height = 28, Margin = new Thickness(6, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1) };
        custom.SetResourceReference(ForegroundProperty, "Foreground");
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

    // A rainbow dot that opens a colour wheel, for people who would rather pick a shade than type a hex code.
    private Button WheelButton(StackPanel row, string property)
    {
        var info = typeof(Settings).GetProperty(property)!;
        var button = new Button { Width = 24, Height = 24, Margin = new Thickness(0, 0, 6, 0), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Pick from a color wheel" };
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        var face = new Image { Source = ColorWheel.Disc(48, 1), Width = 24, Height = 24 };
        RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        button.Content = face;
        AutomationProperties.SetName(button, "Color wheel");

        var hex = new TextBlock { FontSize = 12, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        hex.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        var box = new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(0, 6, 0, 0) };
        box.SetResourceReference(BackgroundProperty, "SettingsBackground");
        box.SetResourceReference(Border.BorderBrushProperty, "SettingsHairline");
        var popup = new Popup { PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = box };
        row.Children.Add(popup);

        button.Click += (_, _) =>
        {
            string? now = info.GetValue(Settings.Instance) as string;
            Color start = Taskbar.ParseColor(now ?? "") ?? (TryFindResource("AccentBrush") is SolidColorBrush { Color: var accent } ? accent : Colors.White);
            byte alpha = start.A;
            var wheel = new ColorWheel(start);
            hex.Text = ToHex(start);
            wheel.Changed += color =>
            {
                Color shown = Color.FromArgb(alpha, color.R, color.G, color.B);
                hex.Text = ToHex(shown);
                info.SetValue(Settings.Instance, ToHex(shown));
            };
            box.Child = new StackPanel { Children = { wheel, hex } };
            popup.IsOpen = true;
        };
        return button;
    }

    private static string ToHex(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";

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

    private TextBox TextRow(string label, string property, string? description = null)
    {
        var box = new TextBox { Width = 200, Height = 28, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1) };
        box.SetResourceReference(ForegroundProperty, "Foreground");
        box.SetBinding(TextBox.TextProperty, new Binding(property) { Source = Settings.Instance, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        box.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            }
        };
        AutomationProperties.SetName(box, label);
        AddLabeled(label, box, description);
        return box;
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

    private void ThemeRow(string label, string property, string note)
    {
        const string same = "Same as taskbar";
        var combo = new ComboBox { Width = 200 };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        System.Reflection.PropertyInfo prop = typeof(Settings).GetProperty(property)!;
        void Fill()
        {
            string current = (string)prop.GetValue(Settings.Instance)!;
            combo.ItemsSource = ThemeManager.Available().Prepend(same).ToList();
            combo.SelectedItem = current.Length == 0 ? same : current;
        }

        Fill();
        combo.DropDownOpened += (_, _) => Fill();
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string name)
            {
                prop.SetValue(Settings.Instance, name == same ? "" : name);
            }
        };
        AddLabeled(label, combo, note);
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

    private void AppRuleRows()
    {
        var app = new ComboBox { Width = 170, IsEditable = true };
        app.SetResourceReference(StyleProperty, "ComboStyle");
        app.DropDownOpened += (_, _) => app.ItemsSource = System.Diagnostics.Process.GetProcesses()
            .Where(p => p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId)
            .Select(p => p.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        AutomationProperties.SetName(app, "App");
        var action = new ComboBox { Width = 170, Margin = new Thickness(8, 0, 0, 0), ItemsSource = new[] { AppRule.Hide }.Concat(ThemeManager.Available()).ToList(), SelectedIndex = 0 };
        action.SetResourceReference(StyleProperty, "ComboStyle");
        AutomationProperties.SetName(action, "Rule action");
        var add = new Button { Content = "Add", Margin = new Thickness(8, 0, 0, 0) };
        add.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        add.Click += (_, _) =>
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(app.Text.Trim());
            if (name.Length == 0 || action.SelectedItem is not string what)
            {
                return;
            }

            Settings.Instance.AppRules = [.. Settings.Instance.AppRules.Where(r => !string.Equals(r.App, name, StringComparison.OrdinalIgnoreCase)), new AppRule(name, what)];
            app.Text = "";
        };
        AddLabeled("Add a rule", new StackPanel { Orientation = Orientation.Horizontal, Children = { app, action, add } },
            "Pick a running app or type its program name, like chrome or vlc.");

        var list = new StackPanel();
        _rows.Children.Add(list);
        void Build()
        {
            list.Children.Clear();
            foreach (AppRule rule in Settings.Instance.AppRules)
            {
                var remove = StepButton("", "Remove", () => Settings.Instance.AppRules = Settings.Instance.AppRules.Where(r => r != rule).ToList());
                var row = new DockPanel();
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                row.Children.Add(new TextBlock { Text = $"{rule.App}:  {(rule.Action == AppRule.Hide ? "hide the taskbar" : rule.Action + " theme")}", FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
                list.Children.Add(new Card { Child = row, SearchText = $"rule {rule.App} {rule.Action}".ToLowerInvariant() });
            }
        }

        Build();
        Watch(nameof(Settings.AppRules), Build);
    }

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
        text.Children.Add(new TextBlock { Text = label, FontSize = 13.5, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap });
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
        var block = new TextBlock { Text = text, FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = margin };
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

        public Card()
        {
            Background = Brushes.Transparent;
            Padding = new Thickness(16, 10, 14, 10);
            MinHeight = 48;
        }

        // The group box clips the first row's line, so only lines between rows show.
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (TryFindResource("SettingsHairline") is Brush line)
            {
                dc.DrawRectangle(line, null, new Rect(16, 0, Math.Max(0, ActualWidth - 16), 1));
            }
        }
    }

    private static string Words(string name)
    {
        if (name.Length == 0)
        {
            return name;
        }

        string spaced = CamelBoundary().Replace(name, " $1").ToLowerInvariant().Replace("desktop plus", "Desktop+");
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
