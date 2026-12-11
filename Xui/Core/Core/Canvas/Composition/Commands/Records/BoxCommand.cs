using System.Runtime.InteropServices;
using Xui.Core.Math2D;

namespace Xui.Core.Canvas.Composition.Commands.Records;

/// <summary>Box placement and its reusable decoration in the resource table.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct BoxCommand
{
    /// <summary>Operation discriminator.</summary>
    public CanvasOp Op;
    /// <summary>Outer border box in user coordinates.</summary>
    public Rect Bounds;
    /// <summary>Reference to the immutable decoration.</summary>
    public ResourceRef Decoration;

    /// <summary>Creates a box operation with the given bounds.</summary>
    public BoxCommand(Rect bounds) { Op = CanvasOp.Box; Bounds = bounds; Decoration = default; }
}
