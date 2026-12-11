using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace DesktopPlus.Glass;

internal sealed class LiquidGlassEffect : ShaderEffect
{
    private const string Hlsl = """
        sampler2D Input : register(s0);
        sampler2D Backdrop : register(s1);
        float4 Shape : register(c0);
        float4 Map : register(c1);
        float4 Optics : register(c2);
        float4 Tint : register(c3);
        float4 Element : register(c4);
        float4 Grade : register(c5);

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

            float2 n = float2(box(p + float2(1, 0), hs, r) - box(p - float2(1, 0), hs, r),
                              box(p + float2(0, 1), hs, r) - box(p - float2(0, 1), hs, r));
            n = n / max(length(n), 0.0001);

            float k = 1 - saturate(-d / max(Shape.w, 0.001));
            float slope = min(k / sqrt(max(1 - k * k, 0.01)), 4);

            float2 bend = -n * (slope / 4) * Optics.x / size;
            float2 frost = Optics.w / size;
            float3 sharp;
            sharp.r = sampleAt(uv + bend * (1 + Optics.y)).r;
            sharp.g = sampleAt(uv + bend).g;
            sharp.b = sampleAt(uv + bend * (1 - Optics.y)).b;
            float3 blur = (sampleAt(uv + bend + float2(frost.x, frost.y)) + sampleAt(uv + bend - float2(frost.x, frost.y))
                         + sampleAt(uv + bend + float2(frost.x, -frost.y)) + sampleAt(uv + bend - float2(frost.x, -frost.y))) / 4;
            float3 c = lerp(blur, sharp, 0.35 + 0.4 * k);

            float lum = dot(c, float3(0.299, 0.587, 0.114));
            c = lerp(lum.xxx, c, 1 + Grade.x) * (1 + Grade.y);
            c = lerp(c, Tint.rgb, Tint.a);

            float3 normal = normalize(float3(n * slope, 1));
            float fresnel = pow(1 - normal.z, 3);
            c = lerp(c, float3(1, 1, 1), fresnel * 0.22 * Optics.z);

            float facing = dot(n, normalize(float2(-0.6, -0.8)));
            float lit = 0.35 + 0.65 * saturate(facing) + 0.25 * saturate(-facing);
            float stroke = saturate(1 - abs(d + 1.2) / 1.0);
            c += Optics.z * lit * (0.55 * stroke + 0.12 * pow(k, 6));

            return float4(saturate(c) * alpha, alpha);
        }
        """;

