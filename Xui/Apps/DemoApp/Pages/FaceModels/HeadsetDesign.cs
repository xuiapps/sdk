using System.Numerics;
using static Xui.Apps.DemoApp.Pages.FaceModels.FresnelPair;

namespace Xui.Apps.DemoApp.Pages.FaceModels;

/// <summary>One continuous print. The screen is parallel to both flat lens backs.
/// +Z is the build direction, toward the wearer. +Y points up the phone in landscape.</summary>
internal sealed class HeadsetDesign
{
    internal const float CaseWidth = 82.5f, CaseDepth = 12, DisplayGap = 33;
    internal const float Channel = CaseWidth + .6f, Slot = CaseDepth + .4f;
    internal const float Screen = 2 + Slot, Seat = Screen + DisplayGap;
    internal const float Support = Rim - .35f;
    private const int Eighth = Count / 8, Rows = 32;
    internal readonly HeadsetMesh Body = new();
    internal readonly HeadsetMesh Lenses;
    internal readonly float BackDistance;
    internal readonly HeadsetFit Fit;
    internal float Relief => BackDistance - Center - 12;
    internal float EyeHeight => Seat + BackDistance;

    // Each column goes from the opening, across the bearing land and rigid
    // retaining groove, up the wall and over the rounded skin contact.
    private sealed class Column
    {
        internal Vector2[] Lip = [];
        internal float[] Levels = [];
        internal Vector2 Outer;
        internal Vector3[] Cap = new Vector3[Rows + 1];
    }

    private static Column Profile(int i, float half)
    {
        float a = i * (MathF.Tau / Count), x = MathF.Cos(a), y = MathF.Sin(a);
        float s = Math.Abs(y);
        Vector2 At(float d) => new Vector2(half, 0) + Outline(i, d);
        // Keep the upper pocket deep enough to lift the opposite rim past its lip.
        // The mouths flare to admit the tilted lens. There are no moving parts.
        float catchAmount = Math.Clamp((s - .912f) / .04f, 0, 1);
        float groove = .35f + Math.Max(0, y) * 2.15f;
        // Leave room for an asymmetric nose beside the lower nasal quadrant.
        float nasal = x < 0 && y <= 0 ? Math.Clamp((.92f - s) / .09f, 0, 1) : 0;
        float opening = float.Lerp(.4f + 2.55f * s, .4f, nasal);
        float height = float.Lerp(1, y > 0 ? 4.65f : 3.25f, Math.Clamp((s - .6f) / .28f, 0, 1));
        height = float.Lerp(height, .45f, nasal);
        float lip = float.Lerp(groove, -.85f, catchAmount);
        Vector2 outside;
        if (x >= 0)
            outside = new(half + 35 * x, 36.5f * y);
        else if (i is >= 3 * Eighth and <= 5 * Eighth)
            outside = new(0, 36.5f * (4 * Eighth - i) / Eighth);
        else
            outside = new(half * (1 - Math.Abs(i - (y > 0 ? 2 : 6) * Eighth) / (float)Eighth), MathF.CopySign(36.5f, y));
        return new()
        {
            Outer = outside,
            Lip = [At(-Support), At(groove), At(groove), At(lip), At(lip), At(opening)],
            Levels = [0, 0, height, height + .18f, height + float.Lerp(1.65f, .4f, nasal), height + float.Lerp(2.45f, .6f, nasal)]
        };
    }

