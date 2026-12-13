using System.Numerics;

namespace Xui.Apps.DemoApp.Pages.FaceScan;

public static class RawCameraOverlay
{
    // The BGRA camera and clip matrix share ARKit's portrait viewport and timestamp.
    public static void Draw(byte[] pixels, int width, int height, Matrix4x4 clipMatrix, RawDepthShot shot)
    {
        void Mark(Vector3 point, int radius, byte red, byte green, byte blue)
        {
            var clip = Vector4.Transform(new Vector4(point, 1), clipMatrix);
            if (!(clip.W > 0)) return;
            int x = (int)MathF.Round(width * (.5f + .5f * clip.X / clip.W));
            int y = (int)MathF.Round(height * (.5f - .5f * clip.Y / clip.W));
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                if ((uint)(x + dx) >= width || (uint)(y + dy) >= height) continue;
                if (radius > 0 && Math.Abs(dx * dx + dy * dy - radius * radius) > radius + 1) continue;
                int i = ((y + dy) * width + x + dx) * 4;
                pixels[i] = blue; pixels[i + 1] = green; pixels[i + 2] = red;
            }
        }
        foreach (var p in shot.Points) Mark(p, 0, 76, 255, 216);
        Mark(shot.LeftEye, 4, 102, 156, 255);
        Mark(shot.RightEye, 4, 102, 156, 255);
        Mark(Vector3.Zero, 4, 255, 196, 60);
    }
}
