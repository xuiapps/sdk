using Xui.Core.Canvas;

namespace Xui.Runtime.Software;

public partial class SoftwareContext
{
    public RGBABitmap bitmap { get; }
    public G16Stencil stencil { get; }

    public SoftwareContext(uint width, uint height) : this(width, height, 1) { }

    public SoftwareContext(uint width, uint height, nfloat pixelScale)
    {
        if (!nfloat.IsFinite(pixelScale) || pixelScale <= 0) throw new System.ArgumentOutOfRangeException(nameof(pixelScale));
        this.pixelScale = pixelScale;
        this.bitmap = new RGBABitmap(width, height);
        this.stencil = new G16Stencil(width, height);
    }
}
