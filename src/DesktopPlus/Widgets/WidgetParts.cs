using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPlus.Config;

namespace DesktopPlus.Widgets;

internal abstract class TickingWidget : ContentControl
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly bool _pausable;

    protected TickingWidget(TimeSpan every, bool pausable = true)
    {
        _pausable = pausable;
        _timer.Interval = every;
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) =>
        {
            Performance.Changed += Sync;
            Sync();
        };
        Unloaded += (_, _) =>
        {
            Performance.Changed -= Sync;
            _timer.Stop();
        };
    }

    protected abstract void Tick();

    private void Sync()
    {
        if (_pausable && Performance.Current == PerformanceMode.Extreme)
        {
            _timer.Stop();
            return;
        }

        Tick();
        _timer.Start();
    }
}

internal static class WidgetParts
{
    public static TextBlock Text(double size, bool subtle = false, FontWeight? weight = null)
    {
        var text = new TextBlock { FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        if (subtle)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, "SubtleForeground");
        }

        return text;
    }

    public static Button Button(string text, Action click)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        face.SetValue(Border.PaddingProperty, new Thickness(12, 5, 12, 5));
        face.SetResourceReference(Border.BackgroundProperty, "WidgetTrack");
        face.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var button = new Button
        {
            Content = text,
            FontSize = 13,
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = face },
        };
        button.SetResourceReference(Control.ForegroundProperty, "Foreground");
        button.Click += (_, _) => click();
        return button;
    }

    public static Border Bar(out Border fill, double width)
    {
        fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var track = new Border { Height = 6, Width = width, CornerRadius = new CornerRadius(3), Child = fill, Margin = new Thickness(0, 8, 0, 0) };
        track.SetResourceReference(Border.BackgroundProperty, "WidgetTrack");
        return track;
    }

    /// <summary>A button that is only its content: an icon, a tick circle, a small glyph.</summary>
    public static Button Plain(UIElement content, Action click, string? tip = null)
    {
        // Transparent areas are not clickable in WPF unless something paints them.
        var hit = new FrameworkElementFactory(typeof(Border));
        hit.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        hit.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var button = new Button
        {
            Content = content,
            Cursor = System.Windows.Input.Cursors.Hand,
            Focusable = false,
            ToolTip = tip,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = hit },
        };
        // Without this, text inside takes the system's black button text instead of the widget's color.
        button.SetResourceReference(Control.ForegroundProperty, "Foreground");
        button.Click += (_, _) => click();
        return button;
    }
}
