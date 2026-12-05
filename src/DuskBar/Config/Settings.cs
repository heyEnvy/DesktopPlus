using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;
using ManagedShell.AppBar;

namespace DuskBar.Config;

public enum CombineMode { Always, WhenFull, Never }
public enum TaskAlignment { Center, Left }
public enum MultiMonitorTasks { AllBars, BarWhereWindowIs, PrimaryAndWhereWindowIs }
public enum MiddleClickAction { NewWindow, CloseWindow, Nothing }
public enum StartAction { Launcher, WindowsStart }
public enum BarSize { Small, Default, Large }
public enum MagnifyStrength { Subtle, Medium, Strong }
public enum StartIcon { Windows, WindowsColor, Moon, Dots, Orb }
public enum SearchIcon { Magnifier, Sparkle, SearchBox }
public enum SearchAction { DuskBarSearch, WindowsSearch }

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

    private bool _winKeyOpensStart = true;
    public bool WinKeyOpensStart { get => _winKeyOpensStart; set => Set(ref _winKeyOpensStart, value); }

    private StartIcon _startIcon = StartIcon.Windows;
    public StartIcon StartIcon { get => _startIcon; set => Set(ref _startIcon, value); }

    private bool _showSearch = true;
    public bool ShowSearch { get => _showSearch; set => Set(ref _showSearch, value); }

    private SearchIcon _searchIcon = SearchIcon.Magnifier;
    public SearchIcon SearchIcon { get => _searchIcon; set => Set(ref _searchIcon, value); }

    private SearchAction _searchAction = SearchAction.DuskBarSearch;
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
                Instance = JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppPaths.SettingsFile), JsonOptions) ?? new Settings();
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
