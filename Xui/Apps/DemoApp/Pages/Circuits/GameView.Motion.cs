using Xui.Core.Canvas;
using Xui.Core.Math2D;
using NFloat = System.Runtime.InteropServices.NFloat;

namespace Circuits;

public sealed partial class GameView
{
    readonly List<Point[]> guides = new(), paths = new(), preview = new();
    readonly List<Point> cut = new();
    bool flowing, pathsDirty = true;
    int[] degree = [];
    string readout = "";
    Point ghost, snapFrom;
    int snapSlot = -1;
    double clock, heat, snapTime, snapProgress;

    void Snap(int index)
    {
        snapFrom = ghost;
        snapSlot = index;
        snapTime = snapProgress = 0;
        RequestAnimationFrame();
    }

    protected override void OnActivate()
    {
        base.OnActivate();
        if (flowing || snapSlot >= 0 || heat > 0) RequestAnimationFrame();
    }

    static Point Mix(Point a, Point b, double t) =>
        P(D(a.X)+(D(b.X)-D(a.X))*t, D(a.Y)+(D(b.Y)-D(a.Y))*t);

    protected override void AnimateCore(TimeSpan previous, TimeSpan current)
    {
        double dt = Math.Clamp((current-previous).TotalSeconds, 0, .08);
        clock += dt;
        heat = Math.Clamp(heat + (res.Short ? 4 : -5)*dt, 0, 1);
        bool dragging = mode is Mode.Tool or Mode.Part;
        if (dragging)
            ghost = Mix(ghost, P(D(curPos.X),D(curPos.Y)-24), 1-Math.Exp(-24*dt));
        if (snapSlot >= 0)
        {
            snapTime += dt;
            snapProgress = 1-Math.Pow(Math.Max(0,1-snapTime/.19),3);
            ghost = Mix(snapFrom, SlotCenter(lv.Slots[snapSlot]), snapProgress);
            if (snapProgress >= 1) snapSlot = -1;
        }
        InvalidateRender();
        if (dragging || snapSlot >= 0 || flowing || heat > 0) RequestAnimationFrame();
    }

    Point[] ScreenPath(Wire wire) =>
        lv.Path(wire).Select(p => P(ox+p.X*scale,oy+p.Y*scale)).ToArray();

    void BuildPaths()
    {
        degree = new int[lv.Nodes.Count];
        foreach (var w in lv.Wires) { degree[w.A]++; degree[w.B]++; }
        foreach (var s in lv.Slots) { degree[s.A]++; degree[s.B]++; }
        pathsDirty = false;
        paths.Clear();
        guides.Clear();
        foreach (var wire in lv.Wires) paths.Add(ScreenPath(wire));
        // Show each neighbouring rail once. Diagonal drags preview the exact elbow.
        for (int a = 0; a < lv.Nodes.Count; a++)
            for (int b = a+1; b < lv.Nodes.Count; b++)
            {
                if (lv.Nodes[a].X != lv.Nodes[b].X && lv.Nodes[a].Y != lv.Nodes[b].Y) continue;
                if (lv.Wires.Any(w => (w.A == a && w.B == b) || (w.A == b && w.B == a))) continue;
                var hops = lv.Route(a,b);
                if (hops.Count == 1) guides.Add(ScreenPath(hops[0]));
            }
    }

    void ShowConnections()
    {
        guides.Clear();
        for (int i = 0; i < lv.Nodes.Count; i++)
            if (i != wireFrom)
                foreach (var hop in lv.Route(wireFrom,i)) guides.Add(ScreenPath(hop));
    }

    static void StrokePath(IContext g, IReadOnlyList<Point> path)
    {
        g.BeginPath();
        g.MoveTo(path[0]);
        for (int i = 1; i < path.Count; i++) g.LineTo(path[i]);
        g.Stroke();
    }

    void DrawRoutes(IContext g, double width)
    {
        g.SetStroke(new Color(0xCCD2D8FF));
        g.LineWidth = (NFloat)1.5;
        g.SetLineDash([5,6]);
        foreach (var path in guides) StrokePath(g,path);
        g.SetLineDash([]);
        for (int i = 0; i < paths.Count; i++)
        {
            double t = Math.Abs(res.WireFlow[i]) > .01 ? heat*(.9+.1*Math.Sin(clock*9)) : 0;
            g.LineWidth = (NFloat)(width + 1.6*t);
            g.SetStroke(t == 0 ? Ink : new Color((byte)(27+211*t),(byte)(42+17*t),(byte)(58+4*t),255));
            StrokePath(g,paths[i]);
        }
    }

