using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.Core.Abstract.Events;

/// <summary>A platform magnification gesture, routed separately from scrolling and touch contacts.</summary>
public ref struct ZoomEventRef
{
    /// <summary>Incremental scale multiplier: 1 is unchanged, values above 1 zoom in.</summary>
    public NFloat ScaleFactor;

    /// <summary>The gesture anchor in window coordinates.</summary>
    public Point Position;

    /// <summary>Whether <see cref="Position"/> is available; otherwise routing uses the last mouse position.</summary>
    public bool HasPosition;

    /// <summary>The native gesture lifecycle, using the same flags as scrolling.</summary>
    public ScrollPhase Phase;

    /// <summary>Set to true to stop propagation to ancestor views.</summary>
    public bool Handled;
}
