// Build with Box2D v3.2.0 using the fixture command in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    for(int speed=1;speed<=5;speed++)
    {
        b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,0}; wd.hitEventThreshold=2;
        b2WorldId w=b2CreateWorld(&wd);
        b2BodyDef bd=b2DefaultBodyDef(); bd.position.y=-.5f;
        b2ShapeDef sd=b2DefaultShapeDef(); b2Polygon box=b2MakeBox(5,.5f);
        b2CreatePolygonShape(b2CreateBody(w,&bd),&sd,&box);
        bd.type=b2_dynamicBody; bd.position.y=.5f; bd.linearVelocity.y=-speed;
        b2Circle ball={{0,0},.5f}; sd.enableHitEvents=true;
        b2CreateCircleShape(b2CreateBody(w,&bd),&sd,&ball);
        b2World_Step(w,1.f/60,1);
        b2ContactEvents events=b2World_GetContactEvents(w);
        b2BodyEvents moves=b2World_GetBodyEvents(w);
        b2ContactHitEvent hit={0}; if(events.hitCount)hit=events.hitEvents[0];
        printf("%d %d %d %.8g %.8g %.8g\n",speed,events.hitCount,moves.moveCount,hit.approachSpeed,(double)hit.point.y,hit.normal.y);
        b2DestroyWorld(w);
    }
}
