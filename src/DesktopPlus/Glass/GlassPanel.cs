using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace DesktopPlus.Glass;

internal sealed class GlassPanel : FrameworkElement
{
    public static readonly DependencyProperty CornerRadiusProperty = Visual(nameof(CornerRadius), 0.0);
    public static readonly DependencyProperty BezelProperty = Visual(nameof(Bezel), 12.0);
    public static readonly DependencyProperty RefractionProperty = Visual(nameof(Refraction), 10.0);
    public static readonly DependencyProperty ColorSplitProperty = Visual(nameof(ColorSplit), 0.15);
    public static readonly DependencyProperty HighlightProperty = Visual(nameof(Highlight), 0.5);
    public static readonly DependencyProperty FrostProperty = Visual(nameof(Frost), 1.0);
    public static readonly DependencyProperty SaturationProperty = Visual(nameof(Saturation), 0.0);
    public static readonly DependencyProperty BrightnessProperty = Visual(nameof(Brightness), 0.0);
    public static readonly DependencyProperty ModelProperty = Visual(nameof(Model), "");
    public static readonly DependencyProperty ClarityProperty = Visual(nameof(Clarity), 0.0);
    public static readonly DependencyProperty ToneProperty = Visual(nameof(Tone), 1.0);
    public static readonly DependencyProperty InsetProperty = Visual(nameof(Inset), default(Thickness));
    public static readonly DependencyProperty TintProperty = Visual(nameof(Tint), Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    public static readonly DependencyProperty FallbackProperty = Visual<Brush>(nameof(Fallback), Brushes.Black);

    private static readonly Brush NearlyClear = Freeze(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));

    private readonly LiquidGlassEffect? _effect = LiquidGlassEffect.TryCreate();
    private readonly ImageBrush _brush = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
    private readonly VisualBrush _video = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
    private ScreenBackdrop? _backdrop;

    public GlassPanel()
    {
        Effect = _effect;
        IsHitTestVisible = false;
        if (_effect != null)
        {
            _effect.Backdrop = _brush;
        }

        LayoutUpdated += (_, _) => Refresh();
    }

    public bool Plain { get; init; }

    /// <summary>
    /// Draws only the glass's own light and shade and lets the window show the real desktop through, instead of copying the desktop into the glass.
    /// For a Lenso glass that neither bends, blurs nor tints, in a see-through window that sits right on the desktop, it looks the same,
    /// and a live wallpaper no longer redraws (and reads back) the whole window on every video frame.
    /// </summary>
    public bool SeeThrough
    {
        get => _seeThrough;
        set
        {
            if (value == _seeThrough)
            {
                return;
            }

            _seeThrough = value;
            Effect = value ? null : _effect;
            InvalidateVisual();
            Refresh();
        }
    }

    private bool _seeThrough;

    public Thickness OpenSides
    {
        get => _openSides;
        set
        {
            _openSides = value;
            Refresh();
        }
    }

    private Thickness _openSides;

