using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopPlus.Glass;

internal sealed class ScreenBackdrop : IDisposable
{
    // A live wallpaper changes every frame, so poll at ~60 Hz and let the shared desktop render (~22 ms) cap the rate near 30 fps.
    private static bool Live => Config.Settings.Instance.LiveWallpaper.Length > 0 || Config.Settings.Instance.LiveWallpaperScreens.Count > 0;

    private const int SlowFrame = 33;
    private TimeSpan Busy => TimeSpan.FromMilliseconds(Live ? (SlowVideo ? SlowFrame : 16) : 50);
    private static readonly TimeSpan Still = TimeSpan.FromMilliseconds(250);
    private const int MoveHold = 300;

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private (Visual Root, System.Drawing.Rectangle Bounds)? _video;
    private bool _wanted;
    private static IntPtr _desktopDc;
    private static IntPtr _desktopDib;
    private static Rect32 _desktopRect;
    private static long _desktopRendered;
    private static long _lastMove;
    private static int _capturing;

    private bool _skippedBlack;
    private int _unchanged;
    private Int32Rect _area;
    private Point _offset;
    private IntPtr _memDc;
    private IntPtr _dib;
    private IntPtr _bits;
    private byte[] _frame = [];
    private byte[] _last = [];

    public ScreenBackdrop(Func<bool> shouldCapture)
    {
        ShouldCapture = shouldCapture;
        _timer.Tick += (_, _) => Capture();
        Wallpaper.LiveWallpaper.SurfacesChanged += OnSurfacesChanged;
    }

    /// <summary>
    /// The live wallpaper video under this backdrop, with its monitor's bounds, or null when the area sits on a still wallpaper.
    /// A video is drawn straight into the glass, so nothing is screenshotted: no timer, no buffers, full frame rate.
    /// </summary>
    public (Visual Root, System.Drawing.Rectangle Bounds)? Video => _video;

    /// <summary>
    /// Over a live wallpaper, take a picture of the desktop 30 times a second instead of drawing the video into the glass.
    /// Drawing it redraws the glass window on every video frame: nine widgets cost about 65% of a core, against about 8% more than twice a second for the pictures.
    /// For glass whose middle shows the real wallpaper through.
    /// </summary>
    public bool SlowVideo { get; init; }

    public Func<bool> ShouldCapture { get; }

    public Int32Rect Area => _area;

    public WriteableBitmap? Bitmap { get; private set; }

    public event Action? Changed;

    public bool Running
    {
        get => _wanted;
        set
        {
            if (value == _wanted)
            {
                return;
            }

            _wanted = value;
            UpdateTimer();
            if (value && _timer.IsEnabled)
            {
                Capture();
            }
        }
    }

    public void SetArea(Int32Rect area, Point sourceOffset = default)
    {
        _offset = sourceOffset;
        if (area.Equals(_area) || area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        // Dragging a window only moves the area: keep the buffers and just point the capture at the new spot.
        bool moved = Bitmap != null && area.Width == _area.Width && area.Height == _area.Height;
        if (moved)
        {
            _lastMove = Environment.TickCount64;
        }

        _area = area;
        Resolve(moved);
    }

    private void OnSurfacesChanged()
    {
        if (_area.Width > 0)
        {
            Resolve(true);
        }
    }

    private void Resolve(bool keepBuffers)
    {
        _video = SlowVideo ? null : Wallpaper.LiveWallpaper.SurfaceAt(new System.Drawing.Point(_area.X + _area.Width / 2, _area.Y + _area.Height / 2));
        if (_video != null)
        {
            FreeDib();
            Bitmap = null;
        }
        else if (Bitmap == null || !keepBuffers)
        {
            Allocate();
        }

        Changed?.Invoke();
        UpdateTimer();
        if (_timer.IsEnabled)
        {
            Capture();
        }
    }

    private void UpdateTimer()
    {
        bool capture = _wanted && _video == null;
        if (capture && !_timer.IsEnabled)
        {
            _timer.Interval = Busy;
            _timer.Start();
        }
        else if (!capture && _timer.IsEnabled)
        {
            _timer.Stop();
        }
    }

    private void Allocate()
    {
        FreeDib();
        var info = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = _area.Width,
            biHeight = -_area.Height,
            biPlanes = 1,
            biBitCount = 32,
        };
        _memDc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(_memDc, ref info, 0, out _bits, IntPtr.Zero, 0);
        SelectObject(_memDc, _dib);
        _capturing++;
        _frame = new byte[_area.Width * _area.Height * 4];
        _last = new byte[_frame.Length];
        Bitmap = new WriteableBitmap(_area.Width, _area.Height, 96, 96, PixelFormats.Bgr32, null);
    }

