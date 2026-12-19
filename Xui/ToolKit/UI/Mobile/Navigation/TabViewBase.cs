using Xui.Core.Animation;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.Core.UI.Input;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Xui.ToolKit.UI.Mobile.Navigation;

/// <summary>Shared motion and gesture handling for horizontally paged views.</summary>
public abstract class TabViewBase : ViewCollection
{
    private int pageIndex;
    private bool transitioning;
    private TimeSpan? transitionStart;
    private NFloat position, from;
    private static readonly TimeSpan TransitionDuration = TimeSpan.FromMilliseconds(180);
    private int pointerId = -1, resumeTarget;
    private bool dragging, paused;
    private Point pointerStart;
    private NFloat dragFrom, lastX, velocity;
    private long lastTick;
    private TimeProvider clock = TimeProvider.System;

    /// <summary>Number of available pages.</summary>
    public abstract int TabCount { get; }
    /// <summary>Selected tab or current animation destination.</summary>
    public int SelectedIndex => pageIndex;
    /// <summary>Continuous position measured in pages.</summary>
    public NFloat PagePosition => position;
    /// <summary>Whether the content is between pages or under direct manipulation.</summary>
    public bool IsMoving => dragging || transitioning || position != pageIndex;

    /// <summary>Override to exclude controls such as an overlay toolbar.</summary>
    protected virtual bool IsSwipeArea(Point point) => Frame.Contains(point);
    /// <summary>Update page input when a drag or transition starts or ends.</summary>
    protected abstract void OnMotionChanged(bool moving);
    /// <summary>Update the selected tab indicator.</summary>
    protected virtual void OnTabSelected(int index) { }
    /// <summary>Update the presentation of a fractional tab position.</summary>
    protected virtual void OnPositionChanged(NFloat value) { }
    /// <summary>Advance animations inside the visible pages.</summary>
    protected virtual void AnimatePages(TimeSpan previous, TimeSpan current) => base.AnimateCore(previous, current);

    /// <inheritdoc/>
    protected override void OnActivate()
    {
        base.OnActivate();
        clock = GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc/>
    protected override void OnDeactivate()
    {
        var pointer = pointerId;
        pointerId = -1;
        dragging = paused = false;
        FinishTransition();
        if (pointer >= 0) ReleasePointer(pointer);
        base.OnDeactivate();
    }

    /// <inheritdoc/>
    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        AnimatePages(previous, current);
        if (!transitioning) return;
        transitionStart ??= previous;
        var t = NFloat.Clamp((NFloat)((current - transitionStart.Value) / TransitionDuration), 0, 1);
        SetPosition(from + (pageIndex - from) * Easing.EaseInOutCubic(t));
        if (t < 1) RequestAnimationFrame();
        else FinishTransition();
    }

    /// <summary>Slide to a tab, retargeting any unfinished animation.</summary>
    public void SelectTab(int index) => SelectTab(index, animated: true);

    /// <summary>Select a page immediately when a parent navigation transition supplies the motion.</summary>
    public void SelectTab(int index, bool animated)
    {
        if ((uint)index >= (uint)TabCount) throw new ArgumentOutOfRangeException(nameof(index));
        if (dragging || (animated && index == pageIndex && transitioning)) return;
        paused = false;
        var oldIndex = pageIndex;
        pageIndex = index;
        if (index != oldIndex) OnTabSelected(index);
        from = position;
        transitionStart = null;
        transitioning = animated && position != index && (Flags & ViewFlags.Active) != 0 &&
            GetService(typeof(IDeviceInfo)) is not IDeviceInfo { PrefersReducedMotion: true };
        OnMotionChanged(true);
        if (transitioning) RequestAnimationFrame();
        else FinishTransition();
        InvalidateHitTest();
        InvalidateRender();
    }

    private void FinishTransition()
    {
        transitioning = false;
        SetPosition(pageIndex);
        OnMotionChanged(false);
        InvalidateHitTest();
        InvalidateRender();
    }

    private void SetPosition(NFloat value)
    {
        position = value;
        OnPositionChanged(value);
        InvalidateRender();
    }

