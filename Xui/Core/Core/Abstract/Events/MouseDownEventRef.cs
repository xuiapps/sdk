using Xui.Core.Canvas;
using Xui.Core.Math2D;

namespace Xui.Core.Abstract.Events;

/// <summary>
/// Represents a platform-level input event indicating that a mouse button
/// was pressed at a given position.
/// </summary>
/// <remarks>
/// This event is dispatched by the <c>Actual</c> window and forwarded
/// to the <c>Abstract</c> layer for routing through the view hierarchy.
/// It may be used to initiate focus, dragging, selection, or other pointer interactions.
/// </remarks>
public ref struct MouseDownEventRef
{
    /// <summary>
    /// The position of the mouse pointer at the time of the event,
    /// in logical window coordinates.
    /// </summary>
    public Point Position;

    /// <summary>Normalized device pressure, from 0 to 1, when HasPressure is true.</summary>
    public System.Runtime.InteropServices.NFloat Pressure;

    /// <summary>Whether the source supplied a real pressure measurement.</summary>
    public bool HasPressure;

    /// <summary>
    /// The mouse button that was pressed.
    /// </summary>
    public MouseButton Button;

    /// <summary>
    /// Optional text measure context for hit-testing text positions.
    /// May be null on platforms that do not provide one.
    /// </summary>
    public ITextMeasureContext? TextMeasure;
}
