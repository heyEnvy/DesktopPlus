using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace DesktopPlus.Media;

public sealed class MediaSession : INotifyPropertyChanged
{
    public static MediaSession Instance { get; } = new();

    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private SessionManager? _manager;
    private Session? _session;
    private bool _starting;
    private int _refreshVersion;

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _hasSession, _isPlaying;
    private string _title = "", _artist = "";
    private ImageSource? _art;
    public bool HasSession => _hasSession;
    public bool IsPlaying => _isPlaying;
    public string Title => _title;
    public string Artist => _artist;
    public ImageSource? Art => _art;
    public bool CanShowLyrics { get; private set; }
    public double Seconds { get; private set; }
    public string PlayGlyph => IsPlaying ? "" : "";

    public async void Start()
    {
        if (_manager != null || _starting)
        {
            return;
        }

        _starting = true;
        try
        {
            _manager = await SessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui.BeginInvoke(Reattach);
            _manager.SessionsChanged += (_, _) => _ui.BeginInvoke(Reattach);
            Config.Settings.Instance.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Config.Settings.MediaSource))
                {
                    _ui.BeginInvoke(Reattach);
                }
            };
            Reattach();
        }
        catch (Exception ex)
        {
            Log.Error("Media sessions unavailable", ex);
        }
        finally
        {
            _starting = false;
        }
    }

    // Lyrics only for apps that are music players; a browser tab or video player isn't asked for lyrics.
    private static readonly string[] MusicPlayers =
        ["spotify", "applemusic", "itunes", "tidal", "deezer", "amazonmusic", "musicbee", "foobar", "aimp", "winamp", "zunemusic", "media.player", "youtubemusic", "pulsar", "strawberry", "qobuz", "yandexmusic", "vlc"];

    /// <summary>Where the playing track is now. Players report it only now and then, so add the time since their last report.</summary>
    public TimeSpan Position()
    {
        if (_session is not { } session)
        {
            return TimeSpan.Zero;
        }

        try
        {
            var timeline = session.GetTimelineProperties();
            TimeSpan position = timeline.Position + (IsPlaying ? DateTimeOffset.Now - timeline.LastUpdatedTime : TimeSpan.Zero);
            return position < TimeSpan.Zero ? TimeSpan.Zero : position;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return TimeSpan.Zero;
        }
    }

    public void PlayPause() => Send(s => s.TryTogglePlayPauseAsync());

    public void Next() => Send(s => s.TrySkipNextAsync());

    public void Previous() => Send(s => s.TrySkipPreviousAsync());

    private async void Send(Func<Session, Windows.Foundation.IAsyncOperation<bool>> command)
    {
        if (_session is not { } session)
        {
            return;
        }

        try
        {
            await command(session);
        }
        catch (Exception ex)
        {
            Log.Error("Media command failed", ex);
        }
    }

    /// <summary>The app chosen in settings, or what Windows calls the current session when none is chosen.</summary>
    private void Reattach()
    {
        string wanted = Config.Settings.Instance.MediaSource;
        Session? pick = wanted.Length == 0
            ? _manager?.GetCurrentSession()
            : _manager?.GetSessions().FirstOrDefault(s => string.Equals(s.SourceAppUserModelId, wanted, StringComparison.OrdinalIgnoreCase));
        if (pick != null && _session != null && pick.SourceAppUserModelId == _session.SourceAppUserModelId)
        {
            return;
        }

        Attach(pick);
    }

    /// <summary>The apps that have a media session right now.</summary>
    public IReadOnlyList<string> Sources() =>
        _manager == null ? [] : [.. _manager.GetSessions().Select(s => s.SourceAppUserModelId).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static readonly Dictionary<string, string> KnownApps = new(StringComparer.OrdinalIgnoreCase) { ["308046B0AF4A39CB"] = "Firefox" };

    public static string Friendly(string id)
    {
        if (KnownApps.TryGetValue(id, out string? known))
        {
            return known;
        }

        string name = id.Split('!')[0]; // a Store app is Package_hash!App
        int underscore = name.IndexOf('_');
        name = (underscore > 0 ? name[..underscore] : name).Split('\\').Last();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        name = name[(name.LastIndexOf('.') + 1)..];
        return name.Length == 0 ? id : char.ToUpperInvariant(name[0]) + name[1..];
    }

    private void Attach(Session? session)
    {
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= Session_Changed;
            _session.PlaybackInfoChanged -= Session_Changed;
        }

        _session = session;
        if (session != null)
        {
            session.MediaPropertiesChanged += Session_Changed;
            session.PlaybackInfoChanged += Session_Changed;
        }

        Refresh();
    }

    private void Session_Changed(Session sender, object args) => _ui.BeginInvoke(Refresh);

    private async void Refresh()
    {
        int version = ++_refreshVersion;
        Session? session = _session;
        if (session == null)
        {
            CanShowLyrics = false;
            Publish(false, false, "", "", null);
            return;
        }

        try
        {
            var info = session.GetPlaybackInfo();
            var props = await session.TryGetMediaPropertiesAsync();
            ImageSource? art = props.Thumbnail == null ? null : await LoadArt(props.Thumbnail);
            if (version != _refreshVersion)
            {
                return;
            }

            string source = session.SourceAppUserModelId.ToLowerInvariant();
            CanShowLyrics = MusicPlayers.Any(source.Contains);
            Seconds = session.GetTimelineProperties().EndTime.TotalSeconds;
            Publish(true, info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                props.Title ?? "", props.Artist ?? "", art);
        }
        catch (Exception ex)
        {
            Log.Error("Reading the media session failed", ex);
        }
    }

    private byte[]? _artBytes;

    private async Task<ImageSource?> LoadArt(IRandomAccessStreamReference reference)
    {
        try
        {
            using IRandomAccessStreamWithContentType stream = await reference.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(memory);
            byte[] bytes = memory.ToArray();
            if (Art != null && _artBytes != null && bytes.AsSpan().SequenceEqual(_artBytes))
            {
                return Art; // same cover again: reuse it so the widget does not redraw
            }

            _artBytes = bytes;
            memory.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = memory;
            image.DecodePixelWidth = 640; // the cover is shown up to 440 px wide, on high-DPI screens more
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private void Publish(bool has, bool playing, string title, string artist, ImageSource? art)
    {
        // Browsers re-fire session events mid-play with the thumbnail briefly missing: keep the cover of the same track instead of blanking it.
        if (art == null && has && title == Title)
        {
            art = Art;
        }

        // Raise only what changed: YouTube fires these constantly, and redrawing identical values flickers the widget.
        List<string> changed = [nameof(CanShowLyrics)]; // a bool: WPF redraws nothing if it is the same
        void Set<T>(ref T field, T value, string name)
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                changed.Add(name);
            }
        }

        bool wasPlaying = IsPlaying;
        Set(ref _hasSession, has, nameof(HasSession));
        Set(ref _isPlaying, playing, nameof(IsPlaying));
        Set(ref _title, title, nameof(Title));
        Set(ref _artist, artist, nameof(Artist));
        Set(ref _art, art, nameof(Art));
        if (wasPlaying != IsPlaying)
        {
            changed.Add(nameof(PlayGlyph));
        }

        foreach (string name in changed)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
