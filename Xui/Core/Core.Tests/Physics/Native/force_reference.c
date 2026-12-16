// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,-5}; wd.enableSleep=false;
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef(); bd.type=b2_dynamicBody;
    bd.gravityScale=.7f; bd.linearDamping=.3f; bd.angularDamping=.4f;
    b2BodyId body=b2CreateBody(world,&bd);
    b2Polygon box=b2MakeBox(1,.5f); b2ShapeDef sd=b2DefaultShapeDef(); b2CreatePolygonShape(body,&sd,&box);
    for(int tick=0;tick<120;tick++)
    {
        b2Pos p=b2Body_GetPosition(body); p.x+=.5f;
        if(tick<40) { b2Body_ApplyForce(body,(b2Vec2){4,3},p,true); b2Body_ApplyTorque(body,-.5f,true); }
        if(tick==50) { b2Body_ApplyLinearImpulse(body,(b2Vec2){-2,1},p,true); b2Body_ApplyAngularImpulse(body,1,true); }
        b2World_Step(world,1.f/60,1);
        p=b2Body_GetPosition(body); b2Vec2 v=b2Body_GetLinearVelocity(body);
        printf("%d %.8g %.8g %.8g %.8g %.8g\n",tick,(double)p.x,(double)p.y,v.x,v.y,b2Body_GetAngularVelocity(body));
    }
    b2DestroyWorld(world);
}
