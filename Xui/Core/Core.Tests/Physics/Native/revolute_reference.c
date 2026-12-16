// Build with Box2D v3.2.0 as described in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
static void run(bool limited)
{
    b2WorldDef wd = b2DefaultWorldDef();
    wd.gravity = (b2Vec2){0, 0};
    wd.enableSleep = false;
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    b2BodyId base = b2CreateBody(world, &bd);
    bd.type = b2_dynamicBody;
    b2BodyId wheel = b2CreateBody(world, &bd);
    b2Polygon box = b2MakeBox(.5f, .5f);
    b2ShapeDef sd = b2DefaultShapeDef();
    b2CreatePolygonShape(wheel, &sd, &box);
    b2RevoluteJointDef jd = b2DefaultRevoluteJointDef();
    jd.base.bodyIdA = base;
    jd.base.bodyIdB = wheel;
    jd.enableMotor = true;
    jd.enableLimit = limited;
    jd.lowerAngle = -.45f;
    jd.upperAngle = .45f;
    jd.motorSpeed = 3;
    jd.maxMotorTorque = .8f;
    b2JointId joint = b2CreateRevoluteJoint(world, &jd);
    for (int i = 1; i <= 160; i++) {
        if (i == 81) {
            b2RevoluteJoint_SetTargetMotorSpeed(joint, -3);
        }
        b2World_Step(world, 1.f/60, 1);
        printf("%d %.7f %.7f %.7f\n", i, b2RevoluteJoint_GetCurrentAngle(joint),
               b2Body_GetAngularVelocity(wheel), b2RevoluteJoint_GetCurrentMotorTorque(joint));
    }
    b2DestroyWorld(world);
}

int main(void)
{
    run(false);
    run(true);
}
