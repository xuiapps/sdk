// Joint removal and waking attached bodies adapted from Box2D v3.2.0 src/joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

public sealed partial class World
{
    public bool RemoveJoint(RevoluteJoint joint) => pivots.Remove(joint) && ReleaseJoint(joint, false);
    public bool RemoveJoint(DistanceJoint joint) => springs.Remove(joint) && ReleaseJoint(joint, false);
    public bool RemoveJoint(WheelJoint joint) => wheels.Remove(joint) && ReleaseJoint(joint, true);
    public bool RemoveJoint(PrismaticJoint joint) => sliders.Remove(joint) && ReleaseJoint(joint, true);

    private bool ReleaseJoint(Joint removed, bool suppressedCollision)
    {
        graphJoints.Remove(removed);
        var a = removed.A;
        var b = removed.B;
        a.Wake(); b.Wake();
        topologyChanged = true;
        if (!suppressedCollision) return true;
        foreach (var joint in welds)
            if ((joint.A == a && joint.B == b) || (joint.A == b && joint.B == a)) return true;
        foreach (var slider in sliders)
            if (slider.Connects(a) && slider.Connects(b)) return true;
        foreach (var wheel in wheels)
            if ((wheel.A == a && wheel.B == b) || (wheel.A == b && wheel.B == a)) return true;
        railPairs.Remove(new(a, b));
        railPairs.Remove(new(b, a));
        return true;
    }
}
