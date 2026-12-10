using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Path = System.IO.Path;
using DesktopPlus.Config;
using Microsoft.Win32;

namespace DesktopPlus.Wallpaper;

public enum VideoFit { Fill, Fit, Stretch }

internal static class LiveWallpaper
{
    public const string Filter = "Videos (*.mp4;*.mov;*.wmv;*.m4v)|*.mp4;*.mov;*.wmv;*.m4v";

    private static readonly DispatcherTimer CoverCheck = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    private static readonly List<(System.Windows.Forms.NativeWindow Layer, HwndSource Host, System.Drawing.Rectangle Bounds)> Surfaces = [];
    private static readonly List<Video> Videos = [];
    private static bool _locked;

    // One decoder per video file; every monitor showing it draws the same player straight into its own surface.
    // A decoder per monitor would spare WPF copying frames between monitors (about 7% of a core at 1080p60) but costs about 120 MB more.
    private sealed class Video(MediaPlayer player, string file)
    {
        public MediaPlayer Player { get; } = player;
        public string Path { get; } = file;
        public List<System.Drawing.Rectangle> Screens { get; } = [];
        public List<VideoView> Views { get; } = [];
        public bool Playing { get; set; }
    }

    /// <summary>A shared player's picture fitted into this element. Drawing the player itself, instead of a VisualBrush of another monitor's
    /// element, spares each extra monitor a full-screen copy (and its colour effect) on every video frame.</summary>
    private sealed class VideoView : FrameworkElement
    {
        private readonly MediaPlayer _player;
        private readonly Stretch _stretch;

