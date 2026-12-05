using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace DuskBar.Glass;

/// <summary>
/// Refracts a captured backdrop through a rounded "slab" of glass: clear in the middle, bending light
/// strongly at the rim (where it pulls in what lies just outside the shape), with a slight color split,
/// a specular edge and a tint. The element's own content is only a fallback for GPUs without ps_3_0.
/// </summary>
internal sealed class LiquidGlassEffect : ShaderEffect
{
    private const string Hlsl = """
        sampler2D Input : register(s0);
        sampler2D Backdrop : register(s1);
        float4 Shape : register(c0);    // glass width, height, corner radius, bezel width (DIPs)
        float4 Map : register(c1);      // backdrop uv = Map.xy + panel uv * Map.zw
        float4 Optics : register(c2);   // refraction (DIPs), color split, highlight, frost (DIPs)
        float4 Tint : register(c3);     // rgb + strength in a
        float4 Element : register(c4);  // element width, height, glass center offset x, y (DIPs)

        float box(float2 p, float2 b, float r)
        {
            float2 q = abs(p) - b + r;
            return length(max(q, 0)) + min(max(q.x, q.y), 0) - r;
        }

        float3 sampleAt(float2 panelUv)
        {
            return tex2D(Backdrop, saturate(Map.xy + panelUv * Map.zw)).rgb;
        }

        float4 main(float2 uv : TEXCOORD) : COLOR
        {
            float2 size = Element.xy;
            float2 hs = Shape.xy * 0.5;
            float r = min(Shape.z, min(hs.x, hs.y));
            float2 p = uv * size - size * 0.5 - Element.zw;
            float d = box(p, hs, r);
            float alpha = saturate(0.5 - d);

            // Outward normal of the shape, and how deep into the bezel this pixel sits.
            float2 n = float2(box(p + float2(1, 0), hs, r) - box(p - float2(1, 0), hs, r),
                              box(p + float2(0, 1), hs, r) - box(p - float2(0, 1), hs, r));
            n = n / max(length(n), 0.0001);
            float depth = saturate(-d / max(Shape.w, 0.001));
            float rim = pow(1 - depth, 3);

            // Rim pixels look outward: the glass edge bends in what lies just beyond it.
            float2 bend = n * rim * Optics.x / size;
            float2 frost = Optics.w / size;
            float3 c;
            c.r = sampleAt(uv + bend * (1 + Optics.y)).r;
            c.g = sampleAt(uv + bend).g;
            c.b = sampleAt(uv + bend * (1 - Optics.y)).b;
            c = (c * 2
                 + sampleAt(uv + bend + float2(frost.x, 0)) + sampleAt(uv + bend - float2(frost.x, 0))
                 + sampleAt(uv + bend + float2(0, frost.y)) + sampleAt(uv + bend - float2(0, frost.y))) / 6;

            c = lerp(c, Tint.rgb, Tint.a);

            // Light from the top left: a bright specular edge there, a fainter one opposite.
            float facing = dot(n, normalize(float2(-0.6, -0.8)));
            float spec = (pow(saturate(facing), 3) + 0.35 * pow(saturate(-facing), 3)) * pow(1 - depth, 10);
            c += Optics.z * spec;

            return float4(saturate(c) * alpha, alpha);
        }
        """;

    private static PixelShader? _shader;

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(LiquidGlassEffect), 0);
    public static readonly DependencyProperty BackdropProperty = RegisterPixelShaderSamplerProperty(nameof(Backdrop), typeof(LiquidGlassEffect), 1);
    public static readonly DependencyProperty ShapeProperty = Constant(nameof(Shape), 0);
    public static readonly DependencyProperty MapProperty = Constant(nameof(Map), 1);
    public static readonly DependencyProperty OpticsProperty = Constant(nameof(Optics), 2);
    public static readonly DependencyProperty ElementProperty = Constant(nameof(Element), 4);
    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Color), typeof(LiquidGlassEffect), new UIPropertyMetadata(Colors.Transparent, PixelShaderConstantCallback(3)));

    /// <summary>Null when the shader can't run here (no ps_3_0 GPU, or the compiler failed).</summary>
    public static LiquidGlassEffect? TryCreate()
    {
        if (!RenderCapability.IsPixelShaderVersionSupported(3, 0))
        {
            return null;
        }

        try
        {
            _shader ??= Compile();
            return new LiquidGlassEffect();
        }
        catch (Exception ex)
        {
            Log.Error("Glass shader unavailable", ex);
            return null;
        }
    }

    private LiquidGlassEffect()
    {
        PixelShader = _shader;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(BackdropProperty);
        UpdateShaderValue(ShapeProperty);
        UpdateShaderValue(MapProperty);
        UpdateShaderValue(OpticsProperty);
        UpdateShaderValue(TintProperty);
        UpdateShaderValue(ElementProperty);
    }

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    public Brush Backdrop { get => (Brush)GetValue(BackdropProperty); set => SetValue(BackdropProperty, value); }

    public Point4D Shape { get => (Point4D)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    public Point4D Map { get => (Point4D)GetValue(MapProperty); set => SetValue(MapProperty, value); }

    public Point4D Optics { get => (Point4D)GetValue(OpticsProperty); set => SetValue(OpticsProperty, value); }

    public Point4D Element { get => (Point4D)GetValue(ElementProperty); set => SetValue(ElementProperty, value); }

    public Color Tint { get => (Color)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    private static DependencyProperty Constant(string name, int register) =>
        DependencyProperty.Register(name, typeof(Point4D), typeof(LiquidGlassEffect), new UIPropertyMetadata(default(Point4D), PixelShaderConstantCallback(register)));

    // Compiled at startup with Windows' own d3dcompiler_47.dll, so the HLSL above is the only source.
    private static PixelShader Compile()
    {
        byte[] source = Encoding.ASCII.GetBytes(Hlsl);
        int hr = D3DCompile(source, (nuint)source.Length, "LiquidGlass", IntPtr.Zero, IntPtr.Zero, "main", "ps_3_0",
            OptimizationLevel3, 0, out ID3DBlob? code, out ID3DBlob? errors);
        if (hr < 0 || code == null)
        {
            string message = errors != null ? Marshal.PtrToStringAnsi(errors.GetBufferPointer(), (int)errors.GetBufferSize()) : "";
            throw new InvalidOperationException($"D3DCompile failed (0x{hr:X8}): {message}");
        }

        var bytes = new byte[(int)code.GetBufferSize()];
        Marshal.Copy(code.GetBufferPointer(), bytes, 0, bytes.Length);
        var shader = new PixelShader();
        shader.SetStreamSource(new MemoryStream(bytes));
        return shader;
    }

    private const uint OptimizationLevel3 = 1 << 15;

    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(byte[] srcData, nuint srcDataSize, string sourceName, IntPtr defines, IntPtr include,
        string entryPoint, string target, uint flags1, uint flags2, out ID3DBlob? code, out ID3DBlob? errorMsgs);

    [ComImport]
    [Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ID3DBlob
    {
        [PreserveSig]
        IntPtr GetBufferPointer();

        [PreserveSig]
        nuint GetBufferSize();
    }
}
