using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace DuskBar.Glass;

/// <summary>
/// A rounded slab of liquid glass over whatever is on screen behind it. Its look comes from theme keys
/// (see Black.xaml, "Glass"). <see cref="Plain"/> makes it a clear window onto the backdrop instead,
/// which is how floating themes look see-through without a layered window.
/// The element draws a margin beyond its layout slot so the rim can bend in what lies just outside.
/// </summary>
internal sealed class GlassPanel : FrameworkElement
{
    public static readonly DependencyProperty CornerRadiusProperty = Visual(nameof(CornerRadius), 0.0);
    public static readonly DependencyProperty BezelProperty = Visual(nameof(Bezel), 12.0);
    public static readonly DependencyProperty RefractionProperty = Visual(nameof(Refraction), 10.0);
    public static readonly DependencyProperty ColorSplitProperty = Visual(nameof(ColorSplit), 0.15);
    public static readonly DependencyProperty HighlightProperty = Visual(nameof(Highlight), 0.5);
    public static readonly DependencyProperty FrostProperty = Visual(nameof(Frost), 1.0);
    public static readonly DependencyProperty TintProperty = Visual(nameof(Tint), Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    public static readonly DependencyProperty FallbackProperty = Visual<Brush>(nameof(Fallback), Brushes.Black);

    private static readonly Brush NearlyClear = Freeze(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));

    private readonly LiquidGlassEffect? _effect = LiquidGlassEffect.TryCreate();
    private readonly ImageBrush _brush = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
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

    /// <summary>A clear view of the backdrop: no bending, tint or edge.</summary>
    public bool Plain { get; init; }

    /// <summary>
    /// Sides where the glass runs on past the element (a bar's screen-edge sides), so they show no rim.
    /// </summary>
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

    public Color Tint { get => (Color)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    /// <summary>Drawn instead when the GPU can't run the glass shader.</summary>
    public Brush Fallback { get => (Brush)GetValue(FallbackProperty); set => SetValue(FallbackProperty, value); }

    /// <summary>The theme keys that style glass, applied with <see cref="FrameworkElement.SetResourceReference"/>.</summary>
    public void UseThemeKeys()
    {
        SetResourceReference(BezelProperty, "GlassBezel");
        SetResourceReference(RefractionProperty, "GlassRefraction");
        SetResourceReference(ColorSplitProperty, "GlassColorSplit");
        SetResourceReference(HighlightProperty, "GlassHighlight");
        SetResourceReference(FrostProperty, "GlassFrost");
        SetResourceReference(TintProperty, "GlassTint");
        SetResourceReference(FallbackProperty, "GlassFallback");
    }

    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        Margin = new Thickness(-Spill);
    }

    private double Spill => Plain ? 0 : Math.Ceiling(Refraction * 1.5 + Frost + 2);

    protected override void OnRender(DrawingContext dc)
    {
        double spill = Spill;
        var shape = new Rect(spill, spill, Math.Max(0, ActualWidth - 2 * spill), Math.Max(0, ActualHeight - 2 * spill));

        // The shader only runs over what's drawn: cover the whole element so its uv spans the margin too.
        dc.DrawRectangle(NearlyClear, null, new Rect(0, 0, ActualWidth, ActualHeight));
        dc.DrawRoundedRectangle(Fallback, null, shape, CornerRadius, CornerRadius);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == RefractionProperty || e.Property == FrostProperty)
        {
            Margin = new Thickness(-Spill);
        }

        if (e.Property.OwnerType == typeof(GlassPanel))
        {
            InvalidateVisual();
            Refresh();
        }
    }

    /// <summary>Points the effect at the part of the backdrop under this element.</summary>
    private void Refresh()
    {
        if (_effect == null || _backdrop?.Bitmap is not { } bitmap || !IsVisible || PresentationSource.FromVisual(this) == null ||
            ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        Point topLeft = PointToScreen(new Point(0, 0));
        Point bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        Int32Rect area = _backdrop.Area;
        var element = new Rect(topLeft, bottomRight);
        var view = Rect.Intersect(element, new Rect(area.X, area.Y, area.Width, area.Height));
        if (view.IsEmpty || view.Width < 1 || view.Height < 1)
        {
            return;
        }

        _brush.ImageSource = bitmap;
        _brush.Viewbox = new Rect(view.X - area.X, view.Y - area.Y, view.Width, view.Height);

        // Element uv → brush uv, so the part clipped off-screen clamps to the screen's edge.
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
        }
        else
        {
            // Open sides push the glass edge far past the element, out of sight.
            double reach = spill + Bezel + Refraction;
            double left = OpenSides.Left > 0 ? -reach : spill, top = OpenSides.Top > 0 ? -reach : spill;
            double right = OpenSides.Right > 0 ? ActualWidth + reach : ActualWidth - spill;
            double bottom = OpenSides.Bottom > 0 ? ActualHeight + reach : ActualHeight - spill;
            Set(LiquidGlassEffect.ShapeProperty, new Point4D(right - left, bottom - top, CornerRadius, Bezel));
            Set(LiquidGlassEffect.ElementProperty, new Point4D(ActualWidth, ActualHeight,
                (left + right - ActualWidth) / 2, (top + bottom - ActualHeight) / 2));
            Set(LiquidGlassEffect.OpticsProperty, new Point4D(Refraction, ColorSplit, Highlight, Frost));
            Set(LiquidGlassEffect.TintProperty, Tint);
        }
    }

    // Layout runs often; only touch the effect when a value really changed.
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
