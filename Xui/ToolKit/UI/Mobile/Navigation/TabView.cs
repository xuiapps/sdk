using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;
using Xui.Core.UI;

namespace Xui.ToolKit.UI.Mobile.Navigation;

/// <summary>A horizontal pager. Pages are created on demand, so a drag shows both live views.</summary>
public sealed class TabView : TabViewBase
{
    private sealed class Slot(int index, TabView owner) : ViewCollection
    {
        public int Index => index;
        public override bool HitTest(Point point) => !owner.IsMoving && owner.SelectedIndex == index && base.HitTest(point);
        public View Page => this[0];
    }

    private readonly Func<int, View> create;
    private readonly View? footer;
    private readonly object viewport = new();
    private nfloat footerHeight;

    /// <summary>Build a pager with an optional fixed footer. Return an existing view to retain its scroll state.</summary>
    public TabView(int count, Func<int, View> create, View? footer = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        ArgumentNullException.ThrowIfNull(create);
        TabCount = count;
        this.create = create;
        this.footer = footer;
        if (footer != null) Add(footer);
        EnsurePage(0);
    }

    /// <inheritdoc/>
    public override int TabCount { get; }

    /// <summary>Called when a new tab is selected, by tap or swipe.</summary>
    public event Action<int>? SelectionChanged;

    private Slot? FindSlot(int index)
    {
        foreach (var child in children)
            if (child is Slot slot && slot.Index == index) return slot;
        return null;
    }

    private void EnsurePage(int index)
    {
        if (FindSlot(index) != null) return;
        var page = create(index);
        Add(new Slot(index, this) { Content = [page] });
    }

    /// <summary>The selected content, including during a transition to it.</summary>
    public View SelectedPage => FindSlot(SelectedIndex)?.Page
        ?? throw new InvalidOperationException("The selected tab has no attached page.");

    /// <inheritdoc/>
    protected override void OnTabSelected(int index)
    {
        EnsurePage(index);
        SelectionChanged?.Invoke(index);
    }

    /// <inheritdoc/>
    protected override void OnPositionChanged(nfloat value)
    {
        int left = (int)nfloat.Floor(value), right = (int)nfloat.Ceiling(value);
        for (int i = Count - 1; i >= 0; i--)
            if (this[i] is Slot slot && slot.Index != left && slot.Index != right && slot.Index != SelectedIndex)
            {
                Remove(slot);
                slot.Remove(slot.Page);
            }
        EnsurePage(left);
        if (left != right) EnsurePage(right);
        footer?.InvalidateRender();
    }

    /// <inheritdoc/>
    protected override void OnMotionChanged(bool moving) => InvalidateHitTest();

    /// <inheritdoc/>
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        footerHeight = footer?.Measure(available, context).Height ?? 0;
        var size = new Size(available.Width, nfloat.Max(0, available.Height - footerHeight));
        Size desired = default;
        foreach (var child in children)
            if (child is Slot) desired = Size.Max(desired, child.Measure(size, context));
        return desired + new Size(0, footerHeight);
    }

    /// <inheritdoc/>
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var body = new Rect(rect.X, rect.Y, rect.Width, nfloat.Max(0, rect.Height - footerHeight));
        foreach (var child in children)
            if (child is Slot) child.Arrange(body, context);
        footer?.Arrange((rect.X, body.Bottom, rect.Width, footerHeight), context);
    }

    /// <inheritdoc/>
    protected override void RenderCore(IContext context)
    {
        if (IsMoving)
        {
            // The footer is outside the viewport. Draw it before the backed page layers.
            if (footer != null) RenderChild(context, footer);
            using var clip = context.Group(new GroupOptions { Key = viewport, ViewBacking = true, Bounds = Frame, ClipToBounds = true });
            if (clip.NeedsRedraw)
                foreach (var child in children)
                {
                    if (child is not Slot slot) continue;
                    if (nfloat.Abs(slot.Index - PagePosition) >= 1) continue;
                    using var layer = context.Group(new GroupOptions
                    {
                        Key = slot, ViewBacking = true, Bounds = slot.Frame, ClipToBounds = true,
                        Transform = AffineTransform.Translate(((slot.Index - PagePosition) * Frame.Width, 0)),
                        HasUpdates = slot.RequiresRender(context)
                    });
                    if (layer.NeedsRedraw) RenderChild(context, slot);
                }
        }
        else
        {
            foreach (var child in children)
                if (child is Slot) RenderChild(context, child);
            if (footer != null) RenderChild(context, footer);
        }
    }
}
