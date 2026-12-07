using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace DesktopPlus.Wallpaper;

public enum VideoFlip { None, Horizontal, Vertical, Both }

// Pixel shader from Assets/VideoColor.ps (HLSL ps_2_0): c0.x = saturation, c0.y = vibrance.
internal sealed class VideoColorEffect : ShaderEffect
{
    private static readonly PixelShader Shader = new() { UriSource = new Uri("pack://application:,,,/Assets/VideoColor.ps") };

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(VideoColorEffect), 0);
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(Point), typeof(VideoColorEffect),
        new UIPropertyMetadata(new Point(1, 0), PixelShaderConstantCallback(0)));

    public VideoColorEffect()
    {
        PixelShader = Shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(ColorProperty);
    }

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    /// <summary>X is saturation (1 = unchanged), Y is vibrance (0 = unchanged).</summary>
    public Point Color { get => (Point)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
}
