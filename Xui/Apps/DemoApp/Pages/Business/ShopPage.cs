using Xui.ToolKit.UI.Mobile.Navigation;
using Xui.Core.Abstract.Events;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using Xui.ToolKit.UI.Widgets;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;

namespace Xui.Apps.DemoApp.Pages.Business;

internal sealed class Drawing(int height, Action<IContext,NFloat> draw) : View
{
    protected override Size MeasureCore(Size available, IMeasureContext context) => (available.Width,height);
    protected override void RenderCore(IContext c)
    {
        c.Save(); c.Translate(Frame.TopLeft); draw(c,Frame.Width); c.Restore();
    }
}

internal sealed class Tile : RowButton
{
    private readonly int height;
    private readonly Action<IContext,NFloat> draw;
    public Tile(string id, int height, Action<IContext,NFloat> draw, Action click, uint ripple)
    {
        RippleColor = new(ripple);
        Id = id;
        CornerRadius = 14;
        this.height = height;
        this.draw = draw;
        Clicked = click;
    }
    public override bool Focusable => true;
    protected override void OnFocus() => InvalidateRender();
    protected override void OnBlur() => InvalidateRender();

    public override void OnKeyDown(ref KeyEventRef e)
    {
        if (e.Key is VirtualKey.Return or VirtualKey.Space)
        {
            if (!e.IsRepeat) Clicked?.Invoke();
            e.Handled = true;
        }
    }
    protected override Size MeasureCore(Size available, IMeasureContext context) => (available.Width,height);
    protected override Color RippleColor { get; }
    internal Frame FeedbackInset { get; init; }
    protected override Rect FeedbackBounds => Frame - FeedbackInset;
    protected override void RenderBackground(IContext c)
    {
        c.Save(); c.Translate(Frame.TopLeft); draw(c,Frame.Width);
        c.Restore();
        c.Save();
        var bounds = FeedbackBounds;
        var radius = CornerRadius ?? default;
        var opacity = NFloat.Max(IsHovered ? .05f : 0, FeedbackOpacity * .08f);
        if (opacity > 0)
        {
            c.SetFill(RippleColor with { Alpha = opacity });
            c.BeginPath(); c.RoundRect(bounds,radius); c.Fill();
        }
        if (IsFocused)
        {
            c.SetStroke(new Color(0x147456FF)); c.LineWidth = 2;
            c.BeginPath(); c.RoundRect(bounds.Expand(-1),radius - 1); c.Stroke();
        }
        c.Restore();
    }
}

// Equal-width buttons retain individual hit targets and keyboard focus.
internal sealed class Strip(int height, int gap) : ViewCollection
{
    private NFloat Cell(NFloat width) => (width-gap*(Count-1))/Count;
    protected override Size MeasureCore(Size available, IMeasureContext context)
    {
        for (int i=0; i<Count; i++) this[i].Measure((Cell(available.Width),height),context);
        return (available.Width,height);
    }
    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var w = Cell(rect.Width);
        for (int i=0; i<Count; i++) this[i].Arrange((rect.X+i*(w+gap),rect.Y,w,height),context);
    }
}

internal abstract class ShopPage(string prefix, uint paper, uint surface, uint ink, uint muted,
    uint accent, uint contrast) : PageHost
{
    private VerticalStack stack = null!;
    protected void Control(View control) => stack.Add(control);
    protected const uint White = 0xFFFFFFFF;

    protected void Start(string title, string caption, Action? back = null)
    {
        Clear();
        stack = new VerticalStack { Margin = (0,18,24,18) };
        Add(new ScrollView { Id = prefix+".Scroll", Content = stack });
        if (back != null && !this.TryFindParent<MobileNavigation>(out _))
            Tap("Back",44,(c,w) => Text(c,"‹   Back",1,22,16,ink,bold:true),back);
        Row(82,(c,w) =>
        {
            Text(c,caption,1,21,12,muted,bold:true);
            Text(c,title,0,52,w<310 ? 25 : 29,ink,bold:true);
        });
        Invalidate();
    }

    protected void Row(int height, Action<IContext,NFloat> draw) => stack.Add(new Drawing(height,draw));
    protected void Tap(string id, int height, Action<IContext,NFloat> draw, Action click, uint? ripple = null, Frame margin = default, int radius = 14) =>
        stack.Add(new Tile(prefix+"."+id,height,draw,click,ripple ?? ink) { Margin = margin, CornerRadius = radius });
    protected void Heading(string label, string hint = "") => Row(46,(c,w) =>
    {
        Text(c,label,0,23,17,ink,bold:true);
        Text(c,hint,w,23,12,muted,TextAlign.Right);
    });
    protected void Primary(string id, string label, Action click) =>
        Tap(id,50,(c,w) =>
        {
            Box(c,(0,0,w,50),16,accent);
            Text(c,label,w/2,25,16,contrast,TextAlign.Center,true);
        },click,contrast,margin: (4,0,6,0),radius: 16);

    protected void Group(string id, int count, int height, Action<IContext,NFloat,int> draw, Action<int> select, Frame margin = default, int radius = 14)
    {
        var strip = new Strip(height,7) { Margin = margin };
        for (int i=0; i<count; i++)
        {
            int index = i;
            strip.Add(new Tile($"{prefix}.{id}.{index}",height,(c,w) => draw(c,w,index),() => select(index),ink) { CornerRadius = radius });
        }
        stack.Add(strip);
    }

    protected void Choices(string id, string[] options, Func<int> selected, Action<int> select) =>
        Group(id,options.Length,44,(c,w,i) =>
        {
            bool active = selected()==i;
            Box(c,(0,0,w,44),14,active ? accent : surface);
            Text(c,options[i],w/2,22,w<90 ? 12 : 14,active ? contrast : ink,TextAlign.Center,true);
        },select,margin: (3,0,5,0));

    protected override Size MeasureCore(Size available, IMeasureContext context) =>
        this[0].Measure((NFloat.Min(available.Width,500),available.Height),context);

    protected override void ArrangeCore(Rect rect, IMeasureContext context)
    {
        var w = NFloat.Min(rect.Width,500);
        this[0].Arrange((rect.X+(rect.Width-w)/2,rect.Y,w,rect.Height),context);
    }
    protected override void RenderCore(IContext c)
    {
        c.SetFill(new Color(paper)); c.FillRect(Frame);
        base.RenderCore(c);
    }
}