    public ScreenBackdrop? Backdrop
    {
        get => _backdrop;
        set
        {
            if (_backdrop != null)
            {
                _backdrop.Changed -= Refresh;
            }

            _backdrop = value;
            if (_backdrop != null)
            {
                _backdrop.Changed += Refresh;
            }

            Refresh();
        }
    }

    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }

    public double Bezel { get => (double)GetValue(BezelProperty); set => SetValue(BezelProperty, value); }

    public double Refraction { get => (double)GetValue(RefractionProperty); set => SetValue(RefractionProperty, value); }

    public double ColorSplit { get => (double)GetValue(ColorSplitProperty); set => SetValue(ColorSplitProperty, value); }

    public double Highlight { get => (double)GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    public double Frost { get => (double)GetValue(FrostProperty); set => SetValue(FrostProperty, value); }

    public double Saturation { get => (double)GetValue(SaturationProperty); set => SetValue(SaturationProperty, value); }

    public double Brightness { get => (double)GetValue(BrightnessProperty); set => SetValue(BrightnessProperty, value); }

    public string Model { get => (string)GetValue(ModelProperty); set => SetValue(ModelProperty, value); }

    public double Clarity { get => (double)GetValue(ClarityProperty); set => SetValue(ClarityProperty, value); }

    public double Tone { get => (double)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    public Thickness Inset { get => (Thickness)GetValue(InsetProperty); set => SetValue(InsetProperty, value); }

    public Color Tint { get => (Color)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    public Brush Fallback { get => (Brush)GetValue(FallbackProperty); set => SetValue(FallbackProperty, value); }

    public void UseThemeKeys()
    {
        SetResourceReference(BezelProperty, "GlassBezel");
        SetResourceReference(RefractionProperty, "GlassRefraction");
        SetResourceReference(ColorSplitProperty, "GlassColorSplit");
        SetResourceReference(HighlightProperty, "GlassHighlight");
        SetResourceReference(FrostProperty, "GlassFrost");
        SetResourceReference(TintProperty, "GlassTint");
        SetResourceReference(SaturationProperty, "GlassSaturation");
        SetResourceReference(BrightnessProperty, "GlassBrightness");
        SetResourceReference(ModelProperty, "GlassModel");
        SetResourceReference(ClarityProperty, "GlassClarity");
        SetResourceReference(ToneProperty, "GlassTone");
        SetResourceReference(FallbackProperty, "GlassFallback");
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        UpdateMargin();
    }

    private void UpdateMargin()
    {
        double spill = Spill;
        Thickness inset = Inset;
        Margin = new Thickness(inset.Left - spill, inset.Top - spill, inset.Right - spill, inset.Bottom - spill);
    }

    private double Spill => Plain ? 0 : Math.Ceiling(Refraction * 1.5 + Frost + 2);

    protected override void OnRender(DrawingContext dc)
    {
        double spill = Spill;
        var shape = new Rect(spill, spill, Math.Max(0, ActualWidth - 2 * spill), Math.Max(0, ActualHeight - 2 * spill));
        if (_seeThrough)
        {
            DrawLensoShade(dc, shape);
            return;
        }

        dc.DrawRectangle(NearlyClear, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawRoundedRectangle(Fallback, null, shape, CornerRadius, CornerRadius);
    }

    // The Lenso shader's light and shade when nothing is bent, blurred or tinted, as shapes over the real desktop: a faint shadow band
    // near the top, a glint along the bottom edge and a dark rim. Same numbers as the shader; what it adds and subtracts become faint white and black layers.
    private void DrawLensoShade(DrawingContext dc, Rect shape)
    {
        if (shape.Width <= 0 || shape.Height <= 0)
        {
            return;
        }

        double r = Math.Min(CornerRadius, Math.Min(shape.Width, shape.Height) / 2);
        // Windows passes clicks through fully clear pixels; the glass used to be opaque, so the card stays clickable everywhere.
        dc.DrawRoundedRectangle(NearlyClear, null, shape, r, r);

        var shadow = new GradientStopCollection();
        for (int i = 0; i <= 20; i++)
        {
            double t = i / 20.0;
            shadow.Add(new GradientStop(Color.FromScRgb((float)(6.5 / 255 * Math.Exp(-Math.Pow((t - 0.2) / 0.3, 2))), 0, 0, 0), t));
        }

        dc.DrawRoundedRectangle(Freeze(new LinearGradientBrush(shadow, 90)), null, shape, r, r);

        const double glint = 16;
        var light = new GradientStopCollection();
        for (int i = 0; i <= 16; i++)
        {
            double fromBottom = glint * (1 - i / 16.0);
            light.Add(new GradientStop(Color.FromScRgb((float)(26.0 / 255 * Math.Exp(-fromBottom / (10.0 / 3))), 1, 1, 1), i / 16.0));
        }

        var glintBrush = new LinearGradientBrush(light, new Point(0, shape.Bottom - glint), new Point(0, shape.Bottom)) { MappingMode = BrushMappingMode.Absolute };
        dc.DrawRoundedRectangle(Freeze(glintBrush), null, shape, r, r);

        // The shader darkens a one-unit band 0.25 to 1.25 inside the edge by up to 17.5% (a triangle averaging 8.7%): a one-unit line at 0.75 in, 8.7% black.
        var rim = new Pen(Freeze(new SolidColorBrush(Color.FromScRgb((float)(0.25 * (1 - 166.0 / 255)), 0, 0, 0))), 1);
        rim.Freeze();
        Rect inner = shape;
        inner.Inflate(-0.75, -0.75);
        double ri = Math.Max(0, r - 0.75);
        dc.DrawRoundedRectangle(null, rim, inner, ri, ri);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == RefractionProperty || e.Property == FrostProperty || e.Property == InsetProperty)
        {
            UpdateMargin();
        }

        if (e.Property == ModelProperty && _effect != null)
        {
            _effect.UseModel(Model ?? "");
        }

        if (e.Property.OwnerType == typeof(GlassPanel))
        {
            InvalidateVisual();
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_seeThrough || _effect == null || _backdrop == null || !IsVisible || PresentationSource.FromVisual(this) == null ||
            ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var video = _backdrop.Video;
        if (video == null && _backdrop.Bitmap == null)
        {
            return;
        }

        Point topLeft = PointToScreen(new Point(0, 0));
        Point bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        Int32Rect area = video is { } v ? new Int32Rect(v.Bounds.X, v.Bounds.Y, v.Bounds.Width, v.Bounds.Height) : _backdrop.Area;
        var element = new Rect(topLeft, bottomRight);
        var view = Rect.Intersect(element, new Rect(area.X, area.Y, area.Width, area.Height));
        if (view.IsEmpty || view.Width < 1 || view.Height < 1)
        {
            return;
        }

        var source = new Rect(view.X - area.X, view.Y - area.Y, view.Width, view.Height);
        Brush backdrop;
        if (video is { Root: FrameworkElement root })
        {
            // The video's own layout units (DIPs of its host window), not screen pixels.
            double scale = root.ActualWidth / area.Width;
            var viewbox = new Rect(source.X * scale, source.Y * scale, source.Width * scale, source.Height * scale);
            if (_video.Visual != root)
            {
                _video.Visual = root;
            }

            if (_video.Viewbox != viewbox)
            {
                _video.Viewbox = viewbox;
            }

            backdrop = _video;
        }
        else
        {
            _brush.ImageSource = _backdrop.Bitmap;
            _brush.Viewbox = source;
            backdrop = _brush;
        }

        if (!ReferenceEquals(_effect.Backdrop, backdrop))
        {
            _effect.Backdrop = backdrop;
        }

        Set(LiquidGlassEffect.MapProperty, new Point4D(
            (element.X - view.X) / view.Width, (element.Y - view.Y) / view.Height,
            element.Width / view.Width, element.Height / view.Height));

        double spill = Spill;
        if (Plain)
        {
            Set(LiquidGlassEffect.ElementProperty, new Point4D(ActualWidth, ActualHeight, 0, 0));
            Set(LiquidGlassEffect.ShapeProperty, new Point4D(ActualWidth, ActualHeight, 0, 1));
            Set(LiquidGlassEffect.OpticsProperty, default(Point4D));
            Set(LiquidGlassEffect.TintProperty, Colors.Transparent);
            Set(LiquidGlassEffect.GradeProperty, default(Point4D));
        }
        else
        {
            double reach = spill + Bezel + Refraction;
            double left = OpenSides.Left > 0 ? -reach : spill, top = OpenSides.Top > 0 ? -reach : spill;
            double right = OpenSides.Right > 0 ? ActualWidth + reach : ActualWidth - spill;
            double bottom = OpenSides.Bottom > 0 ? ActualHeight + reach : ActualHeight - spill;
            Set(LiquidGlassEffect.ShapeProperty, new Point4D(right - left, bottom - top, CornerRadius, Bezel));
            Set(LiquidGlassEffect.ElementProperty, new Point4D(ActualWidth, ActualHeight,
                (left + right - ActualWidth) / 2, (top + bottom - ActualHeight) / 2));
            Set(LiquidGlassEffect.OpticsProperty, new Point4D(Refraction, ColorSplit, Highlight, Frost));
            Set(LiquidGlassEffect.TintProperty, Tint);
            Set(LiquidGlassEffect.GradeProperty, Model == "Lenso" ? new Point4D(Clarity, Tone, 0, 0) : new Point4D(Saturation, Brightness, 0, 0));
        }
    }

    private void Set(DependencyProperty property, object value)
    {
        if (!Equals(_effect!.GetValue(property), value))
        {
            _effect.SetValue(property, value);
        }
    }

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static DependencyProperty Visual<T>(string name, T fallback) =>
        DependencyProperty.Register(name, typeof(T), typeof(GlassPanel), new FrameworkPropertyMetadata(fallback));
}
