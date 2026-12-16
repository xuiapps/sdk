#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    for(int mode=0;mode<4;mode++)
    {
        b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,-5}; wd.enableSleep=false;
        b2WorldId w=b2CreateWorld(&wd);
        b2BodyDef bd=b2DefaultBodyDef();
        b2BodyId post=b2CreateBody(w,&bd);
        bd.type=b2_dynamicBody; bd.position.y=1;
        b2BodyId load=b2CreateBody(w,&bd);
        b2ShapeDef sd=b2DefaultShapeDef(); b2Polygon box=b2MakeBox(.5f,.5f);
        b2CreatePolygonShape(load,&sd,&box);
        b2JointId joint;
        if(mode==0)
        {
            b2MotorJointDef jd=b2DefaultMotorJointDef(); jd.base.bodyIdA=post; jd.base.bodyIdB=load;
            jd.linearVelocity=(b2Vec2){1,.5f}; jd.maxVelocityForce=8;
            jd.angularVelocity=2; jd.maxVelocityTorque=1;
            jd.linearHertz=2; jd.angularHertz=3; jd.linearDampingRatio=jd.angularDampingRatio=.7f;
            jd.maxSpringForce=2; jd.maxSpringTorque=.3f;
            joint=b2CreateMotorJoint(w,&jd);
        }
        else if(mode==1)
        {
            b2PogoJointDef jd=b2DefaultPogoJointDef(); jd.base.bodyIdA=post; jd.base.bodyIdB=load;
            jd.normal=(b2Vec2){0,1}; jd.hertz=2; jd.dampingRatio=.7f; jd.restLength=1.5f;
            jd.maxTensionForce=4; jd.maxCompressionForce=18;
            joint=b2CreatePogoJoint(w,&jd);
        }
        else if(mode==2)
        {
            b2MoverJointDef jd=b2DefaultMoverJointDef();jd.base.bodyIdA=post;jd.base.bodyIdB=load;
            jd.linearVelocity=(b2Vec2){2,.7f};jd.maxVelocityForce=(b2Vec2){4,6};
            joint=b2CreateMoverJoint(w,&jd);
        }
        else
        {
            b2RevoluteJointDef jd=b2DefaultRevoluteJointDef();jd.base.bodyIdA=post;jd.base.bodyIdB=load;
            jd.base.localFrameA.p.y=1; jd.enableSpring=true; jd.hertz=3; jd.dampingRatio=.6f; jd.targetAngle=.45f;
            joint=b2CreateRevoluteJoint(w,&jd);
        }
        for(int tick=0;tick<90;tick++)
        {
            if(tick==40) b2Body_ApplyLinearImpulseToCenter(load,(b2Vec2){.3f,-.5f},true);
            b2World_Step(w,1.f/60,1);
            b2Vec2 p=b2Body_GetWorldCenter(load),v=b2Body_GetLinearVelocity(load);
            printf("%d %d %.8g %.8g %.8g %.8g %.8g\n",mode,tick,p.x,p.y,v.x,v.y,b2Body_GetAngularVelocity(load));
        }
        b2DestroyWorld(w);
    }
}
