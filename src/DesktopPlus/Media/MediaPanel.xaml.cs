using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DesktopPlus.Config;
using DesktopPlus.Widgets;

namespace DesktopPlus.Media;

public partial class MediaPanel : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _contrast = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Lyrics.Result? _lyrics;
    private string _key = "";
    private int _index = -2;
    private bool _sweeping;
    private bool _menuAdded;
    private bool Large => Settings.Instance.LyricsStyle == LyricsStyle.Large;

    public MediaPanel()
    {
        InitializeComponent();
        DataContext = MediaSession.Instance;
        _tick.Tick += (_, _) => ShowSyncedLine();
        _contrast.Tick += (_, _) =>
        {
            _contrast.Stop();
            ReadLyricsContrast();
        };
        LyricsBox.SizeChanged += (_, _) => RequestLyricsContrast();
        // Pin the glow copy to the content's layout box; the default is its drawn bounds, which move as the lines slide.
        LyricsContent.SizeChanged += (_, e) => GlowBrush.Viewbox = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height);
        LyricsBox.IsVisibleChanged += (_, _) => RequestLyricsContrast();
        Loaded += (_, _) =>
        {
            MediaSession.Instance.PropertyChanged += Changed;
            Settings.Instance.PropertyChanged += Changed;
            Performance.Changed += Sync;
            if (Window.GetWindow(this) is DesktopWidget widget)
            {
                widget.Recolored += RequestLyricsContrast;
                AddMenu(widget);
            }

            Sync();
        };
        Unloaded += (_, _) =>
        {
            if (Window.GetWindow(this) is DesktopWidget widget)
            {
                widget.Recolored -= RequestLyricsContrast;
            }

            _contrast.Stop();
            Performance.Changed -= Sync;
            MediaSession.Instance.PropertyChanged -= Changed;
            Settings.Instance.PropertyChanged -= Changed;
            _tick.Stop();
        };
    }

    // The widget's right-click menu switches the visualizer and lyrics look without opening Settings.
    private void AddMenu(DesktopWidget widget)
    {
        if (_menuAdded || widget.ContextMenu is not { } menu)
        {
            return;
        }

        _menuAdded = true;
        var visualizer = new MenuItem { Header = "Visualizer", IsCheckable = true };
        visualizer.Click += (_, _) => Settings.Instance.MediaVisualizer = visualizer.IsChecked;
        MenuItem look = Choices("Visualizer look", () => Settings.Instance.VisualizerStyle, v => Settings.Instance.VisualizerStyle = v);
        menu.Opened += (_, _) =>
        {
            visualizer.IsChecked = Settings.Instance.MediaVisualizer;
            look.IsEnabled = visualizer.IsChecked;
        };
        menu.Items.Insert(0, visualizer);
        menu.Items.Insert(1, look);
        menu.Items.Insert(2, Choices("Lyrics style", () => Settings.Instance.LyricsStyle, v => Settings.Instance.LyricsStyle = v));
        menu.Items.Insert(3, new Separator());
    }

    private static MenuItem Choices<T>(string header, Func<T> get, Action<T> set) where T : struct, Enum
    {
        var parent = new MenuItem { Header = header };
        foreach (T value in Enum.GetValues<T>())
        {
            var item = new MenuItem { Header = value.ToString(), Tag = value };
            item.Click += (_, _) => set(value);
            parent.Items.Add(item);
        }

        parent.SubmenuOpened += (_, _) =>
        {
            foreach (MenuItem item in parent.Items)
            {
                item.IsChecked = item.Tag.Equals(get());
            }
        };
        return parent;
    }

    private void RequestLyricsContrast()
    {
        _contrast.Stop();
        _contrast.Start();
    }

    // The lyrics sit lower than the cover and title, so they get their own text color from the wallpaper right behind them.
    private void ReadLyricsContrast()
    {
        if (Window.GetWindow(this) is not DesktopWidget widget || widget.PickText(LyricsBox) is not { } color)
        {
            LyricsBox.ClearValue(TextElement.ForegroundProperty);
            LyricsBox.Resources.Remove("Foreground");
            LyricsBox.Resources.Remove("SubtleForeground");
            return;
        }

        var text = new SolidColorBrush(color);
        LyricsBox.Resources["Foreground"] = text;
        LyricsBox.Resources["SubtleForeground"] = new SolidColorBrush(Color.FromArgb(0xC0, color.R, color.G, color.B));
        TextElement.SetForeground(LyricsBox, text);
        _index = -2; // repaint the current line in the new color
    }

    private void Previous_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.Previous();

    private void PlayPause_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.PlayPause();

    private void Next_Click(object sender, RoutedEventArgs e) => MediaSession.Instance.Next();

    private void Lyrics_Click(object sender, RoutedEventArgs e) => Settings.Instance.ShowLyrics = !Settings.Instance.ShowLyrics;

    private void Source_Click(object sender, RoutedEventArgs e)
    {
        string chosen = Settings.Instance.MediaSource;
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender };
        void Add(string header, string id)
        {
            var item = new MenuItem { Header = header, IsChecked = string.Equals(chosen, id, StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) => Settings.Instance.MediaSource = id;
            menu.Items.Add(item);
        }

        Add("Automatic", "");
        var live = MediaSession.Instance.Sources();
        foreach (string id in live)
        {
            Add(MediaSession.Friendly(id), id);
        }

        if (chosen.Length > 0 && !live.Any(i => string.Equals(i, chosen, StringComparison.OrdinalIgnoreCase)))
        {
            Add(MediaSession.Friendly(chosen) + " (not playing)", chosen);
        }

        menu.IsOpen = true;
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Sync);

    private void Sync()
    {
        MediaSession media = MediaSession.Instance;
        bool on = Settings.Instance.ShowLyrics && media.CanShowLyrics;
        LyricsButton.Visibility = media.CanShowLyrics ? Visibility.Visible : Visibility.Collapsed;
        LyricsIcon.Opacity = on ? 1 : 0.55;
        LyricsBox.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        bool bars = Settings.Instance.MediaVisualizer && media.HasSession && media.IsPlaying;
        Bars.Visibility = bars ? Visibility.Visible : Visibility.Collapsed;
        Bars.Active = bars;
        ApplyStyle();
        if (!on || media.Title.Length == 0 || Performance.Current == PerformanceMode.Extreme)
        {
            _tick.Stop();
            return;
        }

        string key = $"{media.Artist}\n{media.Title}";
        if (key == _key)
        {
            return;
        }

        _key = key;
        _lyrics = null;
        _tick.Stop();
        Note("Looking for lyrics…");
        _ = Load(key, media.Artist, media.Title, media.Seconds);
    }

    private async Task Load(string key, string artist, string title, double seconds)
    {
        Lyrics.Result? result = await Lyrics.Find(artist, title, seconds);
        if (key != _key)
        {
            return; // the song changed while we were looking
        }

        _lyrics = result;
        if (result == null)
        {
            Note("No lyrics found for this song.");
        }
        else if (result.Synced.Count > 0)
        {
            LyricsNote.Visibility = Visibility.Collapsed;
            PlainScroll.Visibility = Visibility.Collapsed;
            SyncedLines.Visibility = Visibility.Visible;
            ShowSyncedLine();
            _tick.Start();
        }
        else
        {
            LyricsNote.Visibility = Visibility.Collapsed;
            SyncedLines.Visibility = Visibility.Collapsed;
            PlainText.Text = result.Plain;
            PlainScroll.ScrollToTop();
            PlainScroll.Visibility = Visibility.Visible;
        }
    }

    private void Note(string text)
    {
        SyncedLines.Visibility = Visibility.Collapsed;
        PlainScroll.Visibility = Visibility.Collapsed;
        LyricsNote.Text = text;
        LyricsNote.Visibility = Visibility.Visible;
    }

    // Large lyrics: a wider panel, a bigger glowing current line that fills in as it is sung, and the lines around it fading out.
    private void ApplyStyle()
    {
        bool large = Large;
        Root.Width = large ? 440 : 300;
        Prev2Line.Visibility = Next2Line.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
        PrevLine.FontSize = NextLine.FontSize = large ? 17 : 12;
        Prev2Line.FontSize = Next2Line.FontSize = large ? 14 : 12;
        CurLine.FontSize = large ? 27 : 15;
        CurLine.Margin = new Thickness(0, large ? 10 : 4, 0, large ? 10 : 4);
        PlainText.FontSize = large ? 17 : 13;
        PlainText.LineHeight = large ? 27 : 20;
        PlainScroll.MaxHeight = large ? 300 : 150;
        if (!large)
        {
            CurLine.ClearValue(TextBlock.ForegroundProperty);
            _sweeping = false;
        }

        _index = -2; // redraw the current line in the new style on the next tick
    }

    private static void Grow(TextBlock line, double from, Duration length, IEasingFunction ease)
    {
        line.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(from, from);
        line.RenderTransform = scale;
        var animation = new DoubleAnimation(from, 1, length) { EasingFunction = ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void ShowSyncedLine()
    {
        if (_lyrics is not { Synced: { Count: > 0 } lines })
        {
            return;
        }

        // Start the slide a little early so it lands as the line is sung.
        TimeSpan now = MediaSession.Instance.Position() + TimeSpan.FromMilliseconds(150);
        int index = -1;
        while (index + 1 < lines.Count && lines[index + 1].Time <= now)
        {
            index++;
        }

        string Line(int i) => i >= 0 && i < lines.Count ? lines[i].Text : "";
        Prev2Line.Text = Line(index - 2);
        PrevLine.Text = Line(index - 1);
        CurLine.Text = index >= 0 ? lines[index].Text : "♪";
        NextLine.Text = Line(index + 1);
        Next2Line.Text = Line(index + 2);
        bool changed = index != _index, slide = changed && _index != -2; // -2 means a redraw, not a new line
        _index = index;
        if (slide && SyncedLines.IsLoaded)
        {
            // Every line starts one slot lower and glides up. The line coming in grows from the size it had as the next line,
            // and the line leaving shrinks to the size of a previous line, so nothing jumps in size at the start.
            SyncedLines.UpdateLayout();
            double slot = (CurLine.ActualHeight + NextLine.ActualHeight) / 2 + CurLine.Margin.Top + 2;
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            Duration glide = TimeSpan.FromMilliseconds(320);
            SlideShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slot, 0, glide) { EasingFunction = ease });
            Grow(CurLine, NextLine.FontSize / CurLine.FontSize, glide, ease);
            Grow(PrevLine, CurLine.FontSize / PrevLine.FontSize, glide, ease);
            CurLine.BeginAnimation(OpacityProperty, new DoubleAnimation(0.5, 1, glide) { EasingFunction = ease });
            PrevLine.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.5, glide) { EasingFunction = ease });
            NextLine.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.5, glide) { EasingFunction = ease });
            _sweeping = false;
        }

        if (!Large)
        {
            return;
        }

        double length = index >= 0 && index + 1 < lines.Count ? (lines[index + 1].Time - lines[index].Time).TotalSeconds : 0;
        double done = index >= 0 && length > 0 ? Math.Clamp((now - lines[index].Time).TotalSeconds / length, 0, 1) : 1;
        bool playing = MediaSession.Instance.IsPlaying;
        if (!playing || length <= 0)
        {
            Sweep(done, 0); // paused or the last line: hold where it is
            _sweeping = false;
        }
        else if (!_sweeping)
        {
            Sweep(done, length * (1 - done));
            _sweeping = true;
        }
    }

    // Paints the current line with the sung part bright and the rest dim, and moves the edge across over the time left.
    // A line that wraps onto a second row is filled row by row, in order, as if it was sung from the first word to the last.
    private void Sweep(double from, double seconds)
    {
        Color text = LyricsBox.TryFindResource("Foreground") is SolidColorBrush { Color: var c } ? c : Colors.White;
        Color dim = Color.FromArgb(0x70, text.R, text.G, text.B);
        SyncedLines.UpdateLayout();
        List<(double Left, double Right, double Top, double Bottom, int Chars)> rows = Rows();
        if (rows.Count <= 1 || CurLine.ActualWidth <= 0)
        {
            var one = new GradientStop(text, from);
            var oneEdge = new GradientStop(dim, from);
            CurLine.Foreground = new LinearGradientBrush(new GradientStopCollection { new GradientStop(text, 0), one, oneEdge, new GradientStop(dim, 1) }, new Point(0, 0), new Point(1, 0));
            if (seconds > 0)
            {
                var move = new DoubleAnimation(from, 1, TimeSpan.FromSeconds(seconds));
                one.BeginAnimation(GradientStop.OffsetProperty, move);
                oneEdge.BeginAnimation(GradientStop.OffsetProperty, move);
            }

            return;
        }

        // Each row gets its own band of the brush. Rows share the time by how many characters they hold.
        double width = CurLine.ActualWidth, height = CurLine.ActualHeight, total = rows.Sum(r => r.Chars), before = 0;
        double perUnit = from < 1 ? seconds / (1 - from) : 0; // seconds for the whole line's worth of progress
        var group = new DrawingGroup();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            double start = before / total, end = (before + row.Chars) / total;
            before += row.Chars;
            double top = i == 0 ? 0 : (rows[i - 1].Bottom + row.Top) / 2, bottom = i == rows.Count - 1 ? height : (row.Bottom + rows[i + 1].Top) / 2;
            double left = row.Left / width, right = row.Right / width;
            double progress = Math.Clamp((from - start) / (end - start), 0, 1);
            var sung = new GradientStop(text, left + progress * (right - left));
            var edge = new GradientStop(dim, sung.Offset);
            var brush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(text, 0), sung, edge, new GradientStop(dim, 1) }, new Point(0, 0), new Point(1, 0));
            group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(0, top, width, Math.Max(1, bottom - top)))));
            if (progress < 1 && perUnit > 0)
            {
                var move = new DoubleAnimation(sung.Offset, right, TimeSpan.FromSeconds(perUnit * (end - Math.Max(from, start))))
                {
                    BeginTime = TimeSpan.FromSeconds(perUnit * Math.Max(0, start - from)),
                };
                sung.BeginAnimation(GradientStop.OffsetProperty, move);
                edge.BeginAnimation(GradientStop.OffsetProperty, move);
            }
        }

        var bounds = new Rect(0, 0, width, height);
        CurLine.Foreground = new DrawingBrush(group) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds, ViewportUnits = BrushMappingMode.Absolute, Viewport = bounds };
    }

    // Where each wrapped row of the current line sits, found by asking the text layout for every character's position.
    private List<(double Left, double Right, double Top, double Bottom, int Chars)> Rows()
    {
        var rows = new List<(double Left, double Right, double Top, double Bottom, int Chars)>();
        TextPointer start = CurLine.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        for (int i = 0; i < CurLine.Text.Length; i++)
        {
            TextPointer at = start.GetPositionAtOffset(i, LogicalDirection.Forward);
            if (at == null)
            {
                break;
            }

            Rect r = at.GetCharacterRect(LogicalDirection.Forward);
            if (r.IsEmpty || r.Width <= 0 && char.IsWhiteSpace(CurLine.Text[i]) && rows.Count > 0 && Math.Abs(r.Top - rows[^1].Top) > 2)
            {
                continue;
            }

            if (rows.Count > 0 && Math.Abs(r.Top - rows[^1].Top) <= 2)
            {
                var last = rows[^1];
                rows[^1] = (Math.Min(last.Left, r.Left), Math.Max(last.Right, r.Right), last.Top, Math.Max(last.Bottom, r.Bottom), last.Chars + 1);
            }
            else
            {
                rows.Add((r.Left, r.Right, r.Top, r.Bottom, 1));
            }
        }

        return rows;
    }
}