    internal HeadsetDesign(HeadsetFit fit, float extraRelief = 0)
    {
        Fit = fit;
        if (!(extraRelief >= 0 && extraRelief <= 10))
            throw new ArgumentOutOfRangeException(nameof(extraRelief));
        var sides = new List<Column[]>();
        // Keep a nominal 15 mm from an assumed 12 mm corneal apex to the crown.
        // Move the entire rigid optical assembly away if the nose needs more room.
        float distance = 12 + Center + 15;
        foreach (bool mirror in new[] { false, true })
        {
            var columns = Enumerable.Range(0, Count).Select(i => Profile(i, fit.HalfIpd)).ToArray();
            foreach (var column in columns)
            {
                for (int j = 0; j <= Rows; j++)
                {
                    float t = (float)j / Rows;
                    var p = Vector2.Lerp(column.Lip[^1], column.Outer, t);
                    float roll = Math.Max(0, 1 - t * 9);
                    if (column.Outer.X > 0)
                        roll += Math.Max(0, 1 - (1 - t) * 9);
                    float surface = fit.Contact(mirror ? new(-p.X, p.Y) : p) + .85f * roll * roll;
                    column.Cap[j] = new(p, surface);
                    distance = Math.Max(distance, surface - DisplayGap + 12);
                    if (j == 0)
                        distance = Math.Max(distance, surface + column.Levels[^1] + .8f);
                }
            }
            sides.Add(columns);
        }
        // Build after both sides have contributed to the common standoff.
        BackDistance = MathF.Ceiling(distance * 4) / 4 + extraRelief;
        if (BackDistance > 55)
            throw new InvalidDataException("Check the nose and eye positions in this scan.");
        Lenses = Model(fit.HalfIpd, Seat);
        for (int k = 0; k < sides.Count; k++)
        {
            Body.Mirror = k == 1;
            var side = sides[k];
            for (int i = 0; i < Count; i++)
            {
                int j = (i + 1) % Count;
                ScreenBand(i, side[i], side[j]);
                Socket(Body, side[i], side[j], Seat);
                Contact(side[i], side[j]);
            }
        }
        Body.Verify();
    }

    private static void Socket(HeadsetMesh mesh, Column a, Column b, float z)
    {
        for (int k = 1; k < a.Lip.Length; k++)
            mesh.Quad(new(a.Lip[k], z + a.Levels[k]), new(b.Lip[k], z + b.Levels[k]),
                new(b.Lip[k - 1], z + b.Levels[k - 1]), new(a.Lip[k - 1], z + a.Levels[k - 1]));
    }

    private static Vector3 Shoulder(Column column) => new(column.Outer,
        Screen + float.Lerp(10, 27, Math.Clamp((column.Outer.X - 17) / 12, 0, 1)));

    private void Contact(Column a, Column b)
    {
        Vector3 Point(Column col, int k)
        {
            var p = col.Cap[k];
            return p with { Z = EyeHeight - p.Z };
        }
        Body.Quad(Point(a, 0), Point(b, 0), new(b.Lip[^1], Seat + b.Levels[^1]), new(a.Lip[^1], Seat + a.Levels[^1]));
        for (int k = 1; k <= Rows; k++)
            Body.Quad(Point(a, k), Point(b, k), Point(b, k - 1), Point(a, k - 1));
        if (a.Outer.X != 0 || b.Outer.X != 0)
            Body.Quad(Shoulder(a), Shoulder(b), Point(b, Rows), Point(a, Rows));
    }

    // Small standalone seating gauge, using exactly the production groove.
    internal static HeadsetMesh Gauge()
    {
        var gauge = new HeadsetMesh();
        for (int i = 0; i < Count; i++)
        {
            var a = Profile(i, 0);
            var b = Profile((i + 1) % Count, 0);
            Socket(gauge, a, b, 2);
            var oa = Outline(i, 5);
            var ob = Outline(i + 1, 5);
            gauge.Quad(new(a.Lip[0], 0), new(b.Lip[0], 0), new(ob, 0), new(oa, 0));
            gauge.Quad(new(a.Lip[0], 2), new(b.Lip[0], 2), new(b.Lip[0], 0), new(a.Lip[0], 0));
            gauge.Quad(new(oa, 0), new(ob, 0), new(ob, 2 + b.Levels[^1]), new(oa, 2 + a.Levels[^1]));
            gauge.Quad(new(oa, 2 + a.Levels[^1]), new(ob, 2 + b.Levels[^1]),
                new(b.Lip[^1], 2 + b.Levels[^1]), new(a.Lip[^1], 2 + a.Levels[^1]));
        }
        gauge.Verify();
        return gauge;
    }

    private static Vector2 ScreenPoint(int i, float t)
    {
        float near = 1.15f * (1 - t), far = 66 + t * 2.5f, h = float.Lerp(38.75f, 44, t);
        int k = Math.Min(i, Count - i);
        float y = k < Eighth ? (float)k / Eighth : k <= 3 * Eighth ? 1 : (4 * Eighth - k) / (float)Eighth;
        float x = float.Lerp(far, near, Math.Clamp((k - Eighth) / (2f * Eighth), 0, 1));
        return new(x, i > Count / 2 ? -y * h : y * h);
    }

