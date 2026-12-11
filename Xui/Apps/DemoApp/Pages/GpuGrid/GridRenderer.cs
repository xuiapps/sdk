using System.Runtime.InteropServices;
using Xui.GPU.Backends;
using Xui.GPU.Hardware;
using Xui.GPU.Shaders.Types;

namespace Xui.Apps.DemoApp.Pages.GpuGrid;

internal sealed class GridRenderer : IDisposable
{
    private IGpuResourceDevice? device;
    private IGpuTexture? texture;
    private IGpuVertexBuffer? buffer, headers;
    private IGpuVertexShader? vertex;
    private IGpuFragmentShader? fragment;
    private IGpuResourceCommandList? commands;
    private GpuPipelineDesc? pipeline;
    private GridGeometry? uploaded;

    internal void Render(IGpuResourceDevice next, IShaderBackend backend, IGpuRenderTarget target, GridAtlas atlas,
        GridGeometry geometry, float width, float height, float offsetX, float offsetY)
    {
        if (!ReferenceEquals(next, device))
        {
            Dispose();
            try
            {
                var source = GridShader.GenerateShaderSource(backend);
                vertex = next.CompileVertexShader(source, GridShader.GetVertexEntry(backend.Name));
                fragment = next.CompileFragmentShader(source, GridShader.GetFragmentEntry(backend.Name));
                texture = next.CreateSampledTexture(GridAtlas.Width, GridAtlas.Height, [atlas.Pixels]);
                commands = (IGpuResourceCommandList)next.CreateCommandList();
                pipeline = new() { VertexShader = vertex, FragmentShader = fragment, VertexComponents = [4],
                    PremultipliedAlpha = true, DepthTestEnabled = false, DepthWriteEnabled = false, CullMode = GpuCullMode.None };
                device = next;
            }
            catch { Dispose(); throw; }
        }
        if (!ReferenceEquals(uploaded, geometry))
        {
            var replacement = Upload(next, geometry.Sprites.Sprites);
            IGpuVertexBuffer newHeaders;
            try { newHeaders = Upload(next, geometry.Headers.Sprites); }
            catch { replacement.Dispose(); throw; }
            buffer?.Dispose(); buffer = replacement;
            headers?.Dispose(); headers = newHeaders;
            uploaded = geometry;
        }
        commands!.BeginRenderPass(target, Color4.White);
        commands.SetPipeline(pipeline!);
        commands.SetVertexBuffer(buffer!);
        commands.SetTexture(0, texture!, Sampler.LinearClamp);
        commands.SetConstantBuffer(new Float4(2 / width, -2 / height, -1 - 2 * offsetX / width, 1 + 2 * offsetY / height));
        commands.Draw(buffer!.VertexCount);
        commands.SetVertexBuffer(headers!);
        commands.SetConstantBuffer(new Float4(2 / width, -2 / height, -1 - 2 * offsetX / width, 1));
        commands.Draw(headers!.VertexCount);
        commands.EndRenderPass();
        commands.Commit();
    }

    private static IGpuVertexBuffer Upload(IGpuResourceDevice device, ReadOnlySpan<Xui.Core.Canvas.AtlasSprite> sprites)
    {
        var vertices = new GridShader.Vertex[checked(sprites.Length * 6)];
        int i = 0;
        foreach (var s in sprites)
        {
            var a = V(s.Left, s.Top, s.SourceLeft, s.SourceTop);
            var b = V(s.Right, s.Top, s.SourceRight, s.SourceTop);
            var c = V(s.Right, s.Bottom, s.SourceRight, s.SourceBottom);
            var d = V(s.Left, s.Bottom, s.SourceLeft, s.SourceBottom);
            vertices[i++] = a; vertices[i++] = b; vertices[i++] = c;
            vertices[i++] = a; vertices[i++] = c; vertices[i++] = d;
        }
        return device.CreateVertexBuffer(MemoryMarshal.AsBytes(vertices.AsSpan()), 16);
    }

    private static GridShader.Vertex V(float x, float y, uint u, uint v) =>
        new() { PositionUv = new(x, y, u / (float)GridAtlas.Width, v / (float)GridAtlas.Height) };

    public void Dispose()
    {
        commands?.Dispose(); commands = null;
        buffer?.Dispose(); buffer = null;
        headers?.Dispose(); headers = null;
        texture?.Dispose(); texture = null;
        vertex?.Dispose(); vertex = null;
        fragment?.Dispose(); fragment = null;
        pipeline = null; device = null; uploaded = null;
    }
}
