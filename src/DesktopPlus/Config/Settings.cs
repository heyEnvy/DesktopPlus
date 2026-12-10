using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using ManagedShell.AppBar;

namespace DesktopPlus.Config;

public enum CombineMode { Always, WhenFull, Never }
public enum TaskAlignment { Center, Left }
public enum MultiMonitorTasks { AllBars, BarWhereWindowIs, PrimaryAndWhereWindowIs }
public enum MiddleClickAction { NewWindow, CloseWindow, Nothing }
public enum StartAction { Launcher, WindowsStart }
public enum BarSize { Small, Default, Large }
public enum MagnifyStrength { Subtle, Medium, Strong }
public enum StartIcon { Windows, WindowsColor, WindowsFlag, Moon, Dots, Orb }
public enum SearchIcon { Magnifier, Sparkle, SearchBox }
public enum SearchAction { DesktopPlusSearch, WindowsSearch }
public enum TaskAnimation { None, Smooth, Bounce }
public enum WinKeyAction { Search, Start, WindowsStart }
public enum AccentSource { Wallpaper, Windows, Theme }
public enum ShellButtonsPlace { WithApps, BarStart }
public enum DockItem { Start, Search, TaskView, Apps, Tabs, Media, Tray, Language, Clock, ShowDesktop, System, Separator, Spacer }
public enum DockWidth { Full, Fit }
public enum DockAlign { Start, Center, End }

public sealed record AppRule(string App, string Action)
{
    public const string Hide = "Hide the taskbar";
}

public enum TemperatureUnit { Automatic, Celsius, Fahrenheit }

public enum LyricsStyle { Compact, Large }

public enum VisualizerStyle { Bars, Mirror, Wave, Dots }

public enum WidgetShape { Theme, Square, Rounded, Pill, Leaf, Bubble }

public enum CalendarMark { Event, Goal }

/// <summary>An event or a goal on a calendar day, highlighted in its color (a hex like #4C8DFF).</summary>
public sealed record CalendarEntry(DateOnly Date, CalendarMark Kind, string Text, string Color);
public enum ExplorerStart { Home, ThisPc, Desktop, Downloads, Documents }
public enum ExplorerRows { Compact, Comfortable, Spacious }

