using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DuskBar.Glass;

/// <summary>
/// A live copy of the screen behind one bar, for glass to refract. The bar window is excluded from
/// capture (see <see cref="ExcludeFromCapture"/>), so the copy shows what's really underneath it.
/// About 20 updates a second while the screen behind changes, 4 when it's still, and none while
/// <see cref="ShouldCapture"/> says the glass is off screen.
/// </summary>
internal sealed class ScreenBackdrop : IDisposable
{
    private static readonly TimeSpan Busy = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Still = TimeSpan.FromMilliseconds(250);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = Busy };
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
    }

    /// <summary>Checked before each capture: false while hidden, auto-hidden, fullscreen or not glass.</summary>
    public Func<bool> ShouldCapture { get; }

    /// <summary>The captured screen area, in physical pixels.</summary>
    public Int32Rect Area => _area;

    public WriteableBitmap? Bitmap { get; private set; }

    /// <summary>Raised when <see cref="Area"/> or <see cref="Bitmap"/> is replaced.</summary>
    public event Action? Changed;

    public bool Running
    {
        get => _timer.IsEnabled;
        set
        {
            if (value == _timer.IsEnabled)
            {
                return;
            }

            if (value)
            {
                _timer.Start();
                Capture();
            }
            else
            {
                _timer.Stop();
            }
        }
    }

    /// <param name="sourceOffset">Debug only: capture this far from <paramref name="area"/> instead of under it.</param>
    public void SetArea(Int32Rect area, Point sourceOffset = default)
    {
        _offset = sourceOffset;
        if (area.Equals(_area) || area.Width <= 0 || area.Height <= 0)
        {
            return;
        }

        FreeDib();
        _area = area;
        var info = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = area.Width,
            biHeight = -area.Height, // top-down
            biPlanes = 1,
            biBitCount = 32,
        };
        _memDc = CreateCompatibleDC(IntPtr.Zero);
        _dib = CreateDIBSection(_memDc, ref info, 0, out _bits, IntPtr.Zero, 0);
        SelectObject(_memDc, _dib);
        _frame = new byte[area.Width * area.Height * 4];
        _last = new byte[_frame.Length];
        Bitmap = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null);
        Changed?.Invoke();
        if (Running)
        {
            Capture();
        }
    }

    /// <summary>Keeps a window out of every screen capture, including ours, so it can't refract itself.</summary>
    public static void ExcludeFromCapture(IntPtr hwnd, bool exclude) =>
        SetWindowDisplayAffinity(hwnd, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);

    private void Capture()
    {
        if (Bitmap == null || _bits == IntPtr.Zero || !ShouldCapture())
        {
            return;
        }

        IntPtr screen = GetDC(IntPtr.Zero);
        bool ok = BitBlt(_memDc, 0, 0, _area.Width, _area.Height, screen, _area.X + (int)_offset.X, _area.Y + (int)_offset.Y, SRCCOPY | CAPTUREBLT);
        ReleaseDC(IntPtr.Zero, screen);
        if (!ok)
        {
            return; // locked screen or secure desktop: keep the last frame
        }

        // Nothing moved behind the bar: skip the upload and the redraw.
        Marshal.Copy(_bits, _frame, 0, _frame.Length);
        if (_frame.AsSpan().SequenceEqual(_last))
        {
            if (++_unchanged == 8)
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

    private void FreeDib()
    {
        if (_dib != IntPtr.Zero)
        {
            DeleteObject(_dib);
            _dib = IntPtr.Zero;
            _bits = IntPtr.Zero;
        }

        if (_memDc != IntPtr.Zero)
        {
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        FreeDib();
    }

    private const uint SRCCOPY = 0x00CC0020;
    private const uint CAPTUREBLT = 0x40000000;
    private const uint WDA_NONE = 0;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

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

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
}