    private const string LensoHlsl = """
        sampler2D Input : register(s0);
        sampler2D Backdrop : register(s1);
        float4 Shape : register(c0);
        float4 Map : register(c1);
        float4 Optics : register(c2);
        float4 Tint : register(c3);
        float4 Element : register(c4);
        float4 Grade : register(c5);

        float3 sampleAt(float2 panelUv)
        {
            return tex2D(Backdrop, saturate(Map.xy + panelUv * Map.zw)).rgb;
        }

        float3 frosted(float2 uv, float2 radius)
        {
            float3 sum = 0;
            float total = 0;
            [unroll] for (int i = 0; i < 16; i++)
            {
                float f = sqrt((i + 0.5) / 16);
                float a = i * 2.39996;
                float w = exp(-2 * f * f);
                sum += sampleAt(uv + radius * f * float2(cos(a), sin(a))) * w;
                total += w;
            }

            return sum / total;
        }

        float curve9(float x, float a0, float a1, float a2, float a3, float a4, float a5, float a6, float a7, float a8)
        {
            float t = saturate(x) * 8;
            return a0 + (a1 - a0) * saturate(t) + (a2 - a1) * saturate(t - 1) + (a3 - a2) * saturate(t - 2) + (a4 - a3) * saturate(t - 3)
                 + (a5 - a4) * saturate(t - 4) + (a6 - a5) * saturate(t - 5) + (a7 - a6) * saturate(t - 6) + (a8 - a7) * saturate(t - 7);
        }

        float3 darkTone(float3 c)
        {
            float y = dot(c, float3(0.2126, 0.7152, 0.0722));
            float b = curve9(y, 32, 62, 89, 113, 134, 151, 166, 177, 185) / 255;
            float g = curve9(y, 1.27, 1.22, 1.18, 1.13, 1.08, 1.03, 0.98, 0.94, 0.89);
            float3 apple = saturate(b + (c - y) * g);
            float3 clear = saturate((saturate((c - 0.5) * 0.793 + 0.5) * 1.205));
            float yc = dot(clear, float3(0.2126, 0.7152, 0.0722));
            clear = saturate(yc + (clear - yc) * 1.117);
            return lerp(apple, clear, Grade.x);
        }

        float4 main(float2 uv : TEXCOORD) : COLOR
        {
            float2 size = Element.xy;
            float2 hs = Shape.xy * 0.5;
            float r = min(Shape.z, min(hs.x, hs.y));
            float2 p = uv * size - size * 0.5 - Element.zw;
            float2 q = abs(p) - (hs - r);
            float2 outside = max(q, 0);
            float lo = length(outside);
            float inside = r - (lo + min(max(q.x, q.y), 0));
            float2 normal = lo > 0 ? outside / lo * sign(p) : (q.x > q.y ? float2(sign(p.x), 0) : float2(0, sign(p.y)));

            float bezel = max(Shape.w, 0.001);
            float shift = 0;
            if (inside >= 0 && inside < bezel)
            {
                float t = max(0.001, inside / bezel);
                float surface = pow(1 - pow(1 - t, 4), 0.25);
                float incident = atan(pow(1 - t, 3) / pow(surface, 3));
                shift = tan(incident - asin(sin(incident) / 1.5)) * (Optics.x + surface * bezel);
            }

            float2 d = -normal * shift / size;
            float2 blur = Optics.w / size;
            float3 c;
            c.r = frosted(uv + d * (1 + Optics.y), blur).r;
            c.g = frosted(uv + d, blur).g;
            c.b = frosted(uv + d * (1 - Optics.y), blur).b;

            c = lerp(c, darkTone(c), Grade.y);
            c = lerp(c, Tint.rgb, Tint.a);

            float height = Shape.y;
            float y = p.y + hs.y;
            float shadow = 6.5 / 255 * exp(-pow((y / height - 0.2) / 0.3, 2));
            float reflection = 26.0 / 255 * exp(-(height - y) / (10.0 / 3));
            c = saturate(c - shadow + reflection);

            float edge = saturate(0.5 - abs(inside - 0.75));
            c *= 1 - edge * (1 - 166.0 / 255);

            float glint = pow(max(-normal.y, 0), 5);
            float reflected = pow(max(normal.y, 0), 5);
            float rim = exp(-pow((inside - 0.5) / 0.38, 2));
            float bloom = exp(-pow(inside / 0.22, 2));
            float light = saturate((rim * (0.015 + 0.25 * glint + 0.05 * reflected) + bloom * 0.02 * glint) * 0.8 * Optics.z);
            c = lerp(c, float3(1, 1, 1), light);

            float alpha = saturate(inside + 0.5);
            return float4(c * alpha, alpha);
        }
        """;

    // Prism warp, ported from charles-liquid-glass (MIT). Inside the bevel the sample point bends toward the
    // panel centre by k = refraction * t^3.593; red bends most, blue least, so the rim fans into a rainbow.
    private const string PrismHlsl = """
        sampler2D Input : register(s0);
        sampler2D Backdrop : register(s1);
        float4 Shape : register(c0);
        float4 Map : register(c1);
        float4 Optics : register(c2);
        float4 Tint : register(c3);
        float4 Element : register(c4);
        float4 Grade : register(c5);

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
            float2 q = abs(p) - (hs - r);
            float2 outside = max(q, 0);
            float lo = length(outside);
            float inside = r - (lo + min(max(q.x, q.y), 0));
            float alpha = saturate(inside + 0.5);

            float t = saturate(1 - inside / max(Shape.w, 0.001));
            float k = Optics.x * pow(t, 3.593);
        #ifdef CRYSTAL
            // Clear crystal: the middle is exactly true, the rim squeezes inward along its normal and only the rim is frosted.
            float2 aim = -(lo > 0 ? outside / lo * sign(p) : (q.x > q.y ? float2(sign(p.x), 0) : float2(0, sign(p.y))));
            float2 frost = Optics.w * t / size;
            // Uneven rim: bend strength and direction drift along the edge, fixed per position.
            float2 g = p / 21;
            float wob = sin(g.x * 1.7 + sin(g.y * 2.3)) + sin(g.y * 1.3 + sin(g.x * 2.9));
            k *= 1 + 0.3 * wob;
            aim += 0.35 * float2(sin(g.y * 2.1 + g.x), cos(g.x * 1.9 - g.y));
        #else
            float2 aim = -p / max(length(p), 0.001);
            float2 frost = Optics.w / size;
        #endif
            float2 bend = aim * k / size;
            float3 c;
            c.r = sampleAt(uv + bend * (1 + Optics.y)).r;
            c.g = sampleAt(uv + bend).g;
            c.b = sampleAt(uv + bend * (1 - Optics.y)).b;
            float3 soft = (sampleAt(uv + bend + frost) + sampleAt(uv + bend - frost)
                         + sampleAt(uv + bend + float2(frost.x, -frost.y)) + sampleAt(uv + bend - float2(frost.x, -frost.y))) / 4;
            c = lerp(soft, c, 0.55 + 0.45 * t);

            c = lerp(c, Tint.rgb, Tint.a);

            float edge = pow(saturate(1 - inside / 2.5), 2);
            float facing = dot(normalize(float2(-0.6, -0.8)), outside / max(lo, 0.001));
            c = saturate(c + Optics.z * edge * (0.25 + 0.35 * saturate(facing)));

        #ifdef CRYSTAL
            // The middle is exactly true, so only its tint is drawn and the real wallpaper shows through at full frame rate,
            // however slowly the backdrop refreshes. The bent rim fades in over the inner third of the bevel, where it bends under a pixel.
            float glass = saturate(t * 3);
            return lerp(float4(Tint.rgb * Tint.a, Tint.a), float4(c, 1), glass) * alpha;
        #else
            return float4(c * alpha, alpha);
        #endif
        }
        """;

