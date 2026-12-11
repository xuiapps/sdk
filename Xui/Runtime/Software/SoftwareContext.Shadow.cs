using System;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.Core.Math2D;

namespace Xui.Runtime.Software;

public partial class SoftwareContext
{
    // Integral of a unit Gaussian, tabulated over the shadow's finite filter support.
    private static readonly double[] gaussian = GaussianIntegral();
    private static double[] GaussianIntegral()
    {
        var table = new double[769];
        for (int i = 1; i < table.Length; i++)
        {
            double x = (i - 0.5) / 128 - 3;
            table[i] = table[i - 1] + Math.Exp(-0.5 * x * x);
        }
        double total = table[^1];
        for (int i = 1; i < table.Length; i++) table[i] /= total;
        return table;
    }

    private static double Integral(double x)
    {
        double index = (x + 3) * 128;
        if (index <= 0) return 0;
        if (index >= gaussian.Length - 1) return 1;
        int i = (int)index;
        return gaussian[i] + (index - i) * (gaussian[i + 1] - gaussian[i]);
    }

    private void DrawShadow(Rect bounds, nfloat radius, OutlineShadow shadow)
    {
        bounds.X += shadow.Offset.X;
        bounds.Y += shadow.Offset.Y;
        var sigma = shadow.Radius;
        if (sigma == 0)
        {
            FillPath(Rectangle(bounds, radius), FillRule.NonZero, new(shadow.Color, null));
            return;
        }
        var pad = 3 * sigma;
        var outer = new Rect(bounds.X - pad, bounds.Y - pad, bounds.Width + 2 * pad, bounds.Height + 2 * pad);
        var inverse = DeviceTransform.Inverse;
        double r = nfloat.Min(radius, nfloat.Min(bounds.Width, bounds.Height) / 2);
        FillPath(Rectangle(outer), FillRule.NonZero, new(default, pixel =>
        {
            var p = inverse * pixel;
            double x = p.X - bounds.X, y = p.Y - bounds.Y;
            double w = bounds.Width, h = bounds.Height, blur = sigma;
            double top = Math.Max(0, y - 3 * blur), bottom = Math.Min(h, y + 3 * blur);
            double alpha = 0;
            if (bottom > top)
            {
                // In the straight portion the two Gaussian integrals separate exactly.
                if (r == 0 || (top >= r && bottom <= h - r) || (x >= r + pad && x <= w - r - pad))
                    alpha = (Integral((w - x) / blur) - Integral(-x / blur)) *
                        (Integral((bottom - y) / blur) - Integral((top - y) / blur));
                else
                {
                    for (int i = 0; i < 12; i++)
                    {
                        double a = top + (bottom - top) * i / 12;
                        double b = top + (bottom - top) * (i + 1) / 12;
                        double mid = (a + b) / 2;
                        double dy = Math.Max(0, r - Math.Min(mid, h - mid));
                        double inset = r - Math.Sqrt(Math.Max(0, r * r - dy * dy));
                        alpha += (Integral((w - inset - x) / blur) - Integral((inset - x) / blur)) *
                            (Integral((b - y) / blur) - Integral((a - y) / blur));
                    }
                }
            }
            var color = shadow.Color;
            color.Alpha *= (nfloat)alpha;
            return color;
        }));
    }
}
