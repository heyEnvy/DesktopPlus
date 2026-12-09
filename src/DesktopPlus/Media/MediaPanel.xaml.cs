using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DesktopPlus.Config;

namespace DesktopPlus.Media;

public partial class MediaPanel : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private Lyrics.Result? _lyrics;
    private string _key = "";
    private int _index = -2;
    private bool _sweeping;
    private bool Large => Settings.Instance.LyricsStyle == LyricsStyle.Large;

    public MediaPanel()
    {
        InitializeComponent();
        DataContext = MediaSession.Instance;
        _tick.Tick += (_, _) => ShowSyncedLine();
        Loaded += (_, _) =>
        {
            MediaSession.Instance.PropertyChanged += Changed;
            Settings.Instance.PropertyChanged += Changed;
            Sync();
        };
        Unloaded += (_, _) =>
        {
            MediaSession.Instance.PropertyChanged -= Changed;
            Settings.Instance.PropertyChanged -= Changed;
            _tick.Stop();
        };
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
        if (!on || media.Title.Length == 0)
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
        Prev2Line.Effect = Next2Line.Effect = large ? new BlurEffect { Radius = 2 } : null;
        PrevLine.Effect = NextLine.Effect = PlainText.Effect = LyricsNote.Effect = Shadow();
        CurShadow.Effect = Shadow();
        Color glow = TryFindResource("AccentBrush") is SolidColorBrush { Color: var accent } ? accent : Colors.White;
        CurLine.Effect = large ? new DropShadowEffect { Color = glow, BlurRadius = 20, ShadowDepth = 0, Opacity = 0.8 } : null;
        if (!large)
        {
            CurLine.ClearValue(TextBlock.ForegroundProperty);
            _sweeping = false;
        }

        _index = -2; // redraw the current line in the new style on the next tick
    }

    // A slight shadow keeps the words readable over a bright wallpaper without looking heavy.
    private static DropShadowEffect Shadow() => new() { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 1, Opacity = 0.35 };

    private void ShowSyncedLine()
    {
        if (_lyrics is not { Synced: { Count: > 0 } lines })
        {
            return;
        }

        TimeSpan now = MediaSession.Instance.Position();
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
            // Every line starts one slot lower and glides up, so the next lyric slides into place instead of the text swapping.
            SyncedLines.UpdateLayout();
            double slot = (CurLine.ActualHeight + NextLine.ActualHeight) / 2 + CurLine.Margin.Top + 2;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            SlideShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(slot, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });
            CurLine.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(520)));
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
    private void Sweep(double from, double seconds)
    {
        Color text = TryFindResource("Foreground") is SolidColorBrush { Color: var c } ? c : Colors.White;
        Color dim = Color.FromArgb(0x70, text.R, text.G, text.B);
        var sung = new GradientStop(text, from);
        var edge = new GradientStop(dim, from);
        CurLine.Foreground = new LinearGradientBrush(new GradientStopCollection { new GradientStop(text, 0), sung, edge, new GradientStop(dim, 1) }, new Point(0, 0), new Point(1, 0));
        if (seconds > 0)
        {
            var move = new DoubleAnimation(from, 1, TimeSpan.FromSeconds(seconds));
            sung.BeginAnimation(GradientStop.OffsetProperty, move);
            edge.BeginAnimation(GradientStop.OffsetProperty, move);
        }
    }
}
