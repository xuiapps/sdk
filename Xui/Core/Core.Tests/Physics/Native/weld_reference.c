// Build with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    for (int mode = 0; mode < 3; mode++)
    {
        b2WorldDef wd = b2DefaultWorldDef();
        wd.gravity = (b2Vec2){0,0}; wd.enableSleep = false;
        b2WorldId world = b2CreateWorld(&wd);
        b2BodyDef bd = b2DefaultBodyDef();
        b2BodyId base = b2CreateBody(world,&bd);
        bd.type = b2_dynamicBody;
        b2BodyId load = b2CreateBody(world,&bd);
        b2Polygon box = b2MakeBox(.5f,.5f);
        b2ShapeDef sd = b2DefaultShapeDef();
        b2CreatePolygonShape(load,&sd,&box);
        b2WeldJointDef jd = b2DefaultWeldJointDef();
        jd.base.bodyIdA = base; jd.base.bodyIdB = load;
        jd.linearHertz = mode ? 2 : 0;
        jd.angularHertz = mode == 1 ? 3 : 0;
        jd.linearDampingRatio = jd.angularDampingRatio = .5f;
        b2JointId joint = b2CreateWeldJoint(world,&jd);
        for (int tick = 0; tick < 80; tick++)
        {
            if (tick == 0 || tick == 40)
            {
                b2Body_SetLinearVelocity(load,(b2Vec2){tick ? -2 : 3, 0});
                b2Body_SetAngularVelocity(load,tick ? 1 : -2);
            }
            b2World_Step(world,1.f/60,1);
            printf("%d %d %.8g %.8g %.8g %.8g %.8g %.8g\n",mode,tick,
                b2Body_GetPosition(load).x,b2Body_GetLinearVelocity(load).x,
                b2Rot_GetAngle(b2Body_GetRotation(load)),b2Body_GetAngularVelocity(load),
                b2Joint_GetConstraintForce(joint).x,b2Joint_GetConstraintTorque(joint));
        }
        b2DestroyWorld(world);
    }
}
