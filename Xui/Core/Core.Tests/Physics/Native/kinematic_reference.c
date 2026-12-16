// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,-5}; wd.enableSleep=false;
    b2WorldId world=b2CreateWorld(&wd);
    b2BodyDef bd=b2DefaultBodyDef(); bd.type=b2_kinematicBody;
    b2BodyId platform=b2CreateBody(world,&bd);
    b2ShapeDef sd=b2DefaultShapeDef(); b2Polygon box=b2MakeBox(3,.25f);
    b2CreatePolygonShape(platform,&sd,&box);
    bd.type=b2_dynamicBody; bd.position.y=.75f;
    b2BodyId load=b2CreateBody(world,&bd); b2Circle ball={{0,0},.5f}; b2CreateCircleShape(load,&sd,&ball);
    for(int tick=0;tick<150;tick++)
    {
        if(tick==20 || tick==80) b2Body_SetLinearVelocity(platform,(b2Vec2){0,tick==20 ? 1 : -.5f});
        b2World_Step(world,1.f/120,1);
        printf("%d %.8g %.8g %.8g\n",tick,(double)b2Body_GetPosition(platform).y,(double)b2Body_GetPosition(load).y,b2Body_GetLinearVelocity(load).y);
    }
    b2DestroyWorld(world);
}
