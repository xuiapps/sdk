#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef();
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    bd.type = b2_dynamicBody;
    bd.position = (b2Pos){1,2};
    b2BodyId body = b2CreateBody(world,&bd);
    b2ShapeDef sd = b2DefaultShapeDef();
    b2Polygon box = b2MakeBox(1,.5f);
    b2CreatePolygonShape(body,&sd,&box);
    for (int i=0; i<49; ++i)
    {
        b2Body_SetLinearVelocity(body,(b2Vec2){0,0});
        b2Body_SetAngularVelocity(body,0);
        b2ExplosionDef blast = b2DefaultExplosionDef();
        blast.position = (b2Pos){i%7-2, i/7-1};
        blast.radius = 1; blast.falloff = 2;
        blast.impulsePerLength = i%2 ? -3 : 3;
        b2World_Explode(world,&blast);
        b2Vec2 v = b2Body_GetLinearVelocity(body);
        printf("%d %.9g %.9g %.9g\n",i,v.x,v.y,b2Body_GetAngularVelocity(body));
    }
    b2DestroyWorld(world);
}
