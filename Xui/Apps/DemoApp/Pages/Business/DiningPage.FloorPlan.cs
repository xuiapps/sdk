using Xui.Core.UI;
using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;
using static Xui.Apps.DemoApp.Pages.Business.Art;

namespace Xui.Apps.DemoApp.Pages.Business;

internal sealed partial class DiningPage
{
    private const uint Unavailable = 0xD5C8BCFF;
    private readonly record struct Spot(float X, int Y, int Seats, string Area);
    private static readonly Spot[] Tables =
    [
        new(.14f,69,2,"Window"), new(.38f,69,2,"Window"),
        new(.62f,69,2,"Window"), new(.86f,69,2,"Window"),
        new(.14f,125,4,"Dining room"), new(.43f,125,4,"Dining room"), new(.72f,125,4,"Dining room"),
        new(.27f,183,4,"Dining room"), new(.56f,183,4,"Dining room"), new(.85f,183,4,"Dining room"),
        new(.56f,243,4,"By the bar"), new(.85f,243,4,"By the bar")
    ];

    // Stable per service so revisiting a day never reshuffles occupied tables.
    private static readonly Lazy<int[][]> Occupied = new(CreateOccupancy);

    private static int[][] CreateOccupancy() =>
        Enumerable.Range(0, Places.Length * Days.Length * Times.Length).Select(slot =>
        {
            var random = new Random(42 + slot);
            var indices = Enumerable.Range(0,Tables.Length).ToArray();
            // Shuffle explicitly because the browser runtime lacks Random.Shuffle.
            for (int i = 0; i < indices.Length - 1; i++)
            {
                int j = random.Next(i, indices.Length);
                (indices[i], indices[j]) = (indices[j], indices[i]);
            }
            // 30% of twelve is 3.6. Round up in roughly six out of ten services.
            return indices[..(random.NextDouble() < .6 ? 4 : 3)];
        }).ToArray();

    private bool Available(int index)
    {
        int slot = (venue * Days.Length + day) * Times.Length + time;
        return hotel.reservations[day] == null && party + 1 <= Tables[index].Seats && !Occupied.Value[slot].Contains(index);
    }

    private sealed class FloorPlan : ViewCollection
    {
        public FloorPlan(DiningPage page, Action<int> select)
        {
            for (int i=0; i<Tables.Length; i++)
            {
                int index = i;
                Add(new Tile($"Dining.Table.{index+1}",48,(c,w)=>
                {
                    uint color = index == page.table ? Clay : page.Available(index) ? Ink : Unavailable;
                    bool pair = Tables[index].Seats == 2;
                    foreach (int side in new[]{-1,1})
                    {
                        Box(c,(22+side*21,17,4,14),2,color);
                        if (!pair) Box(c,(17,22+side*21,14,4),2,color);
                    }
                    Box(c,(8,8,32,32),pair ? 16 : 8,color);
                    Text(c,(index+1).ToString(),24,24,14,White,TextAlign.Center,true);
                },()=>select(index),Clay));
            }
        }

        protected override Size MeasureCore(Size available, IMeasureContext context)
        {
            for (int i=0; i<Count; i++) this[i].Measure((48,48),context);
            return (available.Width,280);
        }

        protected override void ArrangeCore(Rect rect, IMeasureContext context)
        {
            for (int i=0; i<Count; i++)
                this[i].Arrange((rect.X+rect.Width*Tables[i].X-24,rect.Y+Tables[i].Y-24,48,48),context);
        }

        protected override void RenderCore(IContext c)
        {
            c.Save();
            c.Translate(Frame.TopLeft);
            var w = Frame.Width;
            const uint wall = 0xCDB59EFF, glass = 0x78ADA9FF;
            Box(c,(0,3,w,273),16,wall);
            Box(c,(2,5,w-4,269),14,White);
            Box(c,(0,3,w,32),14,0xD9EFEBFF);
            Box(c,(0,18,w,16),0,0xD9EFEBFF);
            Text(c,"SEA",w/2,16,11,0x286F6BFF,TextAlign.Center,true);
            foreach (int side in new[]{-1,1})
            {
                var x = w/2 + side*50;
                Stroke(c,glass,1.5f,(x-12,17),(x-6,14),(x,17),(x+6,14),(x+12,17));
            }
            Stroke(c,glass,1,(0,31),(w,31));
            Stroke(c,glass,1,(0,35),(w,35));
            for (int i=1;i<4;i++) Stroke(c,glass,2,(w*i/4,30),(w*i/4,36));
            Box(c,(w/2-34,25,68,17),8,White);
            Text(c,"WINDOW",w/2,34,10,Muted,TextAlign.Center,true);

            // Entry on the right, with a counter and stools opposite.
            Box(c,(w-3,105,4,42),0,Paper);
            var bar = w*.36f;
            Box(c,(12,230,bar,32),10,wall);
            Box(c,(14,232,bar-4,28),8,Sand);
            Text(c,"BAR",12+bar/2,246,12,Muted,TextAlign.Center,true);
            for (int i=1;i<=4;i++) Oval(c,12+bar*i/5,221,5,5,wall);
            c.Restore();
            base.RenderCore(c);
        }
    }
}
