using Xui.Core.Math2D;

namespace Xui.Core.UI.Tests;

public class VirtualScrollContentTests
{
    [Fact]
    public void VirtualChildReceivesOffsetAndStaysViewportSizedAcrossExtentChanges()
    {
        var child = new VirtualChild();
        var scroll = new TestScroll { Content = child, Direction = ScrollDirection.Both };
        Rect viewport = (0, 0, 300, 400);
        scroll.Arrange(viewport, null!);
        scroll.MoveTo((500, 700));
        Assert.Equal(new Vector(500, 700), child.Offset);
        Assert.Equal(viewport, child.Frame);
        Assert.Equal(AffineTransform.Identity, ((TransformView)scroll[0]).Transform);

        child.Resize((420, 600));
        scroll.Arrange(viewport, null!);
        Assert.Equal(new Vector(120, 200), child.Offset);
        Assert.Equal(viewport, child.Frame);

        var replacement = new VirtualChild();
        scroll.Content = replacement;
        Assert.False(child.HasSizeListener);
        Assert.Equal(child.Offset, replacement.Offset);
        scroll.MoveTo((30, 40));
        Assert.Equal(new Vector(120, 200), child.Offset);
        Assert.Equal(new Vector(30, 40), replacement.Offset);
        scroll.Content = null;
        Assert.False(replacement.HasSizeListener);
    }

    private sealed class TestScroll : ScrollView
    {
        public void MoveTo(Vector position) => SetScrollOffset(position);
    }

    private sealed class VirtualChild : View, IScrollContent
    {
        public Size ContentSize { get; private set; } = (1000, 2000);
        public Vector Offset { get; set; }
        public event Action? ContentSizeChanges;
        public bool HasSizeListener => ContentSizeChanges is not null;
        public void Resize(Size size)
        {
            ContentSize = size;
            ContentSizeChanges?.Invoke();
        }
    }
}
