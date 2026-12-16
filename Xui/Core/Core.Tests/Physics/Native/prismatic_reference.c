// Build with Box2D v3.2.0 as described in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef();
    wd.gravity = (b2Vec2){0, 0};
    wd.enableSleep = false;
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    b2BodyId base = b2CreateBody(world, &bd);
    bd.type = b2_dynamicBody;
    b2BodyId slider = b2CreateBody(world, &bd);
    b2Polygon box = b2MakeBox(.5f, .5f);
    b2ShapeDef sd = b2DefaultShapeDef();
    b2CreatePolygonShape(slider, &sd, &box);
    b2PrismaticJointDef jd = b2DefaultPrismaticJointDef();
    jd.base.bodyIdA = base;
    jd.base.bodyIdB = slider;
    jd.enableLimit = jd.enableMotor = true;
    jd.upperTranslation = 2;
    jd.motorSpeed = 3;
    jd.maxMotorForce = 12;
    b2JointId joint = b2CreatePrismaticJoint(world, &jd);
    for (int i = 1; i <= 160; i++) {
        if (i == 81) b2PrismaticJoint_SetTargetMotorSpeed(joint, -3);
        b2World_Step(world, 1.f/60, 1);
        printf("%d %.7f %.7f %.7f\n", i, b2PrismaticJoint_GetCurrentTranslation(joint),
               b2PrismaticJoint_GetCurrentSpeed(joint), b2PrismaticJoint_GetCurrentMotorForce(joint));
    }
    b2DestroyWorld(world);
}
