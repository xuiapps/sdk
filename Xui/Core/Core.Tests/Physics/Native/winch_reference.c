// Build with the Box2D v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef();
    wd.gravity = (b2Vec2){0,-5}; wd.enableSleep = false;
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    bd.position.y = 4;
    b2BodyId post = b2CreateBody(world,&bd);
    bd.position.y = 2; bd.type = b2_dynamicBody;
    b2BodyId load = b2CreateBody(world,&bd);
    b2ShapeDef sd = b2DefaultShapeDef();
    b2Polygon box = b2MakeBox(.5f,.5f);
    b2CreatePolygonShape(load,&sd,&box);
    b2DistanceJointDef jd = b2DefaultDistanceJointDef();
    jd.base.bodyIdA = post; jd.base.bodyIdB = load;
    jd.enableSpring = true; jd.hertz = 0;
    jd.enableLimit = true; jd.minLength = 1; jd.maxLength = 2.5f; jd.length = 2;
    jd.enableMotor = true; jd.maxMotorForce = 12; jd.motorSpeed = -2;
    b2JointId joint = b2CreateDistanceJoint(world,&jd);
    for(int tick=0; tick<300; tick++)
    {
        if(tick==100) b2DistanceJoint_SetTargetMotorSpeed(joint,2);
        if(tick==220) b2DistanceJoint_SetTargetMotorSpeed(joint,-1);
        b2World_Step(world,1.f/60,1);
        printf("%d %.8g %.8g %.8g\n",tick,b2DistanceJoint_GetCurrentLength(joint),
            b2Body_GetLinearVelocity(load).y,b2DistanceJoint_GetCurrentMotorForce(joint));
    }
    b2DestroyWorld(world);
}
