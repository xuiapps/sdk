using System.Globalization;
using System.Numerics;
using Xunit;
using Xui.Physics.Box2D;

namespace Xui.Core.Tests.Physics;

public class ChainHullTests
{
    [Fact]
    public void RotatedCapsulesAndPolygonsMatchNativeAcrossGhostRegions()
    {
        using var r = new StreamReader(GetType().Assembly.GetManifestResourceStream("Box2D.ChainHullReference")!);
        int cases = 0;
        while (r.ReadLine() is { } line)
        {
            var f = Array.ConvertAll(line.Split(' '), s => float.Parse(s, CultureInfo.InvariantCulture));
            var center = new Vector2(.25f*f[2], .13f*f[3]);
            Vector2[] vertices = f[0] == 0 ? [new(-.35f,0), new(.35f,0)] :
                [new(-.35f,-.2f), new(.35f,-.2f), new(.35f,.2f), new(-.35f,.2f)];
            var xf = new Transform(center,.96f,.28f);
            for (int i = 0; i < vertices.Length; i++) vertices[i] = xf.Apply(vertices[i]);
            var edge = new ChainSegment(new(2,f[1]), new(1,0), new(-1,0), new(-2,f[1]));
            var m = edge.CollideHull(vertices,center,f[0] == 0 ? .17f : .06f);
            Assert.True(m.Count == f[4], line);
            Assert.InRange(Vector2.Distance(m.Normal, new(f[5],f[6])),0,.00002f);
            for (int i = 0; i < m.Count; i++)
            {
                var point = i == 0 ? m.First : m.Second;
                int j = 7+4*i;
                Assert.Equal((ushort)f[j],point.Id);
                Assert.InRange(Vector2.Distance(point.Point,new(f[j+1],f[j+2])),0,.00002f);
                Assert.InRange(MathF.Abs(point.Separation-f[j+3]),0,.00002f);
            }
            cases++;
        }
        Assert.Equal(312,cases);
    }
}
