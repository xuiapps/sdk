using System.Runtime.InteropServices;

namespace Xui.Core.Canvas.Composition.Commands.Records;

/// <summary>Reference to an owned snapshot of atlas geometry and its image handle.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct AtlasCommand
{
    /// <summary>Operation discriminator.</summary>
    public CanvasOp Op;
    /// <summary>Resource holding the image and sprite array.</summary>
    public ResourceRef Batch;
    /// <summary>Creates an atlas command.</summary>
    public AtlasCommand() { Op = CanvasOp.Atlas; Batch = default; }
}

internal sealed record AtlasContent(IImage Image, AtlasSpriteBatch Sprites);
