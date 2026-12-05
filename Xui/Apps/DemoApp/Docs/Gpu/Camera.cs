namespace Xui.Apps.DemoApp.Docs.Gpu;

#region CameraTransform
using System;
using Xui.GPU.Shaders.Types;
using NFloat = System.Runtime.InteropServices.NFloat;

public static class CameraTransform
{
    public static Float4x4 Create(int width, int height, NFloat pitch, NFloat yaw)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var model = Float4x4.CreateRotationX((float)pitch) * Float4x4.CreateRotationY((float)yaw);
        var view = Float4x4.CreateLookAt(new Float3(0, 0, 5), new Float3(0, 0, 0), new Float3(0, 1, 0));
        var projection = Float4x4.CreatePerspective(MathF.PI / 4, (float)width / height, 0.1f, 100);
        return projection * view * model;
    }
}
#endregion