    /// <inheritdoc/>
    public override void OnPointerEvent(ref PointerEventRef e, EventPhase phase)
    {
        var inPage = IsSwipeArea(e.State.Position);
        var edge = this.TryFindParent<NavigationView>(out var navigation) && navigation.CanGoBack
            ? navigation.BackSwipeEdgeWidth : 0;
        if (phase == EventPhase.Tunnel && e.Type == PointerEventType.Down && inPage && e.State.Position.X > Frame.Left + edge)
            e.PushPotentialGesture(this, PointerGestures.DragHorizontalTentative);
        if (phase != EventPhase.Bubble) return;

        if (e.Type == PointerEventType.Down && !dragging)
        {
            pointerId = -1;
            if (!inPage || e.State.Position.X <= Frame.Left + edge || !CanTakeDrag(e.PointerId)) return;
            pointerId = e.PointerId;
            pointerStart = e.State.Position;
            dragFrom = position;
            resumeTarget = pageIndex;
            lastX = pointerStart.X;
            lastTick = clock.GetTimestamp();
            velocity = 0;
            // A button already captured the tap in the tunnel. Let it retarget
            // the animation on release. Only a touch on the page pauses it.
            paused = transitioning && GetCapturedGesture(pointerId) is not ITap;
            if (paused) transitioning = false;
            return;
        }
        if (e.PointerId != pointerId) return;
        if (e.Type == PointerEventType.Move)
        {
            var delta = e.State.Position - pointerStart;
            if (!dragging)
            {
                var gesture = GetCapturedGesture(pointerId);
                if (gesture is ITap && NFloat.Abs(delta.X) <= PointerGestures.TapSlop &&
                    NFloat.Abs(delta.Y) <= PointerGestures.TapSlop) return;
                if (!CanTakeDrag(pointerId) || (NFloat.Abs(delta.Y) > PointerGestures.TapSlop && NFloat.Abs(delta.Y) > NFloat.Abs(delta.X)))
                {
                    pointerId = -1;
                    if (paused) SelectTab(resumeTarget);
                    return;
                }
                if (NFloat.Abs(delta.X) <= 6 || NFloat.Abs(delta.X) <= NFloat.Abs(delta.Y)) return;
                if (transitioning)
                {
                    dragFrom = position;
                    transitioning = false;
                }
                dragging = true;
                CapturePointer(pointerId, PointerGestures.Drag);
                OnMotionChanged(true);
                InvalidateHitTest();
            }
            UpdateDrag(e.State.Position);
        }
        else if (e.Type is PointerEventType.Up or PointerEventType.Cancel or PointerEventType.LostCapture)
        {
            var captured = dragging;
            var target = resumeTarget;
            if (dragging && e.Type == PointerEventType.Up)
            {
                UpdateDrag(e.State.Position);
                var recentVelocity = clock.GetElapsedTime(lastTick).TotalMilliseconds < 100 ? velocity : 0;
                var travelled = (position - dragFrom) * Frame.Width;
                if (NFloat.Abs(travelled) >= Frame.Width * 0.2f)
                    target = travelled > 0 ? NextPage : PreviousPage;
                else if (NFloat.Abs(travelled) >= 12 && NFloat.Abs(recentVelocity) >= 220)
                    target = recentVelocity < 0 ? NextPage : PreviousPage;
            }
            var pointer = pointerId;
            pointerId = -1;
            dragging = false;
            if (captured || paused) SelectTab(target);
            if (captured && e.Type != PointerEventType.LostCapture) ReleasePointer(pointer);
        }
    }

    // A drag starting mid-transition can settle at either visible page.
    // Clamp a last-moment flick back toward the first or last tab as well.
    private int PreviousPage => Math.Max(0, (int)NFloat.Ceiling(dragFrom) - 1);
    private int NextPage => Math.Min(TabCount - 1, (int)NFloat.Floor(dragFrom) + 1);

    private bool CanTakeDrag(int pointer) => GetCapturedGesture(pointer) is null or ITap or IDragVerticalTentative;

    private void UpdateDrag(Point point)
    {
        var now = clock.GetTimestamp();
        var elapsed = (NFloat)clock.GetElapsedTime(lastTick, now).TotalSeconds;
        if (point.X != lastX)
        {
            if (elapsed >= 0.001f) velocity = (point.X - lastX) / elapsed;
            lastX = point.X;
            lastTick = now;
        }
        var delta = (point.X - pointerStart.X) / NFloat.Max(1, Frame.Width);
        SetPosition(NFloat.Clamp(dragFrom - delta, PreviousPage, NextPage));
    }
}
