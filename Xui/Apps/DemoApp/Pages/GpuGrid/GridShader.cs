using Xui.GPU.Shaders;
using Xui.GPU.Shaders.Attributes;
using Xui.GPU.Shaders.Intrinsics;
using Xui.GPU.Shaders.Types;

namespace Xui.Apps.DemoApp.Pages.GpuGrid;

[ShaderProgram]
public partial struct GridShader
{
    public struct Vertex { [Location(0)] public Float4 PositionUv; }
    public struct Varyings
    {
        [BuiltIn(BuiltIn.Position)] public Float4 Position;
        [Location(0)] public Float2 Uv;
    }
    public struct Bindings
    {
        public Float4 Camera;
        public Texture2D<Color4> Atlas;
        public Sampler Sampler;
    }
    [VertexShader]
    public struct VertexStage : IVertexShader<Vertex, Varyings, Bindings>
    {
        public Varyings Execute(Vertex input, in Bindings bindings) => new Varyings
        {
            Position = new Float4(input.PositionUv.X * bindings.Camera.X + bindings.Camera.Z,
                input.PositionUv.Y * bindings.Camera.Y + bindings.Camera.W, F32.Zero, F32.One),
            Uv = new Float2(input.PositionUv.Z, input.PositionUv.W)
        };
    }
    [FragmentShader]
    public struct FragmentStage : IFragmentShader<Varyings, FragmentOutput, Bindings>
    {
        public FragmentOutput Execute(Varyings input, in Bindings bindings) => new FragmentOutput
        { Color = Shader.SampleLevel(bindings.Atlas, bindings.Sampler, input.Uv, F32.Zero) };
    }
}
