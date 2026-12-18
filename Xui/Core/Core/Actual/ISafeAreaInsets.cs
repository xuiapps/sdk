using System;
using Xui.Core.Math2D;

namespace Xui.Core.Actual;

/// <summary>Window-scoped system insets for controls on an edge-to-edge surface.</summary>
public interface ISafeAreaInsets
{
    /// <summary>Distances from the display edges to the safe area in logical pixels.</summary>
    Frame Insets { get; }

    /// <summary>Raised after the window safe area changes, even when the display size stays fixed.</summary>
    event Action? Changed;
}
