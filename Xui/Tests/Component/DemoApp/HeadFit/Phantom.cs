using System.Numerics;
using Xui.Apps.DemoApp.Pages.FaceModels;

namespace Xui.Tests.DemoApp.HeadFit;

/// <summary>Analytic phantom independent of the reconstruction chart. Includes
/// a displaced nose, a rectangular hole, view offsets and sparse flying pixels.</summary>
internal static class Phantom
{
    internal static float Z(float x, float y)
    {
        static float G(float a) => MathF.Exp(-a * a);
        float eye = Math.Abs(x) - 32;
        float center = 3 * Math.Clamp(-y / 35, 0, 1);
        float ridge = 9 + 12 * G((y + 22) / 17) + 22 * G((y + 36) / 10) - 5 * G((y - 5) / 7);
        return 12 - x * x / 215 - .002f * y * y
            + ridge * G((x - center) / 12)
            + 10 * G((y - 16) / 8) * G(eye / 25)
            - 7 * G(y / 10) * G(eye / 14)
            + 5 * G((y + 21) / 14) * G(eye / 26);
    }

    internal static FaceModel Create()
    {
        var frames = new FaceFrame[15];
        for (int i = 0; i < frames.Length; i++)
        {
            int side = i < 5 ? 0 : i < 10 ? 1 : -1;
            var camera = new Vector3(110 * side, side == 0 ? 35 : -40, side == 0 ? 200 : 165);
            var bias = new Vector3(side, -Math.Abs(side), 4 * Math.Abs(side));
            var random = new Random(100 + i);
            var points = new List<FaceSample>();
            void Sample(Vector3 p)
            {
                if (p.X is > -24 and < -13 && p.Y is > 40 and < 51)
                    return;
                float noise = (random.NextSingle() - .5f) * .8f + (random.Next(150) == 0 ? 11 : 0);
                points.Add(new(points.Count, p + bias + Vector3.Normalize(camera - p) * noise, 0));
            }
            for (float y = -58; y <= 73; y += .5f)
            {
                for (int j = -104; j <= 104; j++)
                {
                    float x = j * .5f;
                    if (side * x >= -32)
                        Sample(new(x, y, Z(x, y)));
                }
                if (side == 0)
                    continue;
                for (int j = 1; j <= 185; j++)
                {
                    float t = j / 185f;
                    float z = float.Lerp(Z(52 * side, y), -119, t);
                    float ear = 14 * MathF.Exp(-MathF.Pow((z + 96) / 13, 2) - MathF.Pow((y + 16) / 24, 2));
                    Sample(new(side * (52 + 24 * (1 - MathF.Exp(-6 * t)) + ear), y, z));
                }
            }
            frames[i] = new(1 + i, 1 + i, Matrix4x4.CreateTranslation(camera / 1000), Matrix4x4.Identity,
                new(32, 0, 0), new(-32, 0, 0), 640, 480, points.ToArray());
        }
        return new(DateTimeOffset.UnixEpoch, frames);
    }
}
