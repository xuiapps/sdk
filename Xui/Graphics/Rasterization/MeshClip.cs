using System;
using System.Collections.Generic;
using Xui.Core.Math2D;
using Xui.Runtime.Software.Tessellate;

namespace Xui.Graphics.Rasterization;

/// <summary>A destination's cumulative clip, retaining individual colors at partially clipped pixels.</summary>
public sealed class MeshClip(int width, int height)
{
    internal int Width => width;
    internal int Height => height;
    internal ushort[]? Masks { get; private set; }
    internal Dictionary<int, byte[]> EdgeColors = new();

    public MeshClip Fork() => new(width, height) { Masks = Masks, EdgeColors = EdgeColors };

    public void Intersect(QuadraticFillMesh mesh, AffineTransform transform)
    {
        var next = new ushort[checked(width * height)];
        MeshRasterizer.SampleMask(mesh, transform, width, height, next);
        if (Masks is not null)
            for (int i = 0; i < next.Length; i++) next[i] &= Masks[i];
        Masks = next;
    }
}
