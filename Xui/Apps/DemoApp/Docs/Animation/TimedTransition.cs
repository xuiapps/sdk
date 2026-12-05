namespace Xui.Apps.DemoApp.Docs.Animation;

#region TimedTransition
using System;
using Xui.Core.Animation;
using NFloat = System.Runtime.InteropServices.NFloat;

public struct TimedTransition
{
    private NFloat from;
    private NFloat target;
    private TimeSpan started;
    private TimeSpan duration;

    public NFloat Value { get; private set; }
    public bool Running { get; private set; }

    public void Start(NFloat current, NFloat destination, TimeSpan now, TimeSpan length)
    {
        from = current;
        target = destination;
        started = now;
        duration = length;
        Running = length > TimeSpan.Zero && current != destination;
        Value = Running ? current : destination;
    }

    public NFloat Advance(TimeSpan now)
    {
        if (!Running) return Value;
        NFloat t = NFloat.Clamp((NFloat)((now - started).TotalSeconds / duration.TotalSeconds), 0, 1);
        Value = from + (target - from) * Easing.EaseOutCubic(t);
        if (t == 1) { Value = target; Running = false; }
        return Value;
    }
}
#endregion
