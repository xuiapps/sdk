// Joint removal and waking attached bodies adapted from Box2D v3.2.0 src/joint.c.
// SPDX-FileCopyrightText: 2023 Erin Catto
// SPDX-License-Identifier: MIT
namespace Xui.Physics.Box2D;

public sealed partial class World
{
    public bool RemoveJoint(DistanceJoint joint) => RemoveJoint((Joint)joint);
    public bool RemoveJoint(RevoluteJoint joint) => RemoveJoint((Joint)joint);
    public bool RemoveJoint(WheelJoint joint) => RemoveJoint((Joint)joint);
    public bool RemoveJoint(WeldJoint joint) => RemoveJoint((Joint)joint);
    public bool RemoveJoint(PrismaticJoint joint) => RemoveJoint((Joint)joint);

    public bool RemoveJoint(Joint joint)
    {
        if (!graphJoints.Remove(joint)) return false;
        var a = joint.A;
        var b = joint.B;
        a.Wake();
        b.Wake();
        topologyChanged = true;
        if (!joint.SuppressesCollision) return true;
        foreach (var other in graphJoints)
            if (other.SuppressesCollision && ((other.A == a && other.B == b) || (other.A == b && other.B == a))) return true;
        railPairs.Remove(new(a, b));
        railPairs.Remove(new(b, a));
        return true;
    }
}