    string Readout()
    {
        double source = 0;
        for (int i = 0; i < lv.Slots.Count; i++)
            if (lv.Slots[i].Part?.Kind == Kind.Battery)
                source = Math.Max(source,Math.Abs(res.Flow[i]));
        if (res.Short) return FormattableString.Invariant($"Short circuit!   I = {source:0.00} A   ·   Cut the bypass");
        if (flowing && levelIndex is 4 or 5 &&
            Math.Abs(Math.Abs(res.Flow[1])-Math.Abs(res.Flow[2])) < .001)
            return FormattableString.Invariant($"I = {source:0.00} A   ·   {Math.Abs(res.Flow[1]):0.00} A per lamp");
        if (lv.Slots.Count(s => s.Part?.Kind == Kind.Battery) > 1)
            return FormattableString.Invariant($"Largest battery current   I = {source:0.00} A");
        return FormattableString.Invariant($"I = {source:0.00} A   ·   More dots/sec means more current");
    }

    void DrawCurrent(IContext g)
    {
        if (!flowing) return;
        g.SetFill(res.Short ? new Color(0xFFEAC3C0) : new Color(0x80DFF7CE));
        for (int i = 0; i < paths.Count; i++)
            Stream(g,paths[i],res.WireFlow[i],0);
        for (int i = 0; i < lv.Slots.Count; i++)
        {
            var s = lv.Slots[i];
            if (s.Part == null || i == snapSlot) continue;
            bool load = s.Part.Kind is Kind.Resistor or Kind.Rheostat or Kind.Lamp;
            double drop = load ? Math.Abs(res.Volt[i]) : 0;
            Stream(g,[NodePos(s.A),NodePos(s.B)],Sim.DirectedFlow(s,res.Flow[i]),drop);
        }
    }

    // Frequency represents amperes. A slower transit packs dots closer together
    // without losing charge. Cap fault density to keep individual dots legible.
    void Stream(IContext g, ReadOnlySpan<Point> path, double amps, double drop)
    {
        if (Math.Abs(amps) < .001) return;
        double frequency = Math.Min(62,Math.Abs(amps)*11);
        double speed = (Math.Abs(amps) > 3 ? 245 : 154) / (1 + drop*.34);
        double spacing = speed/frequency;
        // A repeating pattern of small gaps avoids a stationary-looking stream
        // when the fault frequency is close to the display refresh rate.
        ReadOnlySpan<double> gaps = [1.35, .85, .8, 1.15, .85];
        int gap = 0;
        double distance = clock*speed % (spacing*gaps.Length) - spacing*gaps.Length;
        while (distance < 0) distance += spacing*gaps[gap++ % gaps.Length];
        for (int i = 1; i < path.Length; i++)
        {
            Point a = amps > 0 ? path[i-1] : path[^i];
            Point b = amps > 0 ? path[i] : path[^(i+1)];
            double length = Dist(a,b);
            for (; distance < length; distance += spacing*gaps[gap++ % gaps.Length])
            {
                var p = Mix(a,b,distance/length);
                Circle(g,D(p.X),D(p.Y),Math.Clamp(scale*.025,1.1,1.65));
                g.Fill();
            }
            distance -= length;
        }
    }

    bool Crossed(Point[] path)
    {
        static double Side(Point a, Point b, Point p) =>
            D(b.X-a.X)*D(p.Y-a.Y) - D(b.Y-a.Y)*D(p.X-a.X);
        for (int i = 1; i < cut.Count; i++)
            for (int j = 1; j < path.Length; j++)
            {
                var a = cut[i-1]; var b = cut[i];
                var c = path[j-1]; var d = path[j];
                if (Side(a,b,c)*Side(a,b,d) < 0 && Side(c,d,a)*Side(c,d,b) < 0) return true;
                if (SegDist(a,c,d) <= 2 || SegDist(b,c,d) <= 2 ||
                    SegDist(c,a,b) <= 2 || SegDist(d,a,b) <= 2) return true;
            }
        return false;
    }

    void DrawCut(IContext g)
    {
        g.SetStroke(Bad);
        g.LineWidth = 2;
        g.SetLineDash([6,5]);
        StrokePath(g,cut);
        g.SetLineDash([]);
        var tip = cut[^1];
        g.Save();
        g.Translate((tip.X,tip.Y));
        if (cut.Count > 1)
        {
            var d = tip-cut[^2];
            g.Rotate(NFloat.Atan2(d.Y,d.X));
        }
        g.SetFill(Paper);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Circle(g,-10,sign*6,4); g.Fill(); g.Stroke();
            Line(g,(-7,sign*4),(13,-sign*6));
        }
        g.Restore();
    }
}
