using Xui.Apps.DemoApp.Pages.Business;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using Xui.Core.UI;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;
using static Xui.Apps.DemoApp.Pages.Grove.GroveArt;

namespace Xui.Apps.DemoApp.Pages.Grove;

internal sealed partial class ClubView
{
    private sealed class ClubHeader : ViewCollection
    {
        private readonly Tile back;
        private readonly Tile? profile;

        public ClubHeader(ClubView? club = null)
        {
            back = new Tile("Back",44,(c,w) =>
            {
                Box(c,(0,3,w,38),19,Mint);
                Stroke(c,Pine,2,(w/2-17,17),(w/2-22,22),(w/2-17,27));
                Text(c,"Back",w/2+6,22,14,Pine,TextAlign.Center,true);
            }, () =>
            {
                if (this.TryFindParent<MobileNavigation>(out var navigation)) navigation.Pop();
            }, Pine) { CornerRadius = 19, FeedbackInset = (3,0,3,0) };
            Add(back);
            if (club == null) return;
            profile = new Tile("Grove.Profile",44,(c,w) =>
            {
                Box(c,(0,3,w,38),19,Mint);
                Text(c,club.Member.Name.Split(' ')[0],w/2-8,22,14,Pine,TextAlign.Center,true);
                Stroke(c,Pine,2,(w/2+14,20),(w/2+19,25),(w/2+24,20));
            }, () => club.Open(club.Profiles), Pine) { CornerRadius = 19, FeedbackInset = (3,0,3,0) };
            Add(profile);
        }

        private static NFloat Side(NFloat width) => NFloat.Clamp((width-200)/2,66,84);
        private static NFloat Inset(NFloat width) => width < 360 ? 8 : 16;

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            var size = new Size(Side(available.Width),44);
            back.Measure(size,context);
            profile?.Measure(size,context);
            return available;
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            var width = Side(rect.Width);
            var inset = Inset(rect.Width);
            var y = rect.Center.Y-22;
            back.Arrange((rect.Left+inset,y,width,44),context);
            profile?.Arrange((rect.Right-inset-width,y,width,44),context);
        }

        protected override void RenderCore(IContext c)
        {
            var center = Frame.Center;
            var space = Frame.Width - 2*(Side(Frame.Width)+Inset(Frame.Width)+6);
            const string title = "Grove Club";
            var size = NFloat.Min(21,space/7.6f);
            c.SetFont(new Font(size,"Inter",FontWeight.Bold));
            var textWidth = c.MeasureText(title).Size.Width;
            var radius = size*.65f;
            var x = center.X - (textWidth + 2*radius + 7)/2;
            Flower(c,x+radius,center.Y,radius,Pine,Orange);
            Text(c,title,x+2*radius+7,center.Y,size,Pine,bold:true);
            base.RenderCore(c);
        }
    }
}
