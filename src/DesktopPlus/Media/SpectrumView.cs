using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopPlus.Config;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace DesktopPlus.Media;

/// <summary>Glass bars that follow whatever the PC is playing: a loopback capture of the default output run through an FFT.</summary>
internal sealed class SpectrumView : FrameworkElement
{
    private const int Bars = 28, FftBits = 10, FftSize = 1 << FftBits;
    private readonly float[] _shown = new float[Bars];
    private readonly DispatcherTimer _frame = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly MMDeviceEnumerator _devices = new();
    private readonly Complex[] _buffer = new Complex[FftSize];
    private readonly float[] _target = new float[Bars];
    private readonly double[] _db = new double[Bars];
    private double _reference = -55;
    private WasapiLoopbackCapture? _capture;
    private string _captureId = "";
    private int _filled, _channels = 2, _sampleRate = 48000, _checks;

    public SpectrumView()
    {
        Height = 56;
        Loaded += (_, _) => Settings.Instance.PropertyChanged += Restyle;
        Unloaded += (_, _) => Settings.Instance.PropertyChanged -= Restyle;
        IsHitTestVisible = false;
        _frame.Tick += (_, _) => Frame();
        Unloaded += (_, _) => Active = false;
    }

    private bool _active;

    /// <summary>Listens to the default output while true; the owner turns it off when paused, hidden or disabled.</summary>
    public bool Active
    {
        get => _active;
        set
        {
            bool want = value && Performance.Current != PerformanceMode.Extreme;
            if (want == _active)
            {
                return;
            }

            _active = want;
            if (want)
            {
                Start();
            }
            else
            {
                Stop();
            }
        }
    }

    private void Start()
    {
        _frame.Start();
        try
        {
            using MMDevice device = _devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _captureId = device.ID;
            _capture = new WasapiLoopbackCapture();
            _channels = _capture.WaveFormat.Channels;
            _sampleRate = _capture.WaveFormat.SampleRate;
            _capture.DataAvailable += OnData;
            _capture.StartRecording();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            Log.Info($"Visualizer cannot listen: {ex.Message}");
            _capture = null;
        }
    }

    private void Stop()
    {
        _frame.Stop();
        if (_capture is { } capture)
        {
            _capture = null;
            capture.DataAvailable -= OnData;
            capture.StopRecording();
            capture.Dispose();
        }

        Array.Clear(_target);
        Fade(true);
    }

