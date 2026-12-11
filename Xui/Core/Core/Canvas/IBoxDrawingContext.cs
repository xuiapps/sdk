using Xui.Core.Math2D;

namespace Xui.Core.Canvas;

/// <summary>Paints a rectangular element's backgrounds and solid border as one operation.</summary>
/// <example>
/// <code>
/// var panel = new BoxDecoration(
///     new CornerRadius(24, 6, 18, 0),
///     new BoxBorder(new(4, Colors.Blue), default, default, new(8, Colors.Red)),
///     new BoxBackground(icon, BackgroundBox.PaddingBox, (12, 12, 24, 24)),
///     new BoxBackground(Colors.White));
/// context.DrawBox(bounds, panel);
/// </code>
/// </example>
public interface IBoxDrawingContext : IPathDrawingContext, IStateContext, IPenContext, IImageDrawingContext
{
    /// <summary>Draws in the current transform, clip and opacity. Restores drawing state and clears the current path.</summary>
    void DrawBox(Rect bounds, BoxDecoration decoration) => BoxPainter.Draw(this, bounds, decoration);
}

/// <summary>A solid border side. Width is measured inward from the border box, in canvas units.</summary>
public readonly record struct BoxBorderSide(nfloat Width, Color Color);

/// <summary>Independent sides in CSS order. A transparent side still contributes to the inner geometry.</summary>
public readonly record struct BoxBorder(BoxBorderSide Top, BoxBorderSide Right, BoxBorderSide Bottom, BoxBorderSide Left)
{
    /// <summary>Uses the same side on all four edges.</summary>
    public BoxBorder(BoxBorderSide side) : this(side, side, side, side) { }
}

/// <summary>The outer border edge or the rounded inner edge of the border.</summary>
public enum BackgroundBox
{
    /// <summary>Extends to the outside of the border.</summary>
    BorderBox,
    /// <summary>Ends at the inside of the border.</summary>
    PaddingBox
}

/// <summary>A solid colour, or one scaled image. Destination is relative to the selected box's origin;
/// by default the image fills that box. Both are clipped to the selected rounded edge.</summary>
public readonly record struct BoxBackground
{
    /// <summary>Solid layer colour.</summary>
    public Color Color { get; }
    /// <summary>Image to draw, if this is an image layer.</summary>
    public IImage? Image { get; }
    /// <summary>Optional image placement relative to the selected box.</summary>
    public Rect? Destination { get; }
    /// <summary>Rounded edge used for clipping and placement.</summary>
    public BackgroundBox Clip { get; }

    /// <summary>Creates a solid background.</summary>
    public BoxBackground(Color color, BackgroundBox clip = BackgroundBox.BorderBox)
        => (Color, Clip) = (color, clip);

    /// <summary>Creates a single scaled image background.</summary>
    public BoxBackground(IImage image, BackgroundBox clip = BackgroundBox.BorderBox, Rect? destination = null)
        => (Image, Clip, Destination) = (image ?? throw new ArgumentNullException(nameof(image)), clip, destination);
}

/// <summary>Reusable decoration with circular outer corner radii. Layers are listed front to back,
/// as in CSS. The border paints above all layers. Image resources are borrowed from the caller.</summary>
public sealed class BoxDecoration(CornerRadius radius, BoxBorder border, params ReadOnlySpan<BoxBackground> backgrounds)
{
    private readonly BoxBackground[] backgrounds = backgrounds.ToArray();
    /// <summary>Outer radii in top-left, top-right, bottom-right, bottom-left order.</summary>
    public CornerRadius Radius { get; } = radius;
    /// <summary>Solid borders painted after the backgrounds.</summary>
    public BoxBorder Border { get; } = border;
    /// <summary>Layers ordered from front to back.</summary>
    public ReadOnlySpan<BoxBackground> Backgrounds => backgrounds;
}
