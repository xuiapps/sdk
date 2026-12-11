using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;
using Xui.Core.Canvas.Composition.GPU;
using Xui.Core.Canvas.Composition.Graphics;
using Xui.GPU.Hardware;
using Xui.GPU.Hardware.Metal;
using static Xui.Runtime.MacOS.CoreGraphics;

namespace Xui.Runtime.MacOS.Actual;

public partial class MacOSDrawingContext
{
    internal Func<IGpuDevice?>? WindowGpuDevice;
    private readonly Dictionary<object, MacOSRenderTarget> gpuTargets = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> seenTargets = new(ReferenceEqualityComparer.Instance);
    private readonly List<object> removedTargets = new();

    // NSCIImageRep draws the Metal-backed CIImage in the current AppKit graphics context.
    // The host's clip, transform and ordering continue to apply to the composited image.
    public bool GpuSurface(scoped in GroupOptions options)
    {
        ICompositionContext.ValidateGpuSurface(in options);
        if (options.Key is not IGpuSurface2DContent content || WindowGpuDevice?.Invoke() is not MacOSGpuDevice device)
            return false;
        var bounds = options.Bounds!.Value;
        if (bounds.Width <= 0 || bounds.Height <= 0) return true;
        ((IContext)this).Save();
        try
        {
            ((IContext)this).Transform(options.Transform);
            var matrix = CGContextRef.CGContextGetCTM(cgContextRef);
            int w = Math.Max(1, checked((int)Math.Ceiling(bounds.Width * Math.Sqrt(matrix.A * matrix.A + matrix.B * matrix.B))));
            int h = Math.Max(1, checked((int)Math.Ceiling(bounds.Height * Math.Sqrt(matrix.C * matrix.C + matrix.D * matrix.D))));
            seenTargets.Add(content);
            bool resize = !gpuTargets.TryGetValue(content, out var target) || target.Width != w || target.Height != h;
            if (resize)
            {
                var replacement = (MacOSRenderTarget)device.CreateRenderTarget(w, h);
                target?.Dispose(); gpuTargets[content] = target = replacement;
            }
            if (resize || options.HasUpdates) content.Render(target!);
            var ciImage = ObjC.objc_msgSend_retIntPtr(ObjC.objc_getClass("CIImage"), TextureImage, target!.NativeTexture, 0);
            if (ciImage == 0) return false;
            var rep = Representation(ObjC.objc_getClass("NSCIImageRep"), ImageRep, ciImage);
            return rep != 0 && DrawRep(rep, DrawImageRep, bounds, new CGRect(0, 0, w, h), 2, 1, 1, 0) != 0;
        }
        finally { ((IContext)this).Restore(); }
    }

    private static readonly ObjC.Sel TextureImage = new("imageWithMTLTexture:options:");
    private static readonly ObjC.Sel ImageRep = new("imageRepWithCIImage:");
    private static readonly ObjC.Sel DrawImageRep = new("drawInRect:fromRect:operation:fraction:respectFlipped:hints:");
    [LibraryImport(ObjC.LibObjCLib, EntryPoint = "objc_msgSend")]
    private static partial nint Representation(nint cls, nint sel, nint image);
    [LibraryImport(ObjC.LibObjCLib, EntryPoint = "objc_msgSend")]
    private static partial byte DrawRep(nint rep, nint sel, CGRect dest, CGRect src, nuint op, double alpha, byte flipped, nint hints);

    internal void EndGpuFrame(bool closing = false)
    {
        foreach (var key in gpuTargets.Keys)
            if (closing || !seenTargets.Contains(key)) removedTargets.Add(key);
        foreach (var key in removedTargets) { gpuTargets[key].Dispose(); gpuTargets.Remove(key); }
        removedTargets.Clear();
        seenTargets.Clear();
    }
}
