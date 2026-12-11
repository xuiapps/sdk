using System;
using Xui.Core.Math2D;

namespace Xui.Core.UI;

/// <summary>A viewport-sized child that realizes its own visible content inside a ScrollView.</summary>
public interface IScrollContent
{
    /// <summary>The full logical extent, in layout points.</summary>
    Size ContentSize { get; }

    /// <summary>Raised after ContentSize changes so the host can schedule layout.</summary>
    event Action? ContentSizeChanges;

    /// <summary>The viewport origin supplied by the host, including elastic overscroll.
    /// Store the value and invalidate the affected layout or drawing phases.</summary>
    Vector Offset { get; set; }
}
