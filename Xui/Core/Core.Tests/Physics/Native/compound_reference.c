#include <box2d/box2d.h>
#include <stdio.h>
static void sample(b2BodyId body)
{
    b2Vec2 c=b2Body_GetWorldCenter(body), v=b2Body_GetLinearVelocity(body);
    printf("%.9g %.9g %.9g %.9g %.9g %.9g %.9g\n",b2Body_GetMass(body),b2Body_GetRotationalInertia(body),
        c.x,c.y,v.x,v.y,b2Body_GetAngularVelocity(body));
}
int main(void)
{
    b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,0}; wd.enableSleep=false;
    b2WorldId world=b2CreateWorld(&wd);
    b2BodyDef bd=b2DefaultBodyDef(); bd.type=b2_dynamicBody; bd.position=(b2Vec2){3,4};
    b2BodyId body=b2CreateBody(world,&bd);
    b2ShapeDef sd=b2DefaultShapeDef(); sd.density=2;
    b2Polygon box=b2MakeBox(1,.5f); b2CreatePolygonShape(body,&sd,&box);
    b2Body_SetAngularVelocity(body,1);
    b2Circle ball={{1.5f,.25f},.25f};
    b2ShapeId bumper=b2CreateCircleShape(body,&sd,&ball);
    sample(body);
    b2Body_ApplyLinearImpulse(body,(b2Vec2){2,3},(b2Vec2){4,5},true);
    sample(body);
    for(int i=0;i<30;i++) b2World_Step(world,1.f/120,1);
    sample(body);
    b2DestroyShape(bumper,true);
    sample(body);
    b2DestroyWorld(world);
}