    private void Capture()
    {
        if (Bitmap == null || _bits == IntPtr.Zero || !ShouldCapture())
        {
            return;
        }

        if (!RenderDesktop(Environment.TickCount64 - _lastMove < MoveHold, Live ? (SlowVideo ? SlowFrame * 9 / 10 : 20) : 1000) ||
            !BitBlt(_memDc, 0, 0, _area.Width, _area.Height, _desktopDc,
                _area.X + (int)_offset.X - _desktopRect.Left, _area.Y + (int)_offset.Y - _desktopRect.Top, SRCCOPY))
        {
            return;
        }

        Marshal.Copy(_bits, _frame, 0, _frame.Length);
        // PrintWindow sometimes hands back one empty (all-black) picture of a playing video: that is the random black flash. Skip a lone one; real black stays after two.
        bool empty = IsBlack(_frame);
        if (empty && !_skippedBlack && !IsBlack(_last))
        {
            _skippedBlack = true;
            return;
        }

        _skippedBlack = false;
        if (_frame.AsSpan().SequenceEqual(_last))
        {
            if (++_unchanged == 8 && Still > Busy)
            {
                _timer.Interval = Still;
            }

            return;
        }

        _unchanged = 0;
        _timer.Interval = Busy;

        (_frame, _last) = (_last, _frame);
        Bitmap.WritePixels(new Int32Rect(0, 0, _area.Width, _area.Height), _last, _area.Width * 4, 0);
    }

    private static bool IsBlack(byte[] bgra)
    {
        ReadOnlySpan<int> pixels = MemoryMarshal.Cast<byte, int>(bgra);
        foreach (int pixel in pixels)
        {
            if ((pixel & 0x00FFFFFF) != 0)
            {
                return false;
            }
        }

        return true;
    }

    // The desktop window holds wallpaper, live wallpaper and icons but not our windows, so they stay visible to screenshots.
    // Rendered whole and shared: PrintWindow with a viewport offset draws the wrong, zoomed region.
    // While a window is being dragged, reuse the last desktop frame: re-rendering the whole desktop (PrintWindow, slow with a live wallpaper) on every step makes the drag choppy.
    // Every glass shares one desktop picture: one no older than maxAge milliseconds is reused, so nine widgets render it 30 times a second, not 270.
    private static bool RenderDesktop(bool reuse, int maxAge)
    {
        if (reuse && _desktopDc != IntPtr.Zero)
        {
            return true;
        }

        long now = Environment.TickCount64;
        if (_desktopDc != IntPtr.Zero && now - _desktopRendered < maxAge)
        {
            return true;
        }

        IntPtr desktop = FindWindow("Progman", null);
        if (desktop == IntPtr.Zero || !GetWindowRect(desktop, out Rect32 rect))
        {
            return false;
        }

        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            return false;
        }

        if (_desktopDc == IntPtr.Zero || width != _desktopRect.Right - _desktopRect.Left || height != _desktopRect.Bottom - _desktopRect.Top)
        {
            if (_desktopDib != IntPtr.Zero)
            {
                DeleteObject(_desktopDib);
            }

            if (_desktopDc == IntPtr.Zero)
            {
                _desktopDc = CreateCompatibleDC(IntPtr.Zero);
            }

            var info = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
            };
            _desktopDib = CreateDIBSection(_desktopDc, ref info, 0, out _, IntPtr.Zero, 0);
            SelectObject(_desktopDc, _desktopDib);
        }

        _desktopRect = rect;
        if (!PrintWindow(desktop, _desktopDc, PW_RENDERFULLCONTENT))
        {
            return false;
        }

        _desktopRendered = now;
        return true;
    }

    private void FreeDib()
    {
        _frame = [];
        _last = [];
        if (_dib != IntPtr.Zero)
        {
            DeleteObject(_dib);
            _dib = IntPtr.Zero;
            _bits = IntPtr.Zero;
            if (--_capturing == 0)
            {
                // Nobody screenshots the desktop any more (all glass sits on live video): give its 16 MB back.
                DeleteDC(_desktopDc);
                DeleteObject(_desktopDib);
                _desktopDib = _desktopDc = IntPtr.Zero;
            }
        }

        if (_memDc != IntPtr.Zero)
        {
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        Wallpaper.LiveWallpaper.SurfacesChanged -= OnSurfacesChanged;
        _timer.Stop();
        FreeDib();
    }

    private const uint SRCCOPY = 0x00CC0020;
    private const uint PW_RENDERFULLCONTENT = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect32 rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
}
