using DesktopPlus.Glass;

namespace DesktopPlus.Tests;

public class GlassShaderTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Lenso")]
    public void Glass_shaders_compile_for_ps_3_0(string model) => Assert.NotNull(LiquidGlassEffect.ShaderFor(model));
}
