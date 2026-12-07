using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopPlus.Config;
using DesktopPlus.Themes;

namespace DesktopPlus.Bar;

public sealed partial class SettingsWindow
{
    private void ThemeEditorRows()
    {
        string current = Settings.Instance.Theme;
        var opened = ThemeEditor.Open(current);
        string baseName = opened?.Base ?? ThemeManager.BuiltIn;
        var values = opened?.Values ?? new Dictionary<string, object>();
        bool previewing = false;

        var name = new TextBox { Width = 200, Height = 28, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1) };
        name.Text = opened != null && !ThemeManager.ShippedNames.Contains(current) ? current : "My theme";
        AutomationProperties.SetName(name, "Theme name");

        var start = new ComboBox { Width = 200, ItemsSource = ThemeEditor.Bases.ToList(), SelectedItem = baseName };
        start.SetResourceReference(StyleProperty, "ComboStyle");
        AutomationProperties.SetName(start, "Start from");
        AddLabeled("Start from", start, "The theme your changes build on. Changes show on the taskbar right away.");

        var fields = new StackPanel();
        _rows.Children.Add(fields);

        void Begin()
        {
            if (previewing)
            {
                return;
            }

            previewing = true;
            ThemeEditor.Start(baseName);
            foreach (ThemeField field in ThemeEditor.Fields.Where(f => values.ContainsKey(f.Key)))
            {
                ThemeEditor.Preview(field, values[field.Key]);
            }
        }

        void Change(ThemeField field, object value)
        {
            Begin();
            values[field.Key] = value;
            ThemeEditor.Preview(field, value);
        }

        void Build()
        {
            fields.Children.Clear();
            foreach (ThemeField field in ThemeEditor.Fields)
            {
                object? now = values.TryGetValue(field.Key, out object? set) ? set : ThemeEditor.Read(field.Key);
                FrameworkElement control = field.Kind switch
                {
                    ThemeValue.Brush or ThemeValue.Color => ColorBox(field.Label, now as Color? ?? Colors.Transparent, c => Change(field, c)),
                    ThemeValue.Material => MaterialBox(field.Label, now as string ?? "Solid", m => Change(field, m)),
                    _ => SliderBox(field.Label, now as double? ?? 0, field.Max, v => Change(field, v)),
                };
                Card card = AddLabeled(field.Label, control);
                _rows.Children.Remove(card);
                fields.Children.Add(card);
            }
        }

        start.SelectionChanged += (_, _) =>
        {
            if (start.SelectedItem is string chosen && chosen != baseName)
            {
                baseName = chosen;
                values.Clear();
                previewing = false;
                Begin();
                Build();
            }
        };

        var save = new Button { Content = "Save and use", Margin = new Thickness(8, 0, 0, 0) };
        save.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        save.Click += (_, _) =>
        {
            try
            {
                string saved = ThemeEditor.Save(name.Text, baseName, values);
                previewing = false;
                if (Settings.Instance.Theme == saved)
                {
                    ThemeEditor.Revert();
                }
                else
                {
                    Settings.Instance.Theme = saved;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, ex.Message, "Desktop+", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        var undo = new Button { Content = "Undo changes", Margin = new Thickness(8, 0, 0, 0) };
        undo.SetResourceReference(StyleProperty, "SettingsButtonStyle");
        undo.Click += (_, _) =>
        {
            values = ThemeEditor.Open(Settings.Instance.Theme)?.Values ?? new Dictionary<string, object>();
            previewing = false;
            ThemeEditor.Revert();
            Build();
        };
        AddLabeled("Save as", new StackPanel { Orientation = Orientation.Horizontal, Children = { name, save, undo } },
            "Saved themes show up in the theme list and in Settings → Widgets. Closing Settings without saving puts your theme back.");

        Build();
        Closed += (_, _) =>
        {
            if (previewing)
            {
                ThemeEditor.Revert();
            }
        };
    }

    private static FrameworkElement ColorBox(string name, Color color, Action<Color> changed)
    {
        var swatch = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)), Background = new SolidColorBrush(color) };
        var text = new TextBox { Width = 110, Height = 28, Margin = new Thickness(8, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(1), Text = color.ToString() };
        AutomationProperties.SetName(text, name);
        text.ToolTip = "#AARRGGBB: AA is opacity, 00 see-through to FF solid";
        text.TextChanged += (_, _) =>
        {
            if (ColorConverter.ConvertFromString(text.Text.Trim()) is Color parsed)
            {
                swatch.Background = new SolidColorBrush(parsed);
                changed(parsed);
            }
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, text } };
    }

    private static FrameworkElement SliderBox(string name, double value, double max, Action<double> changed)
    {
        var label = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = $"{value:0}" };
        var slider = new Slider { Width = 170, Minimum = 0, Maximum = max, Value = Math.Clamp(value, 0, max), IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) =>
        {
            label.Text = $"{e.NewValue:0}";
            changed(e.NewValue);
        };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, label } };
    }

    private FrameworkElement MaterialBox(string name, string value, Action<string> changed)
    {
        var combo = new ComboBox { Width = 200, ItemsSource = new[] { "Solid", "Glass", "Wallpaper" }, SelectedItem = value };
        combo.SetResourceReference(StyleProperty, "ComboStyle");
        AutomationProperties.SetName(combo, name);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string material)
            {
                changed(material);
            }
        };
        return combo;
    }
}
