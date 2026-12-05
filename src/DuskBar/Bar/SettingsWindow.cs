using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DuskBar.Config;
using DuskBar.Themes;
using ManagedShell.AppBar;
using ShellNotifyIcon = ManagedShell.WindowsTray.NotifyIcon;

namespace DuskBar.Bar;

/// <summary>
/// DuskBar settings. Built from a list of rows bound straight to <see cref="Settings"/>, so a new
/// option is one line here and applies live.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private static SettingsWindow? _open;
    private readonly StackPanel _rows = new() { Margin = new Thickness(24, 16, 24, 24) };

    private SettingsWindow()
    {
        Title = "DuskBar settings";
        Width = 560;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "PopupBackground");
        SetResourceReference(ForegroundProperty, "Foreground");
        SetResourceReference(FontFamilyProperty, "BarFont");
        Content = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Closed += (_, _) => _open = null;
        SourceInitialized += (_, _) => Dwm.DarkTitleBar(this);
        Build();
    }

    public static void Open()
    {
        _open ??= new SettingsWindow();
        _open.Show();
        _open.Activate();
    }

    private void Build()
    {
        Section("Taskbar");
        Choice<AppBarEdge>("Position on screen", nameof(Settings.Edge));
        Choice<BarSize>("Size", nameof(Settings.Size));
        Choice<TaskAlignment>("Alignment", nameof(Settings.Alignment));
        Toggle("Automatically hide the taskbar", nameof(Settings.AutoHide));
        Toggle("Show taskbar on all displays", nameof(Settings.ShowOnAllMonitors));
        Choice<MultiMonitorTasks>("With several displays, show apps on", nameof(Settings.MultiMonitorTasks));
        ThemeRow();

        Section("Start and shell buttons");
        Toggle("Start button", nameof(Settings.ShowStart));
        Choice<StartAction>("Start opens", nameof(Settings.StartAction));
        Toggle("Windows key opens DuskBar Start", nameof(Settings.WinKeyOpensStart));
        Toggle("Search", nameof(Settings.ShowSearch));
        Toggle("Task View", nameof(Settings.ShowTaskView));
        Toggle("Widgets", nameof(Settings.ShowWidgets));
        Toggle("Copilot", nameof(Settings.ShowCopilot));

        Section("Task buttons");
        Toggle("Magnify icons under the mouse (like the macOS Dock)", nameof(Settings.MagnifyOnHover));
        Choice<MagnifyStrength>("Magnify strength", nameof(Settings.MagnifyStrength));
        Choice<CombineMode>("Combine buttons and hide labels", nameof(Settings.Combine));
        Toggle("Show labels on uncombined buttons", nameof(Settings.ShowLabels));
        Toggle("Window previews on hover", nameof(Settings.ShowThumbnails));
        Toggle("Progress bars", nameof(Settings.ShowProgress));
        Toggle("Badges (unread counts)", nameof(Settings.ShowBadges));
        Toggle("Flashing (apps needing attention)", nameof(Settings.ShowFlashing));
        Toggle("End task in right-click menu", nameof(Settings.ShowEndTask));
        Choice<MiddleClickAction>("Middle click", nameof(Settings.MiddleClick));
        Toggle("Win+1 to Win+9 open taskbar apps", nameof(Settings.WinNumberHotkeys));

        Section("Taskbar corner");
        Toggle("System tray", nameof(Settings.ShowTray));
        Toggle("Wi-Fi, volume and battery open Quick Settings", nameof(Settings.SystemIconsOpenQuickSettings));
        Toggle("Input language", nameof(Settings.ShowLanguage));
        Toggle("Clock", nameof(Settings.ShowClock));
        Toggle("Date", nameof(Settings.ShowDate));
        Toggle("Seconds", nameof(Settings.ShowSeconds));
        Toggle("Show desktop button", nameof(Settings.ShowDesktopButton));
        Toggle("Peek at desktop when hovering it", nameof(Settings.PeekDesktop));

        Section("Tray icons always shown");
        TrayIconRows();

        Section("General");
        Toggle("Start DuskBar when I sign in", nameof(Settings.RunAtStartup));
        var copy = new Button { Content = "Copy settings from the Windows taskbar", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        copy.Click += (_, _) => WindowsTaskbarSettings.Read(Safety.TaskbarGuard.OriginalAutoHide()).ApplyTo(Settings.Instance);
        _rows.Children.Add(copy);
    }

    private void Section(string title) =>
        _rows.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 20, 0, 8) });

    private void Toggle(string label, string property)
    {
        var box = new CheckBox { Content = label, Margin = new Thickness(0, 5, 0, 5), VerticalContentAlignment = VerticalAlignment.Center };
        box.SetResourceReference(ForegroundProperty, "Foreground");
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(property) { Source = Settings.Instance });
        _rows.Children.Add(box);
    }

    private void Choice<TEnum>(string label, string property) where TEnum : struct, Enum
    {
        var combo = new ComboBox
        {
            Width = 220,
            ItemsSource = Enum.GetValues<TEnum>(),
            ItemTemplate = new DataTemplate { VisualTree = EnumText() },
        };
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(property) { Source = Settings.Instance });
        AddLabeled(label, combo);
    }

    private void ThemeRow()
    {
        var combo = new ComboBox { Width = 160, ItemsSource = ThemeManager.Available() };
        combo.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(nameof(Settings.Theme)) { Source = Settings.Instance });
        combo.DropDownOpened += (_, _) => combo.ItemsSource = ThemeManager.Available();
        var folder = new Button { Content = "Themes folder", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
        folder.Click += (_, _) => Tasks.Apps.Launch(AppPaths.UserThemesDir);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(combo);
        row.Children.Add(folder);
        AddLabeled("Theme", row);
    }

    private void TrayIconRows()
    {
        var area = App.Shell.NotificationArea;
        var pinned = Settings.Instance.PinnedTrayIcons;
        foreach (ShellNotifyIcon icon in area.TrayIcons.Where(i => !string.IsNullOrEmpty(i.Title)).OrderBy(i => i.Title))
        {
            string id = icon.Identifier;
            var box = new CheckBox { Margin = new Thickness(0, 4, 0, 4), IsChecked = pinned.Contains(id) };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Image { Source = icon.Icon, Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) });
            content.Children.Add(new TextBlock { Text = FirstLine(icon.Title), Foreground = Foreground });
            box.Content = content;
            box.Checked += (_, _) => { if (!pinned.Contains(id)) pinned.Add(id); };
            box.Unchecked += (_, _) => pinned.Remove(id);
            _rows.Children.Add(box);
        }
    }

    private void AddLabeled(string label, FrameworkElement control)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5), LastChildFill = false };
        var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(control, Dock.Right);
        row.Children.Add(control);
        row.Children.Add(text);
        _rows.Children.Add(row);
    }

    private static FrameworkElementFactory EnumText()
    {
        var factory = new FrameworkElementFactory(typeof(TextBlock));
        factory.SetBinding(TextBlock.TextProperty, new Binding { Converter = new FuncConverter(v => Words(v?.ToString() ?? "")) });
        factory.SetValue(TextBlock.ForegroundProperty, Brushes.Black);
        return factory;
    }

    // "BarWhereWindowIs" → "Bar where window is"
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