    // Runs on the capture thread: mix to mono, and every FftSize samples turn them into bar heights.
    private void OnData(object? sender, WaveInEventArgs e)
    {
        int frames = e.BytesRecorded / (4 * _channels);
        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            for (int c = 0; c < _channels; c++)
            {
                sum += BitConverter.ToSingle(e.Buffer, (f * _channels + c) * 4);
            }

            double window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * _filled / (FftSize - 1));
            _buffer[_filled].X = (float)(sum / _channels * window);
            _buffer[_filled].Y = 0;
            if (++_filled == FftSize)
            {
                _filled = 0;
                Analyse();
            }
        }
    }

    private void Analyse()
    {
        FastFourierTransform.FFT(true, FftBits, _buffer);
        double binHz = (double)_sampleRate / FftSize, loudest = -200;
        for (int bar = 0; bar < Bars; bar++)
        {
            // Bars are spaced evenly in pitch, 40 Hz to 14 kHz, as ears hear it.
            double low = 40 * Math.Pow(14000.0 / 40, (double)bar / Bars), high = 40 * Math.Pow(14000.0 / 40, (double)(bar + 1) / Bars);
            int from = Math.Max(1, (int)(low / binHz)), to = Math.Max(from + 1, (int)(high / binHz));
            double peak = 0;
            for (int bin = from; bin < to && bin < FftSize / 2; bin++)
            {
                peak = Math.Max(peak, Math.Sqrt(_buffer[bin].X * _buffer[bin].X + _buffer[bin].Y * _buffer[bin].Y));
            }

            // Music loses energy toward the treble; a gentle tilt keeps the right side alive.
            _db[bar] = 20 * Math.Log10(peak + 1e-9) + bar * 0.35;
            loudest = Math.Max(loudest, _db[bar]);
        }

        // Follow the loudness: the loudest recent band maps to full height, so quiet and loud music both move the bars.
        _reference = Math.Max(Math.Max(loudest, _reference - 0.12), -55);
        for (int bar = 0; bar < Bars; bar++)
        {
            _target[bar] = loudest < -85 ? 0 : (float)Math.Pow(Math.Clamp((_db[bar] - (_reference - 38)) / 38, 0, 1), 1.4);
        }
    }

    private void Frame()
    {
        // The default output can change under us; follow it.
        if (++_checks % 60 == 0 && _active)
        {
            try
            {
                using MMDevice now = _devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (now.ID != _captureId)
                {
                    Stop();
                    if (_active)
                    {
                        Start();
                    }
                }
            }
            catch (COMException)
            {
            }
        }

        Fade(false);
        if (_checks % 60 == 0)
        {
            InvalidateVisual(); // pick up an accent change while idle
        }
    }

    private void Fade(bool reset)
    {
        bool moving = false;
        for (int i = 0; i < Bars; i++)
        {
            float goal = reset ? 0 : _target[i];
            // Rise fast, fall slowly.
            _shown[i] += (goal - _shown[i]) * (goal > _shown[i] ? 0.55f : 0.14f);
            moving |= _shown[i] > 0.004f;
        }

        if (moving || reset)
        {
            InvalidateVisual();
        }
    }

    private void Restyle(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Settings.VisualizerStyle))
        {
            InvalidateVisual();
        }
    }

    // Every look draws from the accent colour and white, so it follows the theme; glass is lit from the top with a bright rim.
    protected override void OnRender(DrawingContext dc)
    {
        Color accent = TryFindResource("AccentBrush") is SolidColorBrush { Color: var c } ? c : Colors.White;
        double w = ActualWidth, h = ActualHeight;
        switch (Settings.Instance.VisualizerStyle)
        {
            case VisualizerStyle.Mirror:
                DrawCapsules(dc, accent, w, h, mirrored: true);
                break;
            case VisualizerStyle.Wave:
                DrawWave(dc, accent, w, h);
                break;
            case VisualizerStyle.Dots:
                DrawDots(dc, accent, w, h);
                break;
            default:
                DrawCapsules(dc, accent, w, h, mirrored: false);
                break;
        }
    }

    private void DrawCapsules(DrawingContext dc, Color accent, double w, double h, bool mirrored)
    {
        double slot = w / Bars, width = Math.Max(2, slot - 3);
        var body = new LinearGradientBrush(Color.FromArgb(0xE8, 255, 255, 255), Color.FromArgb(0x78, accent.R, accent.G, accent.B), 90);
        var rim = new Pen(new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)), 0.8);
        for (int i = 0; i < Bars; i++)
        {
            double height = _shown[i] * (mirrored ? h : h - 2);
            if (height < 2)
            {
                continue;
            }

            double x = i * slot + (slot - width) / 2, top = mirrored ? (h - height) / 2 : h - 1 - height;
            dc.DrawRoundedRectangle(body, rim, new Rect(x, top, width, height), width / 2, width / 2);
        }
    }

    private void DrawWave(DrawingContext dc, Color accent, double w, double h)
    {
        var points = new Point[Bars];
        for (int i = 0; i < Bars; i++)
        {
            points[i] = new Point(i * w / (Bars - 1), h - 2 - _shown[i] * (h - 6));
        }

        // The ribbon fills down to the baseline, but only its top edge gets the bright line.
        StreamGeometry Ribbon(bool closed)
        {
            var shape = new StreamGeometry();
            using (StreamGeometryContext g = shape.Open())
            {
                g.BeginFigure(closed ? new Point(0, h) : points[0], closed, closed);
                if (closed)
                {
                    g.LineTo(points[0], false, false);
                }

                for (int i = 0; i < Bars - 1; i++)
                {
                    Point mid = new((points[i].X + points[i + 1].X) / 2, (points[i].Y + points[i + 1].Y) / 2);
                    g.QuadraticBezierTo(points[i], mid, true, false);
                }

                g.LineTo(points[^1], true, false);
                if (closed)
                {
                    g.LineTo(new Point(w, h), false, false);
                }
            }

            shape.Freeze();
            return shape;
        }

        var fill = new LinearGradientBrush(Color.FromArgb(0xB0, accent.R, accent.G, accent.B), Color.FromArgb(0x08, accent.R, accent.G, accent.B), 90);
        dc.DrawGeometry(fill, null, Ribbon(true));
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 255, 255, 255)), 1.4) { LineJoin = PenLineJoin.Round }, Ribbon(false));
    }

    private void DrawDots(DrawingContext dc, Color accent, double w, double h)
    {
        const int rows = 6;
        double slot = w / Bars, step = h / rows, radius = Math.Min(slot, step) / 2 - 1.2;
        var off = new SolidColorBrush(Color.FromArgb(0x1C, 255, 255, 255));
        var lower = new SolidColorBrush(Color.FromArgb(0x90, accent.R, accent.G, accent.B));
        var peak = new SolidColorBrush(Color.FromArgb(0xF0, accent.R, accent.G, accent.B));
        for (int i = 0; i < Bars; i++)
        {
            int lit = (int)Math.Round(_shown[i] * rows);
            for (int r = 0; r < rows; r++)
            {
                bool on = r < lit;
                // The top lit dot is the brightest, like a level meter.
                Brush brush = !on ? off : r == lit - 1 ? peak : lower;
                dc.DrawEllipse(brush, null, new Point(i * slot + slot / 2, h - r * step - step / 2), radius, radius);
            }
        }
    }
}
