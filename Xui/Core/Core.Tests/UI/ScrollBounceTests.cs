using Xui.Core.Abstract.Events;
using Xui.Core.Animation;
using Xui.Core.Canvas;
using Xui.Core.DI;
using Xui.Core.Math2D;
using Xui.Core.UI.Input;

namespace Xui.Core.UI.Tests;

public class ScrollBounceTests
{
    [Theory]
    [InlineData(DevicePlatform.iOS, true)]
    [InlineData(DevicePlatform.MacOS, true)]
    [InlineData(DevicePlatform.Windows, false)]
    [InlineData(DevicePlatform.Android, true)]
    [InlineData(DevicePlatform.Browser, false)]
    public void PullResistsAndReturnsOnTouchPlatforms(DevicePlatform platform, bool bounces)
    {
        var view = Create(platform);
        Pointer(view, PointerEventType.Down, (100, 100));
        Pointer(view, PointerEventType.Move, (100, 300));
        var pulled = Translation(view).Y;
        if (bounces) Assert.InRange((double)pulled, 1, 199);
        else Assert.Equal((nfloat)0, pulled);
        // Layout during the gesture preserves its displacement.
        view.Arrange((0, 0, 300, 400), null!);
        Assert.Equal(pulled, Translation(view).Y);
        view.Clock.Milliseconds += 200; // Pause before releasing: no fling velocity.
        Pointer(view, PointerEventType.Up, (100, 300));
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
        if (bounces) Assert.InRange((double)Translation(view).Y, 0.01, (double)pulled - 0.01);
        view.Animate(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));
        Assert.Equal((nfloat)0, Translation(view).Y);
    }

    [Theory]
    [InlineData(DevicePlatform.iOS)]
    [InlineData(DevicePlatform.Android)]
    public void ReducedMotionUsesClampedEdges(DevicePlatform platform)
    {
        var view = Create(platform, reducedMotion: true);
        Pointer(view, PointerEventType.Down, (100, 100));
        Pointer(view, PointerEventType.Move, (100, 300));
        Assert.Equal((nfloat)0, Translation(view).Y);
    }

    [Theory]
    [InlineData(DevicePlatform.iOS)]
    [InlineData(DevicePlatform.Android)]
    public void InterruptedReboundResumesWithoutJumpAndCancellationSettles(DevicePlatform platform)
    {
        var view = Create(platform);
        Pointer(view, PointerEventType.Down, (100, 100));
        Pointer(view, PointerEventType.Move, (100, 300));
        Pointer(view, PointerEventType.Up, (100, 300));
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(60));
        var caught = Translation(view).Y;
        Pointer(view, PointerEventType.Down, (100, 100));
        view.Animate(TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(160));
        Assert.Equal(caught, Translation(view).Y);
        Pointer(view, PointerEventType.Move, (100, 110));
        Assert.InRange((double)(Translation(view).Y - caught), 0, 10);
        Pointer(view, PointerEventType.Cancel, (100, 110));
        view.Animate(TimeSpan.FromMilliseconds(160), TimeSpan.FromMilliseconds(160));
        view.Animate(TimeSpan.FromMilliseconds(160), TimeSpan.FromSeconds(2));
        Assert.Equal((nfloat)0, Translation(view).Y);
    }

    [Theory]
    [InlineData(DevicePlatform.iOS)]
    [InlineData(DevicePlatform.Android)]
    public void HorizontalPullAndReversalHaveNoAccumulatedResistance(DevicePlatform platform)
    {
        var view = Create(platform);
        view.Direction = ScrollDirection.Horizontal;
        view.Content = new FixedView((800, 400));
        view.Arrange((0, 0, 300, 400), null!);
        Pointer(view, PointerEventType.Down, (100, 100));
        Pointer(view, PointerEventType.Move, (200, 100));
        Pointer(view, PointerEventType.Move, (300, 100));
        Assert.InRange((double)Translation(view).X, 1, 199);
        Pointer(view, PointerEventType.Move, (100, 100));
        Assert.InRange((double)Translation(view).X, -0.0001, 0.0001);
        Pointer(view, PointerEventType.Move, (-500, 100));
        Assert.True(Translation(view).X < -500); // Far edge overscroll, too.
        Pointer(view, PointerEventType.Cancel, (-500, 100));
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.Equal((nfloat)(-500), Translation(view).X);
    }

    [Theory]
    [InlineData(DevicePlatform.iOS)]
    [InlineData(DevicePlatform.Android)]
    public void FlingCrossesEdgeThenSettlesAtTheExactLimit(DevicePlatform platform)
    {
        var view = Create(platform);
        Pointer(view, PointerEventType.Down, (100, 700));
        view.Clock.Milliseconds += 100;
        Pointer(view, PointerEventType.Move, (100, 200)); // 500px into a 600px range.
        Pointer(view, PointerEventType.Up, (100, 200));
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
        Assert.True(Translation(view).Y < -600);
        view.Animate(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(2));
        Assert.Equal((nfloat)(-600), Translation(view).Y);
    }

    [Fact]
    public void MacWheelOverscrollWaitsForQuietThenReturns()
    {
        var view = Create(DevicePlatform.MacOS);
        var wheel = new ScrollWheelEventRef { Delta = (0, 120) };
        view.OnScrollWheel(ref wheel);
        Assert.True(wheel.Handled);
        var pulled = Translation(view).Y;
        Assert.InRange((double)pulled, 0.01, 80);
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(40));
        Assert.Equal(pulled, Translation(view).Y);
        view.Animate(TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(100));
        view.Animate(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));
        Assert.Equal((nfloat)0, Translation(view).Y);
    }

    [Fact]
    public void MacTrackpadHoldsElasticPullUntilReleaseThenIgnoresMomentumTail()
    {
        var view = Create(DevicePlatform.MacOS);
        Wheel(view, (0, 120), ScrollPhase.Began);
        var pulled = view.ScrollOffset.Y;
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        view.Animate(TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.Equal(pulled, view.ScrollOffset.Y); // Fingers are still touching the trackpad.
        view.Arrange((0, 0, 300, 400), null!);
        Assert.Equal(pulled, view.ScrollOffset.Y); // Layout must preserve that held pull too.

        Wheel(view, (0, 0), ScrollPhase.Ended); // Native end events can have no delta.
        view.Animate(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        for (var i = 1; i <= 70; i++)
        {
            view.Clock.Milliseconds += 16;
            Wheel(view, (0, 12), momentum: i == 1 ? ScrollPhase.Began : ScrollPhase.Changed);
            view.Animate(TimeSpan.FromMilliseconds(1000 + (i - 1) * 16), TimeSpan.FromMilliseconds(1000 + i * 16));
        }
        Assert.Equal((nfloat)0, view.ScrollOffset.Y); // Settles while OS inertia is still arriving.
        Wheel(view, (0, -120), ScrollPhase.Began);
        Assert.Equal((nfloat)80, view.ScrollOffset.Y); // A new gesture immediately takes control.
    }

    [Theory]
    [InlineData(ScrollDirection.Vertical, false)]
    [InlineData(ScrollDirection.Vertical, true)]
    [InlineData(ScrollDirection.Horizontal, false)]
    [InlineData(ScrollDirection.Horizontal, true)]
    public void MacMomentumBouncesOnceAtEitherEdge(ScrollDirection direction, bool farEdge)
    {
        var view = Create(DevicePlatform.MacOS);
        view.Direction = direction;
        view.Content = new FixedView((800, 1000));
        view.Arrange((0, 0, 300, 400), null!);
        nfloat maximum = direction == ScrollDirection.Vertical ? 600 : 500;
        nfloat initial = farEdge ? maximum - 20 : 20;
        Vector Axis(nfloat delta) => direction == ScrollDirection.Vertical ? (0, delta) : (delta, 0);
        nfloat Offset() => direction == ScrollDirection.Vertical ? view.ScrollOffset.Y : view.ScrollOffset.X;
        Wheel(view, Axis(-initial * 1.5f), ScrollPhase.Began);
        Wheel(view, (0, 0), ScrollPhase.Ended);
        view.Clock.Milliseconds += 16;
        Wheel(view, Axis(farEdge ? -120 : 120), momentum: ScrollPhase.Began);
        Assert.True(farEdge ? Offset() > maximum : Offset() < 0);
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        for (var i = 1; i <= 70; i++)
        {
            view.Clock.Milliseconds += 16;
            Wheel(view, Axis(farEdge ? -12 : 12), momentum: ScrollPhase.Changed);
            view.Animate(TimeSpan.FromMilliseconds((i - 1) * 16), TimeSpan.FromMilliseconds(i * 16));
        }
        Assert.Equal(farEdge ? maximum : (nfloat)0, Offset());
        Wheel(view, (0, 0), momentum: ScrollPhase.Ended);
        Wheel(view, Axis(farEdge ? 120 : -120), ScrollPhase.Began);
        Assert.Equal(farEdge ? maximum - 80 : (nfloat)80, Offset());
    }

    [Fact]
    public void MacMomentumReboundsOneAxisWhileTheOtherKeepsScrolling()
    {
        var view = Create(DevicePlatform.MacOS);
        view.Direction = ScrollDirection.Both;
        view.Content = new FixedView((800, 1000));
        view.Arrange((0, 0, 300, 400), null!);
        Wheel(view, (0, -870), ScrollPhase.Began);
        Wheel(view, (0, 0), ScrollPhase.Ended);
        Wheel(view, (-1, -120), momentum: ScrollPhase.Began);
        view.Animate(TimeSpan.Zero, TimeSpan.Zero);
        for (var i = 1; i <= 70; i++)
        {
            view.Clock.Milliseconds += 16;
            Wheel(view, (-1, -12), momentum: ScrollPhase.Changed);
            view.Animate(TimeSpan.FromMilliseconds((i - 1) * 16), TimeSpan.FromMilliseconds(i * 16));
        }
        Assert.Equal((nfloat)600, view.ScrollOffset.Y);
        Assert.InRange((double)view.ScrollOffset.X, 47, 48);
    }

    [Fact]
    public void MacReducedMotionClampsNativeMomentum()
    {
        var view = Create(DevicePlatform.MacOS, reducedMotion: true);
        Wheel(view, (0, 120), momentum: ScrollPhase.Began);
        view.Animate(TimeSpan.Zero, TimeSpan.FromMilliseconds(50));
        Assert.Equal((nfloat)0, view.ScrollOffset.Y);
        Wheel(view, (0, 120), momentum: ScrollPhase.Changed);
        Assert.Equal((nfloat)0, view.ScrollOffset.Y);
    }

    private static void Wheel(ScrollView view, Vector delta, ScrollPhase phase = ScrollPhase.None, ScrollPhase momentum = ScrollPhase.None)
    {
        var e = new ScrollWheelEventRef { Delta = delta, Phase = phase, MomentumPhase = momentum };
        view.OnScrollWheel(ref e);
        Assert.True(e.Handled);
    }

    [Fact]
    public void SpringPreservesInitialVelocityAndDoesNotDependOnSamplingRate()
    {
        var start = TimeSpan.FromHours(3);
        var spring = new SpringMotionCurve(start, 0, 1200, 0);
        Assert.Equal((nfloat)0, spring[start]);
        Assert.Equal((nfloat)1200, spring.VelocityAt(start));
        Assert.True(spring[start + TimeSpan.FromMilliseconds(40)] > 0);
        for (var i = 0; i < 60; i++) _ = spring[start + TimeSpan.FromSeconds(i / 120.0)];
        var at120 = spring[start + TimeSpan.FromSeconds(0.5)];
        for (var i = 0; i < 30; i++) _ = spring[start + TimeSpan.FromSeconds(i / 60.0)];
        Assert.Equal(at120, spring[start + TimeSpan.FromSeconds(0.5)]);
        Assert.True(spring.IsComplete(start + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void AndroidPullIsMoreRestrainedAndOverlayDoesNotScroll()
    {
        var android = Create(DevicePlatform.Android);
        var apple = Create(DevicePlatform.iOS);
        var overlay = new FixedView((300, 400));
        android.Overlay = overlay;
        android.Arrange((0, 0, 300, 400), null!);
        var before = overlay.Frame;
        Vector notified = default;
        android.ScrollChanged += offset => notified = offset;
        foreach (var view in new[] { android, apple })
        {
            Pointer(view, PointerEventType.Down, (100, 100));
            Pointer(view, PointerEventType.Move, (100, 300));
        }
        Assert.True(Translation(android).Y < Translation(apple).Y);
        Assert.Equal(android.ScrollOffset, notified);
        Assert.Equal(before, overlay.Frame);
        Assert.Same(overlay, android[1]);
        Assert.Equal(2, android.Count);
    }

    private static TestScroll Create(DevicePlatform platform, bool reducedMotion = false)
    {
        var view = new TestScroll(new Device(platform, reducedMotion)) { Content = new FixedView((300, 1000)) };
        view.Arrange((0, 0, 300, 400), null!);
        return view;
    }
    private static Vector Translation(ScrollView view)
    {
        var transform = ((TransformView)view[0]).Transform;
        return (transform.Tx, transform.Ty);
    }
    private static void Pointer(ScrollView view, PointerEventType type, Point position)
    {
        var state = new PointerState(position, (1, 1), 1, 0, (0, 0), 0, 0, 0,
            PointerType.Touch, PointerButton.Left, PointerButtons.Left);
        var e = new PointerEventRef(type, 0, 0, true, state, [], []);
        view.OnPointerEvent(ref e, EventPhase.Bubble);
    }
    private sealed class TestScroll(IDeviceInfo device) : ScrollView
    {
        public ManualClock Clock { get; } = new();
        public override object? GetService(Type type) => type == typeof(IDeviceInfo) ? device
            : type == typeof(TimeProvider) ? Clock : base.GetService(type);
    }
    private sealed class ManualClock : TimeProvider
    {
        public long Milliseconds;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }
    private sealed class FixedView(Size size) : View
    {
        protected override Size MeasureCore(Size available, IMeasureContext context) => size;
    }
    private sealed class Device(DevicePlatform platform, bool reducedMotion) : IDeviceInfo
    {
        public event Action? Changed { add { } remove { } }
        public DevicePlatform Platform => platform;
        public DeviceFormFactor FormFactor => DeviceFormFactor.Mobile;
        public PointerModel PointerModel => PointerModel.Touch;
        public nfloat AccessibilityFontScale => 1;
        public bool PrefersReducedMotion => reducedMotion;
        public bool PrefersHighContrast => false;
        public ColorScheme ColorScheme => ColorScheme.Light;
    }
}
