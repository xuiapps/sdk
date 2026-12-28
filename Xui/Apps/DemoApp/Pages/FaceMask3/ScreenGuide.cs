using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceScan;

namespace Xui.Apps.DemoApp.Pages.FaceMask3;

/// <summary>Landscape screen guides in head-local millimeters. The camera end hangs past the guide.</summary>
internal sealed class ScreenGuide
{
    internal readonly record struct Phone(string Name, int LongPixels, int ShortPixels, int CameraPixels, int Ppi)
    {
        internal float Width => (LongPixels - CameraPixels) * 25.4f / Ppi;
        internal float Height => ShortPixels * 25.4f / Ppi;
    }

    // One portrait top inset of 62 points at 3x, applied once along the landscape long axis.
    internal static readonly Phone ProMax = new("17 Pro Max", 2868, 1320, 62 * 3, 460);
    internal static readonly Phone Pro = new("17 Pro", 2622, 1206, 62 * 3, 460);
    internal const int DefaultDistance = 50;
    internal int Distance { get; }
    internal const float Inset = 3, Divider = 2;
    internal Vector3[] Outside { get; }
    internal Vector3[][] Openings { get; }

    internal int WebStart { get; }

    internal ScreenGuide(LensPlane lens, Phone phone, int distance = DefaultDistance)
    {
        Distance = distance;
        var center = lens.Origin + distance * lens.Normal;
        Vector3 Place(Vector2 p, int side) => center + side * p.X * lens.Across + p.Y * lens.Up;

        // Walk one half clockwise from the middle of the top edge, rounding
        // the temple. The nose relief belongs inside the housing.
        float x = phone.Width / 2, y = phone.Height / 2;
        var half = new List<Vector2>();
        void Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            for (int i = 0; i < 64; i++)
            {
                float t = i / 64f, s = 1 - t;
                half.Add(s * s * s * a + 3 * s * s * t * b + 3 * s * t * t * c + t * t * t * d);
            }
        }
        float shoulder = x - y;
        float handle = .8f * y;
        Cubic(new(0, y), new(shoulder / 3, y), new(2 * shoulder / 3, y), new(shoulder, y));
        Cubic(new(shoulder, y), new(shoulder + handle, y), new(x, handle), new(x, 0));
        Cubic(new(x, 0), new(x, -handle), new(shoulder + handle, -y), new(shoulder, -y));
        Cubic(new(shoulder, -y), new(2 * shoulder / 3, -y), new(shoulder / 3, -y), new(0, -y));
        half.Add(new(0, -y));
        Outside = [..half.Select(p => Place(p, 1)), ..half.Skip(1).SkipLast(1).Reverse().Select(p => Place(p, -1))];

        // Equal tangent fillets above and below the phone divider.
        const float web = Divider / 2, radius = 29;
        float top = y - Inset - radius, bottom = -top;
        var inner = new List<Vector2>();
        for (int i = 0; i < half.Count; i++)
        {
            var v = half[i];
            if (v.X < web + radius)
            {
                float a = v.X / (web + radius) * MathF.PI / 2;
                float h = radius * MathF.Sin(a);
                inner.Add(new(web + radius * (1 - MathF.Cos(a)), v.Y > 0 ? top + h : bottom - h));
            }
            else
            {
                var tangent = Vector2.Normalize(half[i + 1] - half[i - 1]);
                inner.Add(v + Inset * new Vector2(tangent.Y, -tangent.X));
            }
        }
        // Sample the divider too, so the mask can occlude part of it in profile.
        WebStart = inner.Count - 1;
        int steps = (int)MathF.Ceiling(top - bottom);
        for (int i = 1; i < steps; i++)
            inner.Add(new(web, float.Lerp(bottom, top, i / (float)steps)));
        Openings = [inner.Select(p => Place(p, -1)).ToArray(), inner.Select(p => Place(p, 1)).ToArray()];
    }
}
