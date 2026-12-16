// Debug shape, joint and contact traversal adapted from Box2D v3.2.0 src/physics_world.c.
// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
using System.Numerics;
using System.Runtime.InteropServices;

namespace Xui.Physics.Box2D;

[Flags]
public enum DebugLayers { Shapes = 1, Bounds = 2, Joints = 4, Contacts = 8, All = 15 }

/// <summary>Geometry is in world metres. Consume spans during the callback.</summary>
public interface IPhysicsDebugDraw
{
    void Shape(BodyId id, BodyType type, bool sensor, ReadOnlySpan<Vector2> vertices, float radius);
    void Bounds(BodyId id, Aabb bounds);
    void Joint(Vector2 anchorA, Vector2 anchorB);
    void Contact(Vector2 point, Vector2 normal, float normalImpulse);
}

public sealed partial class World
{
    /// <summary>Read current shapes and anchors and the latest solved contacts.
    /// Draw callbacks must leave the world unchanged during traversal.</summary>
    public void Draw(IPhysicsDebugDraw draw, DebugLayers layers = DebugLayers.All)
    {
        ArgumentNullException.ThrowIfNull(draw);
        SyncQueryBounds();
        Span<Vector2> buffer = stackalloc Vector2[32];
        if ((layers & (DebugLayers.Shapes | DebugLayers.Bounds)) != 0)
            foreach (var b in shapes)
            {
                if ((layers & DebugLayers.Shapes) != 0)
                {
                    var vertices = buffer[..b.CornerCount];
                    for (int i = 0; i < vertices.Length; i++) vertices[i] = b.Corner(i);
                    draw.Shape(b.Rigid.Id,b.Rigid.Type,b.IsSensor,vertices,b.Radius);
                }
                if ((layers & DebugLayers.Bounds) != 0) draw.Bounds(b.Rigid.Id, new(b.Min,b.Max));
            }
        if ((layers & DebugLayers.Joints) != 0)
        {
            foreach (var joint in springs) draw.Joint(joint.AnchorA, joint.AnchorB);
            foreach (var joint in pivots) draw.Joint(joint.AnchorA, joint.AnchorB);
            foreach (var joint in sliders) draw.Joint(joint.AnchorA, joint.AnchorB);
            foreach (var joint in wheels) draw.Joint(joint.AnchorA, joint.AnchorB);
            foreach (var joint in welds) draw.Joint(joint.AnchorA, joint.AnchorB);
        }
        if ((layers & DebugLayers.Contacts) != 0)
            foreach (ref readonly var c in CollectionsMarshal.AsSpan(contacts))
                draw.Contact(c.HitPoint,c.Normal,c.Impulse.X);
    }
}
