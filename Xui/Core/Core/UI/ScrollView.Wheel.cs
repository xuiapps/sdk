using Xui.Core.Abstract.Events;
using Xui.Core.DI;

namespace Xui.Core.UI;

public partial class ScrollView
{
    private bool wheelGestureActive, wheelMomentumActive;
    private bool momentumBlockedX, momentumBlockedY;
    private long? lastWheelTick;

    /// <inheritdoc/>
    public override void OnScrollWheel(ref ScrollWheelEventRef e)
    {
        if (e.Handled || (activePointer != -1 && gestureMode == ScrollGestureMode.Scrolling)) return;
        activePointer = -1;
        elastic = SupportsBounce;
        bounceResistance = GetService(typeof(IDeviceInfo)) is IDeviceInfo { Platform: DevicePlatform.Android } ? 0.35f : 0.55f;
        clock = GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
        var deltaX = Direction != ScrollDirection.Vertical ? -e.Delta.X / 120f * 80f : 0;
        var deltaY = Direction != ScrollDirection.Horizontal ? -e.Delta.Y / 120f * 80f : 0;

        if (e.MomentumPhase != ScrollPhase.None)
        {
            HandleWheelMomentum(ref e, deltaX, deltaY);
            return;
        }

        if ((e.Phase & (ScrollPhase.Began | ScrollPhase.MayBegin)) != 0)
        {
            // A new finger contact catches an existing bounce without jumping.
            var catchingMotion = wheelGestureActive || wheelMomentumActive || springX.HasValue || springY.HasValue || returnX || returnY;
            StopWheelAnimation();
            ResetWheelSequence();
            wheelGestureActive = catchingMotion;
            e.Handled = catchingMotion;
        }

        var ended = (e.Phase & (ScrollPhase.Ended | ScrollPhase.Cancelled)) != 0;
        if (deltaX != 0 || deltaY != 0)
        {
            StopWheelAnimation();
            wheelMomentumActive = momentumBlockedX = momentumBlockedY = false;
            if (deltaX != 0) scrollOffsetX = DragOffset(scrollOffsetX, deltaX, MaxScrollOffsetX, viewportWidth);
            if (deltaY != 0) scrollOffsetY = DragOffset(scrollOffsetY, deltaY, MaxScrollOffsetY, viewportHeight);
            lastWheelTick = clock.GetTimestamp();
            wheelGestureActive = e.Phase != ScrollPhase.None;
            e.Handled = true;
            InvalidateScrollOffset();
            if (!wheelGestureActive)
            {
                // Legacy wheels have no end notification; retain the quiet-period fallback.
                wheelReturn = elastic;
                wheelReturnStart = null;
                QueueReturnToBounds();
            }
        }

        if (ended && wheelGestureActive)
        {
            wheelGestureActive = false;
            wheelReturn = false;
            // Momentum following a released elastic pull must not restart that pull.
            momentumBlockedX = scrollOffsetX < 0 || scrollOffsetX > MaxScrollOffsetX;
            momentumBlockedY = scrollOffsetY < 0 || scrollOffsetY > MaxScrollOffsetY;
            QueueReturnToBounds();
            e.Handled = true;
        }
    }

    private void HandleWheelMomentum(ref ScrollWheelEventRef e, nfloat deltaX, nfloat deltaY)
    {
        if (deltaX == 0 && deltaY == 0 && !wheelMomentumActive && !wheelGestureActive && !momentumBlockedX && !momentumBlockedY)
            return;

        if (!wheelMomentumActive || (e.MomentumPhase & ScrollPhase.Began) != 0)
        {
            wheelMomentumActive = true;
            wheelGestureActive = wheelReturn = false;
            flingCurveX = flingCurveY = null;
            momentumBlockedX = returnX || springX.HasValue || scrollOffsetX < 0 || scrollOffsetX > MaxScrollOffsetX;
            momentumBlockedY = returnY || springY.HasValue || scrollOffsetY < 0 || scrollOffsetY > MaxScrollOffsetY;
            if (momentumBlockedX && !springX.HasValue) returnX = elastic;
            if (momentumBlockedY && !springY.HasValue) returnY = elastic;
        }

        var elapsed = lastWheelTick is { } tick ? (nfloat)clock.GetElapsedTime(tick).TotalSeconds : 0;
        var interval = elapsed >= 0.001f && elapsed <= 0.1f ? elapsed : (nfloat)(1.0 / 60);
        lastWheelTick = clock.GetTimestamp();
        var oldX = scrollOffsetX;
        var oldY = scrollOffsetY;
        ApplyWheelMomentum(ref scrollOffsetX, deltaX, MaxScrollOffsetX, viewportWidth, interval,
            ref momentumBlockedX, ref returnX, ref pendingFlingVelocityX);
        ApplyWheelMomentum(ref scrollOffsetY, deltaY, MaxScrollOffsetY, viewportHeight, interval,
            ref momentumBlockedY, ref returnY, ref pendingFlingVelocityY);
        if (returnX || returnY) RequestAnimationFrame();
        if ((e.MomentumPhase & (ScrollPhase.Ended | ScrollPhase.Cancelled)) != 0)
            wheelMomentumActive = false;
        e.Handled = true;
        if (oldX != scrollOffsetX || oldY != scrollOffsetY) InvalidateScrollOffset();
    }

    private void ApplyWheelMomentum(ref nfloat offset, nfloat delta, nfloat maximum, nfloat viewport, nfloat interval,
        ref bool blocked, ref bool returning, ref nfloat? pendingVelocity)
    {
        if (blocked || delta == 0) return;
        var next = offset + delta;
        if (next >= 0 && next <= maximum)
        {
            offset = next;
            return;
        }

        // Hand this axis to the spring once. Consume the OS tail even after the
        // spring settles, while allowing the other axis to continue scrolling.
        blocked = true;
        offset = DragOffset(offset, delta, maximum, viewport);
        if (elastic)
        {
            pendingVelocity = delta / interval;
            returning = true;
        }
    }

    private void StopWheelAnimation()
    {
        flingCurveX = flingCurveY = null;
        pendingFlingVelocityX = pendingFlingVelocityY = null;
        springX = springY = null;
        returnX = returnY = wheelReturn = false;
        wheelReturnStart = null;
    }

    private void ResetWheelSequence()
    {
        wheelGestureActive = wheelMomentumActive = momentumBlockedX = momentumBlockedY = false;
        lastWheelTick = null;
    }
}
