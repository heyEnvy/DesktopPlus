using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace DesktopPlus.Wallpaper;

public enum VideoFlip { None, Horizontal, Vertical, Both }

// Pixel shader from Assets/VideoColor.ps (HLSL ps_2_0): c0.x = saturation, c0.y = vibrance, c1.x = brightness, c1.y = contrast.
internal sealed class VideoColorEffect : ShaderEffect
{
    private static readonly PixelShader Shader = new() { UriSource = new Uri("pack://application:,,,/Assets/VideoColor.ps") };

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(VideoColorEffect), 0);
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Point), typeof(VideoColorEffect),
        new UIPropertyMetadata(new Point(1, 0), PixelShaderConstantCallback(0)));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(Point), typeof(VideoColorEffect),
        new UIPropertyMetadata(new Point(0, 1), PixelShaderConstantCallback(1)));

    public VideoColorEffect()
    {
        PixelShader = Shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(ColorProperty);
        UpdateShaderValue(ToneProperty);
    }

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    /// <summary>X is saturation (1 = unchanged), Y is vibrance (0 = unchanged).</summary>
    public Point Color { get => (Point)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }

    /// <summary>X is brightness (0 = unchanged, -1 to 1), Y is contrast (1 = unchanged).</summary>
    public Point Tone { get => (Point)GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
}