        public VideoView(MediaPlayer player, Stretch stretch)
        {
            _player = player;
            _stretch = stretch;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
            player.MediaOpened += (_, _) => InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_player.NaturalVideoWidth > 0 && _player.NaturalVideoHeight > 0)
            {
                dc.DrawVideo(_player, Fit(new Size(_player.NaturalVideoWidth, _player.NaturalVideoHeight), new Size(ActualWidth, ActualHeight), _stretch));
            }
        }
    }

    /// <summary>Where a <paramref name="video"/>-sized picture goes in <paramref name="box"/>, centred.</summary>
    public static Rect Fit(Size video, Size box, Stretch stretch)
    {
        double sx = box.Width / video.Width, sy = box.Height / video.Height;
        (sx, sy) = stretch switch
        {
            Stretch.Uniform => (Math.Min(sx, sy), Math.Min(sx, sy)),
            Stretch.UniformToFill => (Math.Max(sx, sy), Math.Max(sx, sy)),
            _ => (sx, sy),
        };
        return new Rect((box.Width - video.Width * sx) / 2, (box.Height - video.Height * sy) / 2, video.Width * sx, video.Height * sy);
    }

    public static void Start()
    {
        Settings.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Settings.LiveWallpaper) or nameof(Settings.LiveWallpaperFit) or nameof(Settings.LiveWallpaperScreens))
            {
                Reload();
            }
            else if (e.PropertyName is nameof(Settings.LiveWallpaperFlip))
            {
                Reload();
            }
            else if (e.PropertyName is nameof(Settings.LiveWallpaperSpeed) or nameof(Settings.LiveWallpaperVolume)
                or nameof(Settings.LiveWallpaperSaturation) or nameof(Settings.LiveWallpaperVibrance)
                or nameof(Settings.LiveWallpaperBrightness) or nameof(Settings.LiveWallpaperContrast))
            {
                Videos.ForEach(Tune);
            }
            else if (e.PropertyName == nameof(Settings.LiveWallpaperPauseCovered))
            {
                UpdatePlayback();
            }
        };
        SystemEvents.DisplaySettingsChanged += (_, _) => Application.Current.Dispatcher.BeginInvoke(Reload);
        SystemEvents.SessionSwitch += (_, e) =>
        {
            _locked = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect;
            Application.Current.Dispatcher.BeginInvoke(UpdatePlayback);
        };
        Performance.Changed += UpdatePlayback;
        CoverCheck.Tick += (_, _) => UpdatePlayback();
        Reload();
    }

    public static void Reattach() => Reload();

    public static string VideoFor(string device, bool primary, string main, IReadOnlyDictionary<string, string> screens) =>
        !primary && screens.TryGetValue(device, out string? own) ? own : main;

    /// <summary>Raised after the video surfaces were rebuilt or removed (<see cref="SurfaceAt"/> answers differently now), and again once their video shows its first picture.</summary>
    public static event Action? SurfacesChanged;

    /// <summary>The picture a live wallpaper currently draws on the monitor holding <paramref name="point"/> (screen pixels), with that monitor's bounds. Null when that monitor shows a still wallpaper.</summary>
    public static (Visual Root, System.Drawing.Rectangle Bounds)? SurfaceAt(System.Drawing.Point point)
    {
        foreach (var (_, host, bounds) in Surfaces)
        {
            if (bounds.Contains(point) && host.RootVisual is { } root)
            {
                return (root, bounds);
            }
        }

        return null;
    }

    private static void Reload()
    {
        ReloadSurfaces();
        SurfacesChanged?.Invoke();
    }

    private static void ReloadSurfaces()
    {
        Stop();
        Settings s = Settings.Instance;
        var plan = System.Windows.Forms.Screen.AllScreens
            .Select(screen => (screen.Bounds, File: VideoFor(screen.DeviceName, screen.Primary, s.LiveWallpaper, s.LiveWallpaperScreens)))
            .Where(p => p.File.Length > 0)
            .ToList();
        foreach (var missing in plan.Where(p => !File.Exists(p.File)).Select(p => p.File).Distinct())
        {
            Log.Info($"Live wallpaper missing: {missing}");
        }

        plan.RemoveAll(p => !File.Exists(p.File));
        if (plan.Count == 0)
        {
            return;
        }

        if (DesktopLayer() is not { } layer)
        {
            Log.Info("Live wallpaper: no desktop layer found");
            return;
        }

        Stretch stretch = s.LiveWallpaperFit switch
        {
            VideoFit.Fit => Stretch.Uniform,
            VideoFit.Stretch => Stretch.Fill,
            _ => Stretch.UniformToFill,
        };
        var all = System.Windows.Forms.SystemInformation.VirtualScreen;
        var flip = new ScaleTransform(
            s.LiveWallpaperFlip is VideoFlip.Horizontal or VideoFlip.Both ? -1 : 1,
            s.LiveWallpaperFlip is VideoFlip.Vertical or VideoFlip.Both ? -1 : 1);
        flip.Freeze();
        foreach (var (bounds, file) in plan)
        {
            HwndSource host = Surface(layer, bounds, all);

            Video? video = Videos.FirstOrDefault(v => v.Path == new Uri(file).LocalPath);
            if (video == null)
            {
                video = new Video(NewPlayer(file), new Uri(file).LocalPath);
                Videos.Add(video);
            }

            var view = new VideoView(video.Player, stretch) { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = flip };
            video.Views.Add(view);
            video.Screens.Add(bounds);
            host.RootVisual = new Grid { Background = Brushes.Black, Children = { view } };
        }

        Videos.ForEach(Tune);
        CoverCheck.Start();
        UpdatePlayback();
        Log.Info($"Live wallpaper on: {string.Join(", ", Videos.Select(v => System.IO.Path.GetFileName(v.Path)))}");
    }

    private static HwndSource Surface((IntPtr Parent, IntPtr Below) layer, System.Drawing.Rectangle bounds, System.Drawing.Rectangle all)
    {
        // 24H2 only draws layered children of Progman, and WPF won't keep WS_EX_LAYERED itself.
        var native = new System.Windows.Forms.NativeWindow();
        native.CreateHandle(new System.Windows.Forms.CreateParams
        {
            Caption = "DesktopPlusWallpaper",
            Parent = layer.Parent,
            Style = WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
            ExStyle = WS_EX_LAYERED,
            X = bounds.X - all.X,
            Y = bounds.Y - all.Y,
            Width = bounds.Width,
            Height = bounds.Height,
        });
        SetLayeredWindowAttributes(native.Handle, 0, 255, LWA_ALPHA);
        if (layer.Below != IntPtr.Zero)
        {
            SetWindowPos(native.Handle, layer.Below, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        var host = new HwndSource(new HwndSourceParameters("DesktopPlusWallpaperVideo")
        {
            ParentWindow = native.Handle,
            WindowStyle = WS_CHILD | WS_VISIBLE,
            Width = bounds.Width,
            Height = bounds.Height,
        });
        Surfaces.Add((native, host, bounds));
        return host;
    }

    private static MediaPlayer NewPlayer(string file)
    {
        // A repeating clock loops without the blank frame that seeking back to 0 on MediaEnded leaves (it shows as black flashes in the glass).
        ClockController clock = new MediaTimeline(new Uri(file)) { RepeatBehavior = RepeatBehavior.Forever }.CreateClock(true).Controller;
        var player = new MediaPlayer { Clock = (MediaClock)clock.Clock };
        clock.Pause();
        player.MediaFailed += (_, e) => Log.Error($"Live wallpaper failed: {file}", e.ErrorException);
        // The surface is black until the first picture, and widgets judge their text color from it: tell them again once the picture is up.
        EventHandler? opened = null;
        opened = (_, _) =>
        {
            player.MediaOpened -= opened;
            var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();
                SurfacesChanged?.Invoke();
            };
            settle.Start();
        };
        player.MediaOpened += opened;
        return player;
    }

    // Speed, volume and colour apply live; the shader only runs when colour differs from the source.
    private static void Tune(Video video)
    {
        Settings s = Settings.Instance;
        video.Player.Clock!.Controller!.SpeedRatio = s.LiveWallpaperSpeed / 100.0;
        video.Player.Volume = s.LiveWallpaperVolume / 100.0;
        video.Player.IsMuted = s.LiveWallpaperVolume == 0;
        bool neutral = s is { LiveWallpaperSaturation: 100, LiveWallpaperVibrance: 0, LiveWallpaperBrightness: 0, LiveWallpaperContrast: 100 };
        foreach (VideoView view in video.Views)
        {
            view.Effect = neutral
                ? null
                : new VideoColorEffect
                {
                    Color = new Point(s.LiveWallpaperSaturation / 100.0, s.LiveWallpaperVibrance / 100.0),
                    Tone = new Point(s.LiveWallpaperBrightness / 100.0, s.LiveWallpaperContrast / 100.0),
                };
        }
    }

    public static void Stop()
    {
        CoverCheck.Stop();
        foreach (Video video in Videos)
        {
            video.Player.Clock!.Controller!.Stop();
            video.Player.Clock = null;
            video.Player.Close();
        }

        Videos.Clear();
        IntPtr parent = IntPtr.Zero;
        foreach (var (native, host, _) in Surfaces)
        {
            parent = GetParent(native.Handle);
            host.Dispose();
            native.DestroyHandle();
        }

        if (Surfaces.Count > 0)
        {
            Surfaces.Clear();
            RedrawWindow(parent, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }
    }

    private static void UpdatePlayback()
    {
        if (Videos.Count == 0)
        {
            return;
        }

        bool allowed = !_locked && Performance.Current != PerformanceMode.Extreme;
        System.Drawing.Rectangle? covered = allowed && Settings.Instance.LiveWallpaperPauseCovered ? CoveredScreen() : null;
        foreach (Video video in Videos)
        {
            bool play = allowed && !video.Screens.All(screen => screen == covered);
            if (play == video.Playing)
            {
                continue;
            }

            video.Playing = play;
            if (play)
            {
                video.Player.Clock!.Controller!.Resume();
            }
            else
            {
                video.Player.Clock!.Controller!.Pause();
            }
        }
    }

    private static System.Drawing.Rectangle? CoveredScreen()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window))
        {
            return null;
        }

        var name = new System.Text.StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd")
        {
            return null;
        }

        IntPtr monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info) || !GetWindowRect(window, out Rect32 rect))
        {
            return null;
        }

        var m = info.Monitor;
        bool full = rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
        return IsZoomed(window) || full ? System.Drawing.Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom) : null;
    }

    private static (IntPtr Parent, IntPtr Below)? DesktopLayer()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            return null;
        }

        SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), SMTO_NORMAL, 1000, out _);
        SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);

        IntPtr icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (icons != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero)
        {
            return (progman, icons);
        }

        IntPtr worker = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                worker = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            }

            return true;
        }, IntPtr.Zero);
        return worker != IntPtr.Zero ? (worker, IntPtr.Zero) : null;
    }

    private const int WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000, WS_CLIPSIBLINGS = 0x04000000, WS_CLIPCHILDREN = 0x02000000;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    private const uint SMTO_NORMAL = 0;
    private const int WS_EX_LAYERED = 0x80000;
    private const uint LWA_ALPHA = 0x2;
    private const uint RDW_INVALIDATE = 0x1, RDW_ERASE = 0x4, RDW_ALLCHILDREN = 0x80, RDW_UPDATENOW = 0x100;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr param);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr param);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
