using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Design;
using Xui.ToolKit.UI.Drawing;

namespace Xui.ToolKit.UI.Widgets;

/// <summary>
/// A card container that uses design system tokens for background, outline, shape, and padding.
/// By default uses Surface colors. Set <see cref="Role"/> to use a specific color group.
/// </summary>
public class Card : View, IDesignSystemChangeNotifications
{
    private View? content;

    private Color backgroundColor => group?.Container ?? designSystem.Current?.Colors.Surface.Background ?? default;
    private Color outlineColor => group?.Background ?? designSystem.Current?.Colors.OutlineVariant ?? default;
    private CornerRadius cornerRadius => designSystem.Current?.Shape.Large ?? default;
    private nfloat padding => designSystem.Current?.Spacing.Passive.L ?? 0;
    private nfloat? paddingOverride;
    private bool clipContent;
    private nfloat shadowExtent;
    private Color shadowColor = new(0f, 0f, 0f, 0.12f);
    private readonly DesignSystemCache designSystem = new();

    private ColorGroup? group => designSystem.Current is not { } ds ? null : Role switch
    {
        ColorRole.Secondary => ds.Colors.Secondary,
        ColorRole.Tertiary => ds.Colors.Tertiary,
        ColorRole.Warning => ds.Colors.Warning,
        ColorRole.Error => ds.Colors.Error,
        ColorRole.Neutral => ds.Colors.Neutral,
        null => null,
        _ => ds.Colors.Primary,
    };

    /// <summary>Content inset. Null uses the design system spacing; zero allows content to reach the card edges.</summary>
    public nfloat? Padding
    {
        get => paddingOverride;
        set
        {
            if (value is { } inset && (!nfloat.IsFinite(inset) || inset < 0))
                throw new ArgumentOutOfRangeException(nameof(value));
            if (paddingOverride == value) return;
            paddingOverride = value;
            Invalidate();
        }
    }

    /// <summary>Clips content to the rounded card outline, useful for content that reaches the edges.</summary>
    public bool ClipContent
    {
        get => clipContent;
        set => SetViewRenderProperty(ref clipContent, value);
    }

    private nfloat ContentInset => paddingOverride ?? padding;

    /// <summary>Use a keyed native surface for this card's outline, shadow, and content.</summary>
    public bool UseCompositionGroup { get; set; }

    /// <summary>Outer shadow fade distance. Zero disables the shadow; layout size is unchanged.</summary>
    public nfloat ShadowExtent
    {
        get => shadowExtent;
        set
        {
            if (!nfloat.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            SetViewRenderProperty(ref shadowExtent, value);
        }
    }

    /// <summary>Color and opacity at the shadow's inner edge.</summary>
    public Color ShadowColor
    {
        get => shadowColor;
        set => SetViewRenderProperty(ref shadowColor, value);
    }

    /// <inheritdoc/>
    public override Rect CullingFrame
    {
        get
        {
            var extent = shadowColor.Alpha > 0 ? shadowExtent : 0;
            return new Rect(Frame.X - extent, Frame.Y - extent,
                Frame.Width + extent * 2, Frame.Height + extent * 2);
        }
    }

    /// <summary>The content view inside the card.</summary>
    public View? Content
    {
        get => content;
        set => this.SetProtectedChild(ref content, value);
    }

    /// <summary>
    /// When null, the card uses Surface colors. When set, uses the specified color group's
    /// Container/OnContainer as background/foreground.
    /// </summary>
    public ColorRole? Role { get; set; }

    /// <inheritdoc/>
    public override int Count => content is null ? 0 : 1;

    /// <inheritdoc/>
    public override View this[int index] =>
        index == 0 && content is not null ? content : throw new IndexOutOfRangeException();

    private void ApplyDesignSystem()
    {
        designSystem.Resolve(this, this);
    }

    /// <inheritdoc/>
    public void OnDesignTokenChange(DesignSystemChange changes)
    {
        if ((changes & (DesignSystemChange.Typography | DesignSystemChange.Spacing)) != 0)
            this.Invalidate();
        else if (changes != DesignSystemChange.None)
            this.InvalidateRender();
    }

    /// <inheritdoc/>
    protected override void OnDeactivate()
    {
        designSystem.Deactivate(this);
        base.OnDeactivate();
    }

    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        ApplyDesignSystem();
        var padding = ContentInset;
        if (content == null)
            return new Size(padding * 2, padding * 2);

        var inner = new Size(
            available.Width - padding * 2,
            available.Height - padding * 2
        );
        var childSize = content.Measure(inner, context);
        return new Size(
            childSize.Width + padding * 2,
            childSize.Height + padding * 2
        );
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        if (content == null) return;
        var padding = ContentInset;

        var inner = new Rect(
            this.Frame.X + padding,
            this.Frame.Y + padding,
            this.Frame.Width - padding * 2,
            this.Frame.Height - padding * 2
        );
        content.Arrange(inner, context);
    }

    /// <inheritdoc/>
    protected override void RenderCore(IContext context)
    {
        ApplyDesignSystem();
        var radius = cornerRadius;
        if (UseCompositionGroup && radius.TopLeft == radius.TopRight &&
            radius.TopLeft == radius.BottomLeft && radius.TopLeft == radius.BottomRight)
        {
            using var group = context.Group(new GroupOptions
            {
                Key = this, ViewBacking = true, Bounds = Frame, CornerRadius = radius.TopLeft,
                Background = backgroundColor, Border = new OutlineBorder(outlineColor, 1),
                Shadow = shadowExtent > 0 ? new OutlineShadow(shadowColor, shadowExtent / 2, (0, 2)) : null,
                ClipToBounds = clipContent, HasUpdates = RequiresRender(context), CacheWhenHidden = true,
            });
            // Record the entire card once, including content initially outside the viewport.
            if (group.NeedsRedraw && content is not null) RenderChild(context, content, Frame);
            return;
        }
        RoundedRectShadow.Draw(context, this.Frame, cornerRadius, shadowExtent, shadowColor);
        // Fill
        context.BeginPath();
        context.RoundRect(this.Frame, cornerRadius);
        context.SetFill(backgroundColor);
        context.Fill();

        // Outline
        context.BeginPath();
        context.RoundRect(this.Frame, cornerRadius);
        context.SetStroke(outlineColor);
        context.LineWidth = 1;
        context.Stroke();

        if (content != null && !clipContent)
            this.RenderChild(context, content);
        else if (content != null)
        {
            context.Save();
            try
            {
                context.BeginPath();
                context.RoundRect(this.Frame, cornerRadius);
                context.Clip();
                this.RenderChild(context, content);
            }
            finally { context.Restore(); }
        }
    }
}
