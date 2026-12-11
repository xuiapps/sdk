using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Xui.Core.Canvas;

namespace Xui.Runtime.Windows.Actual;

public partial class Direct2DContext
{
    private static readonly Guid SpriteContextId = new("235a7496-8351-414c-bcd4-6672ab2d8e00");
    private readonly Dictionary<(AtlasSpriteBatch, float), COM.Unknown> spriteBuffers = new();
    private readonly HashSet<(AtlasSpriteBatch, float)> seenBatches = new();
    private readonly List<(AtlasSpriteBatch, float)> omittedBatches = new();

    /// <summary>Draws the batch directly into the current DXGI-backed Direct2D render pass.</summary>
    public unsafe void DrawAtlas(IImage atlas, AtlasSpriteBatch batch)
    {
        var sprites = batch.Sprites;
        if (sprites.IsEmpty || atlas is not DirectXImage { D2D1Bitmap: { } bitmap }) return;
        COM.Unknown dc;
        try { dc = new COM.Unknown(RenderTarget.QueryInterface(SpriteContextId)); }
        catch (COMException e) when (e.HResult == unchecked((int)0x80004002))
        {
            foreach (var s in sprites)
                ((IImageDrawingContext)this).DrawImage(atlas,
                    (s.SourceLeft, s.SourceTop, s.SourceRight - s.SourceLeft, s.SourceBottom - s.SourceTop),
                    (s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top), globalAlpha);
            return;
        }
        using (dc)
        {
            var key = (batch, globalAlpha);
            seenBatches.Add(key);
            uint count = (uint)sprites.Length;
            if (!spriteBuffers.TryGetValue(key, out var native))
            {
                void* ptr;
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[MemberFunction]<void*, void**, int>)dc[106])(dc, &ptr));
                native = new COM.Unknown(ptr);
                try
                {
                    uint stride = (uint)sizeof(AtlasSprite);
                    float* modulation = stackalloc float[4] { 1, 1, 1, globalAlpha };
                    fixed (AtlasSprite* p = sprites)
                        Marshal.ThrowExceptionForHR(((delegate* unmanaged[MemberFunction]<void*, uint, void*, void*, void*, void*, uint, uint, uint, uint, int>)native[4])
                            (native, count, p, (byte*)p + 16, globalAlpha == 1 ? null : modulation, null, stride, stride, 0, 0));
                    spriteBuffers.Add(key, native);
                }
                catch { native.Dispose(); throw; }
            }
            // ID2D1DeviceContext3 requires aliased geometry AA. Glyph AA is in the atlas.
            var setAA = (delegate* unmanaged[MemberFunction]<void*, uint, void>)dc[32];
            uint saved = ((delegate* unmanaged[MemberFunction]<void*, uint>)dc[33])(dc);
            setAA(dc, 1);
            ((delegate* unmanaged[MemberFunction]<void*, void*, uint, uint, void*, uint, uint, void>)dc[107])
                (dc, native, 0, count, bitmap, 1, 1);
            setAA(dc, saved);
        }
    }

    private void EndSpriteFrame()
    {
        foreach (var key in spriteBuffers.Keys)
            if (!seenBatches.Contains(key)) omittedBatches.Add(key);
        foreach (var key in omittedBatches) { spriteBuffers[key].Dispose(); spriteBuffers.Remove(key); }
        omittedBatches.Clear(); seenBatches.Clear();
    }
}
