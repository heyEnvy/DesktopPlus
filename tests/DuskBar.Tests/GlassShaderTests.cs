using DuskBar.Glass;

namespace DuskBar.Tests;

public class GlassShaderTests
{
    [Fact]
    public void Glass_shader_compiles_for_ps_3_0() => Assert.NotNull(LiquidGlassEffect.Compile());
}