    private void ScreenBand(int i, Column a, Column b)
    {
        int j = (i + 1) % Count;
        var u = ScreenPoint(i, 0);
        var v = ScreenPoint(j, 0);
        var p = ScreenPoint(i, 1);
        var q = ScreenPoint(j, 1);
        Vector3 U = new(u, Screen), V = new(v, Screen), P = new(p, Screen), Q = new(q, Screen);
        // Expand the display opening away from the back of the lenses.
        Vector3 Throat(Vector2 aperture) => new(aperture, Screen + float.Lerp(10, 27, Math.Clamp((aperture.X - 22) / 12, 0, 1)));
        var c = Throat(a.Lip[0]);
        var d = Throat(b.Lip[0]);
        Body.Quad(new(a.Lip[0], Seat), new(b.Lip[0], Seat), d, c);
        Body.Quad(c, d, V, U);
        bool seam = p.X == 0 && q.X == 0;
        if (seam)
        {
            // End the divider at the inner rail edges. The outer rail walls
            // already continue across the midline, with no internal faces.
            Body.Quad(U, V, new(0, Channel / 2 * (4 * Eighth - j) / Eighth, Screen),
                new(0, Channel / 2 * (4 * Eighth - i) / Eighth, Screen));
            return;
        }
        Body.Quad(P, Q, Shoulder(b), Shoulder(a));
        bool top = i >= Eighth && i < 3 * Eighth, bottom = i >= 5 * Eighth && i < 7 * Eighth;
        Vector3 Split(Vector2 inner, Vector2 outer)
        {
            float x = outer.X > 56 ? float.Lerp(inner.X, outer.X, (Channel / 2 - 38.75f) / (44 - 38.75f)) : outer.X;
            return new(x, MathF.CopySign(Channel / 2, outer.Y), Screen);
        }
        if (!top && !bottom)
        {
            if (i == Eighth - 1)
            {
                var m = Split(v, q);
                Body.Triangle(U, V, m);
                Body.Triangle(U, m, Q);
                Body.Triangle(U, Q, P);
            }
            else if (i == 7 * Eighth)
            {
                var m = Split(u, p);
                Body.Triangle(V, Q, P);
                Body.Triangle(V, P, m);
                Body.Triangle(V, m, U);
            }
            else
                Body.Quad(U, V, Q, P);
            return;
        }
        // Open ends let a long case overhang. Short return lips leave the
        // camera island clear when the phone slides in bottom-end first.
        float sign = top ? 1 : -1;
        Vector3 At(float x, float y, float z) => new(x, sign * y, z);
        var m1 = Split(u, p);
        var m2 = Split(v, q);
        Body.Quad(U, V, m2, m1);
        int k = top ? 3 * Eighth - i : i - 5 * Eighth + 1;
        const int length = 52, tab = 26;
        if (k > length)
        { Body.Quad(m1, m2, Q, P); return; }
        void Strip(float y, float z, float yy, float zz) =>
            Body.Quad(At(p.X, y, z), At(q.X, y, z), At(q.X, yy, zz), At(p.X, yy, zz));
        const float h = Channel / 2;
        Strip(h, Screen, h, 2);
        if (k <= tab)
        {
            Strip(h, 2, 37.5f, 2);
            Strip(37.5f, 2, 37.5f, 0);
            Strip(37.5f, 0, h, 0);
        }
        else
            Strip(h, 2, h, 0);
        Strip(h, 0, 44, 0);
        Strip(44, 0, 44, 2);
        Strip(44, 2, 44, Screen);
        float end = Math.Max(p.X, q.X);
        void Close(float y, float yy, float z, float zz)
        {
            if (bottom)
                (y, yy) = (yy, y);
            Body.Quad(At(end, y, z), At(end, yy, z), At(end, yy, zz), At(end, y, zz));
        }
        if (k == tab)
            Close(37.5f, h, 0, 2);
        if (k == length)
        { Close(h, 44, 0, 2); Close(h, 44, 2, Screen); }
    }
}