public sealed class Settings : INotifyPropertyChanged
{
    public static Settings Instance { get; private set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private DispatcherTimer? _saveTimer;

    private AppBarEdge _edge = AppBarEdge.Bottom;
    public AppBarEdge Edge { get => _edge; set => Set(ref _edge, value); }

    private BarSize _size = BarSize.Default;
    public BarSize Size { get => _size; set => Set(ref _size, value); }

    private TaskAlignment _alignment = TaskAlignment.Center;
    public TaskAlignment Alignment { get => _alignment; set => Set(ref _alignment, value); }

    private ShellButtonsPlace _shellButtonsPlace = ShellButtonsPlace.WithApps;
    public ShellButtonsPlace ShellButtonsPlace { get => _shellButtonsPlace; set => Set(ref _shellButtonsPlace, value); }

    private int _taskOffset;
    public int TaskOffset { get => _taskOffset; set => Set(ref _taskOffset, Math.Clamp(value, -600, 600)); }

    private TaskAnimation _taskAnimation = TaskAnimation.Smooth;
    public TaskAnimation TaskAnimation { get => _taskAnimation; set => Set(ref _taskAnimation, value); }

    private string _barColor = "";
    public string BarColor { get => _barColor; set => Set(ref _barColor, (value ?? "").Trim()); }

    private bool _autoHide;
    public bool AutoHide { get => _autoHide; set => Set(ref _autoHide, value); }

    private bool _showOnAllMonitors = true;
    public bool ShowOnAllMonitors { get => _showOnAllMonitors; set => Set(ref _showOnAllMonitors, value); }

    private MultiMonitorTasks _multiMonitorTasks = MultiMonitorTasks.BarWhereWindowIs;
    public MultiMonitorTasks MultiMonitorTasks { get => _multiMonitorTasks; set => Set(ref _multiMonitorTasks, value); }

    private string _theme = "Black";
    public string Theme { get => _theme; set => Set(ref _theme, value); }

    private CombineMode _combine = CombineMode.Always;
    public CombineMode Combine { get => _combine; set => Set(ref _combine, value); }

    private bool _showLabels;
    public bool ShowLabels { get => _showLabels; set => Set(ref _showLabels, value); }

    private bool _showThumbnails = true;
    public bool ShowThumbnails { get => _showThumbnails; set => Set(ref _showThumbnails, value); }

    private bool _showProgress = true;
    public bool ShowProgress { get => _showProgress; set => Set(ref _showProgress, value); }

    private bool _showBadges = true;
    public bool ShowBadges { get => _showBadges; set => Set(ref _showBadges, value); }

    private bool _showFlashing = true;
    public bool ShowFlashing { get => _showFlashing; set => Set(ref _showFlashing, value); }

    private bool _showEndTask = true;
    public bool ShowEndTask { get => _showEndTask; set => Set(ref _showEndTask, value); }

    private MiddleClickAction _middleClick = MiddleClickAction.NewWindow;
    public MiddleClickAction MiddleClick { get => _middleClick; set => Set(ref _middleClick, value); }

    private bool _winNumberHotkeys = true;
    public bool WinNumberHotkeys { get => _winNumberHotkeys; set => Set(ref _winNumberHotkeys, value); }

    public ObservableCollection<string> Pinned { get; set; } = new();

    private bool _pinsImported;
    public bool PinsImported { get => _pinsImported; set => Set(ref _pinsImported, value); }

    private bool _windowsSettingsImported;
    public bool WindowsSettingsImported { get => _windowsSettingsImported; set => Set(ref _windowsSettingsImported, value); }

    private bool _magnifyOnHover;
    public bool MagnifyOnHover { get => _magnifyOnHover; set => Set(ref _magnifyOnHover, value); }

    private MagnifyStrength _magnifyStrength = MagnifyStrength.Medium;
    public MagnifyStrength MagnifyStrength { get => _magnifyStrength; set => Set(ref _magnifyStrength, value); }

    private bool _showStart = true;
    public bool ShowStart { get => _showStart; set => Set(ref _showStart, value); }

    private StartAction _startAction = StartAction.Launcher;
    public StartAction StartAction { get => _startAction; set => Set(ref _startAction, value); }
    private WinKeyAction _winKey = WinKeyAction.Search;
    public WinKeyAction WinKey { get => _winKey; set => Set(ref _winKey, value); }

    private StartIcon _startIcon = StartIcon.Windows;
    public StartIcon StartIcon { get => _startIcon; set => Set(ref _startIcon, value); }

    private string _startIconFile = "";
    public string StartIconFile { get => _startIconFile; set => Set(ref _startIconFile, value ?? ""); }

    private string _searchIconFile = "";
    public string SearchIconFile { get => _searchIconFile; set => Set(ref _searchIconFile, value ?? ""); }

    private bool _forceThemeIcons;
    public bool ForceThemeIcons { get => _forceThemeIcons; set => Set(ref _forceThemeIcons, value); }

    private PerformanceMode _performancePluggedIn = PerformanceMode.Off;
    public PerformanceMode PerformancePluggedIn { get => _performancePluggedIn; set => Set(ref _performancePluggedIn, value); }

    private PerformanceMode _performanceOnBattery = PerformanceMode.Minimal;
    public PerformanceMode PerformanceOnBattery { get => _performanceOnBattery; set => Set(ref _performanceOnBattery, value); }

    private PerformanceMode _performanceOnSaver = PerformanceMode.Extreme;
    public PerformanceMode PerformanceOnSaver { get => _performanceOnSaver; set => Set(ref _performanceOnSaver, value); }

    private AccentSource _accentSource = AccentSource.Wallpaper;
    public AccentSource AccentSource { get => _accentSource; set => Set(ref _accentSource, value); }

    private bool _clockWidget;
    public bool ClockWidget { get => _clockWidget; set => Set(ref _clockWidget, value); }

    private bool _systemWidget;
    public bool SystemWidget { get => _systemWidget; set => Set(ref _systemWidget, value); }

    private bool _mediaWidget;
    public bool MediaWidget { get => _mediaWidget; set => Set(ref _mediaWidget, value); }

    private Dictionary<string, double[]> _widgetPositions = new();
    public Dictionary<string, double[]> WidgetPositions { get => _widgetPositions; set => Set(ref _widgetPositions, value ?? new()); }

    private string _widgetTheme = "Dark";
    public string WidgetTheme { get => _widgetTheme; set => Set(ref _widgetTheme, string.IsNullOrWhiteSpace(value) ? "Dark" : value); }

    private string _liveWallpaper = "";
    public string LiveWallpaper { get => _liveWallpaper; set => Set(ref _liveWallpaper, value ?? ""); }

    private Wallpaper.VideoFit _liveWallpaperFit = Wallpaper.VideoFit.Fill;
    public Wallpaper.VideoFit LiveWallpaperFit { get => _liveWallpaperFit; set => Set(ref _liveWallpaperFit, value); }

    private int _liveWallpaperSpeed = 100;
    public int LiveWallpaperSpeed { get => _liveWallpaperSpeed; set => Set(ref _liveWallpaperSpeed, Math.Clamp(value, 25, 200)); }

    private int _liveWallpaperVolume;
    public int LiveWallpaperVolume { get => _liveWallpaperVolume; set => Set(ref _liveWallpaperVolume, Math.Clamp(value, 0, 100)); }

    private int _liveWallpaperSaturation = 100;
    public int LiveWallpaperSaturation { get => _liveWallpaperSaturation; set => Set(ref _liveWallpaperSaturation, Math.Clamp(value, 0, 200)); }

    private int _liveWallpaperVibrance;
    public int LiveWallpaperVibrance { get => _liveWallpaperVibrance; set => Set(ref _liveWallpaperVibrance, Math.Clamp(value, -100, 100)); }

    private bool _explorerEnabled;
    public bool ExplorerEnabled { get => _explorerEnabled; set => Set(ref _explorerEnabled, value); }

    private ExplorerStart _explorerStart = ExplorerStart.Home;
    public ExplorerStart ExplorerStart { get => _explorerStart; set => Set(ref _explorerStart, value); }

    private ExplorerRows _explorerRows = ExplorerRows.Comfortable;
    public ExplorerRows ExplorerRows { get => _explorerRows; set => Set(ref _explorerRows, value); }

    private bool _explorerShowHidden;
    public bool ExplorerShowHidden { get => _explorerShowHidden; set => Set(ref _explorerShowHidden, value); }

    private bool _explorerSidebar = true;
    public bool ExplorerSidebar { get => _explorerSidebar; set => Set(ref _explorerSidebar, value); }

    private bool _explorerShowDate = true;
    public bool ExplorerShowDate { get => _explorerShowDate; set => Set(ref _explorerShowDate, value); }

    private bool _explorerShowType = true;
    public bool ExplorerShowType { get => _explorerShowType; set => Set(ref _explorerShowType, value); }

    private bool _explorerShowSize = true;
    public bool ExplorerShowSize { get => _explorerShowSize; set => Set(ref _explorerShowSize, value); }

    private bool _explorerGlass = true;
    public bool ExplorerGlass { get => _explorerGlass; set => Set(ref _explorerGlass, value); }

    private string _explorerTheme = "";
    public string ExplorerTheme { get => _explorerTheme; set => Set(ref _explorerTheme, value ?? ""); }

    private bool _explorerDefault;
    public bool ExplorerDefault { get => _explorerDefault; set => Set(ref _explorerDefault, value); }

    private LyricsStyle _lyricsStyle = LyricsStyle.Compact;
    public LyricsStyle LyricsStyle { get => _lyricsStyle; set => Set(ref _lyricsStyle, value); }

    private string _mediaSource = "";
    public string MediaSource { get => _mediaSource; set => Set(ref _mediaSource, value ?? ""); }

    private string _widgetAccent = "";
    public string WidgetAccent { get => _widgetAccent; set => Set(ref _widgetAccent, value ?? ""); }

    private bool _showLyrics;
    public bool ShowLyrics { get => _showLyrics; set => Set(ref _showLyrics, value); }

    private int _liveWallpaperBrightness;
    public int LiveWallpaperBrightness { get => _liveWallpaperBrightness; set => Set(ref _liveWallpaperBrightness, Math.Clamp(value, -100, 100)); }

    private int _liveWallpaperContrast = 100;
    public int LiveWallpaperContrast { get => _liveWallpaperContrast; set => Set(ref _liveWallpaperContrast, Math.Clamp(value, 0, 200)); }

    private Wallpaper.VideoFlip _liveWallpaperFlip;
    public Wallpaper.VideoFlip LiveWallpaperFlip { get => _liveWallpaperFlip; set => Set(ref _liveWallpaperFlip, value); }

    private Dictionary<string, string> _liveWallpaperScreens = new();
    public Dictionary<string, string> LiveWallpaperScreens { get => _liveWallpaperScreens; set => Set(ref _liveWallpaperScreens, value ?? new()); }

    private bool _liveWallpaperPauseCovered = true;
    public bool LiveWallpaperPauseCovered { get => _liveWallpaperPauseCovered; set => Set(ref _liveWallpaperPauseCovered, value); }

    private bool _weatherWidget;
    public bool WeatherWidget { get => _weatherWidget; set => Set(ref _weatherWidget, value); }

    private string _weatherCity = "";
    public string WeatherCity { get => _weatherCity; set => Set(ref _weatherCity, value ?? ""); }

    private TemperatureUnit _weatherUnit = TemperatureUnit.Automatic;
    public TemperatureUnit WeatherUnit { get => _weatherUnit; set => Set(ref _weatherUnit, value); }

    private bool _calendarWidget;
    public bool CalendarWidget { get => _calendarWidget; set => Set(ref _calendarWidget, value); }

    private List<CalendarEntry> _calendarEntries = new();
    public List<CalendarEntry> CalendarEntries { get => _calendarEntries; set => Set(ref _calendarEntries, value ?? new()); }

    private bool _galleryWidget;
    public bool GalleryWidget { get => _galleryWidget; set => Set(ref _galleryWidget, value); }

    private string _galleryFile = "";
    public string GalleryFile { get => _galleryFile; set => Set(ref _galleryFile, value ?? ""); }

    private int _gallerySize = 320;
    public int GallerySize { get => _gallerySize; set => Set(ref _gallerySize, Math.Clamp(value, 120, 1200)); }

    private int _galleryRadius = 18;
    public int GalleryRadius { get => _galleryRadius; set => Set(ref _galleryRadius, Math.Clamp(value, 0, 200)); }

    private int _galleryShadow = 3;
    public int GalleryShadow { get => _galleryShadow; set => Set(ref _galleryShadow, Math.Clamp(value, 0, 6)); }

    private bool _galleryFrame;
    public bool GalleryFrame { get => _galleryFrame; set => Set(ref _galleryFrame, value); }

    private bool _notesWidget;
    public bool NotesWidget { get => _notesWidget; set => Set(ref _notesWidget, value); }

    private string _notesText = "";
    public string NotesText { get => _notesText; set => Set(ref _notesText, value ?? ""); }

    private bool _networkWidget;
    public bool NetworkWidget { get => _networkWidget; set => Set(ref _networkWidget, value); }

    private bool _batteryWidget;
    public bool BatteryWidget { get => _batteryWidget; set => Set(ref _batteryWidget, value); }

    private bool _pomodoroWidget;
    public bool PomodoroWidget { get => _pomodoroWidget; set => Set(ref _pomodoroWidget, value); }

    private bool _quickLaunchWidget;
    public bool QuickLaunchWidget { get => _quickLaunchWidget; set => Set(ref _quickLaunchWidget, value); }

    public ObservableCollection<string> QuickLaunch { get; set; } = new();

    private bool _todoWidget;
    public bool TodoWidget { get => _todoWidget; set => Set(ref _todoWidget, value); }

    /// <summary>One task per line: "x" or "-", a space, then the text.</summary>
    private string _todoText = "";
    public string TodoText { get => _todoText; set => Set(ref _todoText, value ?? ""); }

    private bool _volumeWidget;
    public bool VolumeWidget { get => _volumeWidget; set => Set(ref _volumeWidget, value); }

    private VisualizerStyle _visualizerStyle = VisualizerStyle.Bars;
    public VisualizerStyle VisualizerStyle { get => _visualizerStyle; set => Set(ref _visualizerStyle, value); }

    private int _widgetTextShadow = 1;
    public int WidgetTextShadow { get => _widgetTextShadow; set => Set(ref _widgetTextShadow, Math.Clamp(value, 0, 6)); }

    private bool _systemMemoryDetail = true;
    public bool SystemMemoryDetail { get => _systemMemoryDetail; set => Set(ref _systemMemoryDetail, value); }

    private bool _systemGpu = true;
    public bool SystemGpu { get => _systemGpu; set => Set(ref _systemGpu, value); }

    private string _quickLaunchTitle = "Quick launch";
    public string QuickLaunchTitle { get => _quickLaunchTitle; set => Set(ref _quickLaunchTitle, value ?? ""); }

    private bool _quickLaunchAdd = true;
    public bool QuickLaunchAdd { get => _quickLaunchAdd; set => Set(ref _quickLaunchAdd, value); }

    private bool _mediaVisualizer = true;
    public bool MediaVisualizer { get => _mediaVisualizer; set => Set(ref _mediaVisualizer, value); }

    private int _pomodoroMinutes = 25;
    public int PomodoroMinutes { get => _pomodoroMinutes; set => Set(ref _pomodoroMinutes, Math.Clamp(value, 1, 120)); }

    private int _pomodoroBreakMinutes = 5;
    public int PomodoroBreakMinutes { get => _pomodoroBreakMinutes; set => Set(ref _pomodoroBreakMinutes, Math.Clamp(value, 1, 60)); }

    private string _widgetFont = "";
    public string WidgetFont { get => _widgetFont; set => Set(ref _widgetFont, value ?? ""); }

    private WidgetShape _widgetShape = WidgetShape.Theme;
    public WidgetShape WidgetShape { get => _widgetShape; set => Set(ref _widgetShape, value); }

    private bool _widgetAutoContrast = true;
    public bool WidgetAutoContrast { get => _widgetAutoContrast; set => Set(ref _widgetAutoContrast, value); }

    private bool _lockWidgets;
    public bool LockWidgets { get => _lockWidgets; set => Set(ref _lockWidgets, value); }

    private bool _secondBar;
    public bool SecondBar { get => _secondBar; set => Set(ref _secondBar, value); }

    private AppBarEdge _secondBarEdge = AppBarEdge.Top;
    public AppBarEdge SecondBarEdge { get => _secondBarEdge; set => Set(ref _secondBarEdge, value); }

    private List<DockItem> _dockItems = [DockItem.Tabs, DockItem.Spacer, DockItem.Media, DockItem.Tray, DockItem.Language, DockItem.Clock];
    public List<DockItem> DockItems { get => _dockItems; set => Set(ref _dockItems, CleanDockItems(value)); }

    private string _dockTheme = "";
    public string DockTheme { get => _dockTheme; set => Set(ref _dockTheme, value ?? ""); }

    private DockWidth _dockWidth = DockWidth.Full;
    public DockWidth DockWidth { get => _dockWidth; set => Set(ref _dockWidth, value); }

    private DockAlign _dockAlign = DockAlign.Center;
    public DockAlign DockAlign { get => _dockAlign; set => Set(ref _dockAlign, value); }

    private int _dockSize = 40;
    public int DockSize { get => _dockSize; set => Set(ref _dockSize, Math.Clamp(value, 24, 96)); }

    private int _dockGap;
    public int DockGap { get => _dockGap; set => Set(ref _dockGap, Math.Clamp(value, 0, 40)); }

    private int _dockRadius = -1;
    public int DockRadius { get => _dockRadius; set => Set(ref _dockRadius, Math.Clamp(value, -1, 48)); }

    private int _dockOpacity = 100;
    public int DockOpacity { get => _dockOpacity; set => Set(ref _dockOpacity, Math.Clamp(value, 0, 100)); }

    private string _dockColor = "";
    public string DockColor { get => _dockColor; set => Set(ref _dockColor, (value ?? "").Trim()); }

    private bool _dockReserve = true;
    public bool DockReserve { get => _dockReserve; set => Set(ref _dockReserve, value); }

    private bool _dockAutoHide;
    public bool DockAutoHide { get => _dockAutoHide; set => Set(ref _dockAutoHide, value); }

    internal static List<DockItem> CleanDockItems(IEnumerable<DockItem>? items)
    {
        var clean = new List<DockItem>();
        foreach (DockItem item in items ?? [])
        {
            if (Enum.IsDefined(item) && (item is DockItem.Separator or DockItem.Spacer || !clean.Contains(item)))
            {
                clean.Add(item);
            }
        }

        return clean;
    }

    private bool _showWindowTabs;
    public bool ShowWindowTabs { get => _showWindowTabs; set => Set(ref _showWindowTabs, value); }


    private bool _showMedia = true;
    public bool ShowMedia { get => _showMedia; set => Set(ref _showMedia, value); }

    private bool _showSearch = true;
    public bool ShowSearch { get => _showSearch; set => Set(ref _showSearch, value); }

    private SearchIcon _searchIcon = SearchIcon.Magnifier;
    public SearchIcon SearchIcon { get => _searchIcon; set => Set(ref _searchIcon, value); }

    private SearchAction _searchAction = SearchAction.DesktopPlusSearch;
    public SearchAction SearchAction { get => _searchAction; set => Set(ref _searchAction, value); }

    private bool _showTaskView = true;
    public bool ShowTaskView { get => _showTaskView; set => Set(ref _showTaskView, value); }

    private bool _showWidgets;
    public bool ShowWidgets { get => _showWidgets; set => Set(ref _showWidgets, value); }

    private bool _showCopilot;
    public bool ShowCopilot { get => _showCopilot; set => Set(ref _showCopilot, value); }

    private bool _showTray = true;
    public bool ShowTray { get => _showTray; set => Set(ref _showTray, value); }

    public ObservableCollection<string> PinnedTrayIcons { get; set; } = new();

    private bool _systemIconsOpenQuickSettings = true;
    public bool SystemIconsOpenQuickSettings { get => _systemIconsOpenQuickSettings; set => Set(ref _systemIconsOpenQuickSettings, value); }

    private bool _showLanguage = true;
    public bool ShowLanguage { get => _showLanguage; set => Set(ref _showLanguage, value); }

    private bool _showClock = true;
    public bool ShowClock { get => _showClock; set => Set(ref _showClock, value); }

    private bool _showDate = true;
    public bool ShowDate { get => _showDate; set => Set(ref _showDate, value); }

    private bool _showSeconds;
    public bool ShowSeconds { get => _showSeconds; set => Set(ref _showSeconds, value); }

    private bool _showDesktopButton = true;
    public bool ShowDesktopButton { get => _showDesktopButton; set => Set(ref _showDesktopButton, value); }

    private List<AppRule> _appRules = new();
    public List<AppRule> AppRules { get => _appRules; set => Set(ref _appRules, value ?? new()); }

    private bool _scrollLevels = true;
    public bool ScrollLevels { get => _scrollLevels; set => Set(ref _scrollLevels, value); }

    private bool _peekDesktop;
    public bool PeekDesktop { get => _peekDesktop; set => Set(ref _peekDesktop, value); }

    public ObservableCollection<string> LauncherPinned { get; set; } = new();

    private bool _runAtStartup;
    public bool RunAtStartup { get => _runAtStartup; set => Set(ref _runAtStartup, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static void Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                string json = File.ReadAllText(AppPaths.SettingsFile);
                Instance = Parse(json) ?? new Settings();
                Instance._theme = Instance.Theme switch
                {
                    "Dock" => "MacDock",
                    "Lenso Glass" => "Liquid Glass",
                    _ => Instance.Theme,
                };
            }
        }
        catch (Exception ex)
        {
            Log.Error("settings.json unreadable, using defaults", ex);
            File.Copy(AppPaths.SettingsFile, AppPaths.SettingsFile + ".broken", true);
            Instance = new Settings();
        }

        Instance.Pinned.CollectionChanged += (_, _) => Instance.ScheduleSave();
        Instance.PinnedTrayIcons.CollectionChanged += (_, _) => Instance.ScheduleSave();
        Instance.LauncherPinned.CollectionChanged += (_, _) => Instance.ScheduleSave();
        Instance.QuickLaunch.CollectionChanged += (_, _) => Instance.ScheduleSave();
    }

    public static Settings? Parse(string json) => JsonSerializer.Deserialize<Settings>(json, JsonOptions);

    public void CopyFrom(Settings other)
    {
        foreach (var property in typeof(Settings).GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
        {
            object? value = property.GetValue(other);
            if (property.GetValue(this) is ObservableCollection<string> list && value is IEnumerable<string> items)
            {
                list.Clear();
                foreach (string item in items.ToList())
                {
                    list.Add(item);
                }
            }
            else if (property.CanWrite && property.SetMethod!.IsPublic)
            {
                property.SetValue(this, value);
            }
        }
    }

    public void SaveNow()
    {
        _saveTimer?.Stop();
        try
        {
            string tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
            File.Move(tmp, AppPaths.SettingsFile, true);
        }
        catch (Exception ex)
        {
            Log.Error("Could not save settings", ex);
        }
    }

    private void ScheduleSave()
    {
        if (_saveTimer == null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _saveTimer.Tick += (_, _) => SaveNow();
        }

        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        ScheduleSave();
    }
}
