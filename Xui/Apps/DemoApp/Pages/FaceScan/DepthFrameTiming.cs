namespace Xui.Apps.DemoApp.Pages.FaceScan;

/// <summary>Schedules synchronized depth separately from the fallback color preview.</summary>
public sealed class DepthFrameTiming
{
    private const double PreviewInterval = 1.0 / 15;
    private double lastDepth, lastCloud = double.NegativeInfinity, lastImage = double.NegativeInfinity;

    // ARKit reports zero for camera frames without depth. Keep an unconsumed
    // depth frame when a color-only frame arrives before the next display tick.
    public bool ShouldReplace(double pendingDepth, double incomingDepth) =>
        pendingDepth <= lastDepth || incomingDepth >= pendingDepth;

    public bool TakeDepth(double timestamp, double depthTimestamp, bool capturing)
    {
        if (!(depthTimestamp > lastDepth) || !double.IsFinite(depthTimestamp)) return false;
        if (!capturing && timestamp - lastCloud < PreviewInterval) return false;
        lastDepth = depthTimestamp;
        return true;
    }

    public bool ShowPreview(double timestamp, bool hasCloud)
    {
        if (hasCloud) lastCloud = timestamp;
        else if (timestamp - lastCloud < .25 || timestamp - lastImage < PreviewInterval) return false;
        lastImage = timestamp;
        return true;
    }
}