    private static readonly Dictionary<string, PixelShader> Shaders = new();

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty(nameof(Input), typeof(LiquidGlassEffect), 0);
    public static readonly DependencyProperty BackdropProperty = RegisterPixelShaderSamplerProperty(nameof(Backdrop), typeof(LiquidGlassEffect), 1);
    public static readonly DependencyProperty ShapeProperty = Constant(nameof(Shape), 0);
    public static readonly DependencyProperty MapProperty = Constant(nameof(Map), 1);
    public static readonly DependencyProperty OpticsProperty = Constant(nameof(Optics), 2);
    public static readonly DependencyProperty ElementProperty = Constant(nameof(Element), 4);
    public static readonly DependencyProperty GradeProperty = Constant(nameof(Grade), 5);
    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Color), typeof(LiquidGlassEffect), new UIPropertyMetadata(Colors.Transparent, PixelShaderConstantCallback(3)));

    public static LiquidGlassEffect? TryCreate()
    {
        if (!RenderCapability.IsPixelShaderVersionSupported(3, 0))
        {
            return null;
        }

        try
        {
            ShaderFor("");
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
        PixelShader = ShaderFor("");
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(BackdropProperty);
        UpdateShaderValue(ShapeProperty);
        UpdateShaderValue(MapProperty);
        UpdateShaderValue(OpticsProperty);
        UpdateShaderValue(TintProperty);
        UpdateShaderValue(ElementProperty);
        UpdateShaderValue(GradeProperty);
    }

    public Brush Input { get => (Brush)GetValue(InputProperty); set => SetValue(InputProperty, value); }

    public Brush Backdrop { get => (Brush)GetValue(BackdropProperty); set => SetValue(BackdropProperty, value); }

    public Point4D Shape { get => (Point4D)GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }

    public Point4D Map { get => (Point4D)GetValue(MapProperty); set => SetValue(MapProperty, value); }

    public Point4D Optics { get => (Point4D)GetValue(OpticsProperty); set => SetValue(OpticsProperty, value); }

    public Point4D Element { get => (Point4D)GetValue(ElementProperty); set => SetValue(ElementProperty, value); }

    public Point4D Grade { get => (Point4D)GetValue(GradeProperty); set => SetValue(GradeProperty, value); }

    public Color Tint { get => (Color)GetValue(TintProperty); set => SetValue(TintProperty, value); }

    private static DependencyProperty Constant(string name, int register) =>
        DependencyProperty.Register(name, typeof(Point4D), typeof(LiquidGlassEffect), new UIPropertyMetadata(default(Point4D), PixelShaderConstantCallback(register)));

    public void UseModel(string model) => PixelShader = ShaderFor(model);

    public static PixelShader ShaderFor(string model)
    {
        string key = model is "Lenso" or "Prism" or "Crystal" ? model : "";
        if (!Shaders.TryGetValue(key, out PixelShader? shader))
        {
            shader = Compile(key switch { "Lenso" => LensoHlsl, "Prism" => PrismHlsl, "Crystal" => "#define CRYSTAL\n" + PrismHlsl, _ => Hlsl });
            Shaders[key] = shader;
        }

        return shader;
    }

    internal static PixelShader Compile(string hlsl)
    {
        byte[] source = Encoding.ASCII.GetBytes(hlsl);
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
