using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Media;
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

    private SettingsWindow()
    {
        Title = "DuskBar settings";
        Width = 920;
        Height = 680;
        MinWidth = 720;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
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
        Page("Taskbar", "");
        Choice<AppBarEdge>("Position on screen", nameof(Settings.Edge));
        Choice<BarSize>("Size", nameof(Settings.Size));
        Choice<TaskAlignment>("Alignment", nameof(Settings.Alignment));
        Toggle("Automatically hide the taskbar", nameof(Settings.AutoHide));
        Toggle("Show taskbar on all displays", nameof(Settings.ShowOnAllMonitors));
        Choice<MultiMonitorTasks>("With several displays, show apps on", nameof(Settings.MultiMonitorTasks));

        Page("Appearance", "");
        ThemeRow();
        Choice<StartIcon>("Start icon", nameof(Settings.StartIcon), preview: true);
        Choice<SearchIcon>("Search button", nameof(Settings.SearchIcon), "A search box shows as a magnifier on a vertical bar.", preview: true);
        Toggle("Magnify icons under the mouse", nameof(Settings.MagnifyOnHover), "The hovered icon grows, its two neighbors a little. Like the macOS Dock.");
        Choice<MagnifyStrength>("Magnify strength", nameof(Settings.MagnifyStrength), "Subtle 20% / 5%, Medium 30% / 8%, Strong 45% / 12%.");

        Page("Start and search", "");
        Toggle("Start button", nameof(Settings.ShowStart));
        Choice<StartAction>("Start opens", nameof(Settings.StartAction));
        Toggle("Windows key opens DuskBar Start", nameof(Settings.WinKeyOpensStart));
        Toggle("Search button", nameof(Settings.ShowSearch));
        Choice<SearchAction>("Search opens", nameof(Settings.SearchAction), "DuskBar search is a floating bar for apps, settings pages and tools.");
        Toggle("Task View", nameof(Settings.ShowTaskView));
        Toggle("Widgets", nameof(Settings.ShowWidgets));
        Toggle("Copilot", nameof(Settings.ShowCopilot));

        Page("Task buttons", "");
        Choice<CombineMode>("Combine buttons and hide labels", nameof(Settings.Combine));
        Toggle("Show labels on uncombined buttons", nameof(Settings.ShowLabels));
        Toggle("Window previews on hover", nameof(Settings.ShowThumbnails));
        Toggle("Progress bars", nameof(Settings.ShowProgress));
        Toggle("Badges", nameof(Settings.ShowBadges), "Unread counts and status icons apps put on their button.");
        Toggle("Flashing", nameof(Settings.ShowFlashing), "Apps that need your attention.");
        Toggle("End task in right-click menu", nameof(Settings.ShowEndTask));
        Choice<MiddleClickAction>("Middle click", nameof(Settings.MiddleClick));
        Toggle("Win+1 to Win+9 open taskbar apps", nameof(Settings.WinNumberHotkeys));

        Page("Taskbar corner", "");
        Toggle("System tray", nameof(Settings.ShowTray));
        Toggle("Wi-Fi, volume and battery open Quick Settings", nameof(Settings.SystemIconsOpenQuickSettings));
        Toggle("Input language", nameof(Settings.ShowLanguage));
        Toggle("Clock", nameof(Settings.ShowClock));
        Toggle("Date", nameof(Settings.ShowDate));
        Toggle("Seconds", nameof(Settings.ShowSeconds));
        Toggle("Show desktop button", nameof(Settings.ShowDesktopButton));
        Toggle("Peek at desktop when hovering it", nameof(Settings.PeekDesktop));

        Page("Tray icons", "", "Icons that always show. The rest go in the overflow menu.");
        TrayIconRows();

        Page("General", "");
        Toggle("Start DuskBar when I sign in", nameof(Settings.RunAtStartup),
            "Starts right at sign-in, before other startup apps, and keeps the Windows taskbar hidden in between.");
        var copy = new Button { Content = "Copy" };
        copy.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        copy.Click += (_, _) => WindowsTaskbarSettings.Read(Safety.TaskbarGuard.OriginalAutoHide()).ApplyTo(Settings.Instance);
        AddLabeled("Copy settings from the Windows taskbar", copy, "Edge, alignment, combining and the other options it shares with DuskBar.");
    }

    private void Page(string title, string glyph, string? description = null)
    {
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
        var card = new Card { Child = row };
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
