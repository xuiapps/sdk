#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,-5}; wd.enableSleep=false;
    b2WorldId w=b2CreateWorld(&wd);
    b2World_SetContactRecycleDistance(w,0);
    b2BodyDef bd=b2DefaultBodyDef();bd.position.y=-.5f;bd.enableContactRecycling=true;
    b2BodyId floor=b2CreateBody(w,&bd);
    b2ShapeDef sd=b2DefaultShapeDef(); sd.material.friction=.5f; b2Polygon box=b2MakeBox(5,.5f);
    sd.material.tangentSpeed=2; sd.material.rollingResistance=.12f;
    b2CreatePolygonShape(floor,&sd,&box);
    bd.position.y=.5f;bd.type=b2_dynamicBody;
    b2BodyId b=b2CreateBody(w,&bd);b2Circle ball={{0,0},.5f};
    sd.material.tangentSpeed=0;
    b2CreateCircleShape(b,&sd,&ball);
    for(int tick=0;tick<120;tick++)
    {
        if(tick==40) b2Body_ApplyLinearImpulseToCenter(b,(b2Vec2){.15f,0},true);
        b2World_Step(w,1.f/60,1);
        b2Vec2 p=b2Body_GetWorldCenter(b),v=b2Body_GetLinearVelocity(b);
        printf("%d %d %.9g %.9g %.9g %.9g %.9g\n",tick,0,p.x,p.y,v.x,v.y,b2Body_GetAngularVelocity(b));
    }
    b2DestroyWorld(w);
}
