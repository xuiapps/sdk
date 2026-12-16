#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    for(int count=1;count<=8;count*=2)
    {
        b2WorldDef wd=b2DefaultWorldDef(); wd.gravity=(b2Vec2){0,-5}; wd.enableSleep=false;
        b2WorldId w=b2CreateWorld(&wd);
        b2BodyDef bd=b2DefaultBodyDef(); bd.position.y=-.5f;
        b2ShapeDef sd=b2DefaultShapeDef();
        b2Polygon base=b2MakeBox(5,.5f), box=b2MakeBox(.5f,.5f);
        b2CreatePolygonShape(b2CreateBody(w,&bd),&sd,&base);
        bd.type=b2_dynamicBody; bd.position.y=.5f;
        b2BodyId load=b2CreateBody(w,&bd);
        b2CreatePolygonShape(load,&sd,&box);
        for(int tick=0;tick<45;tick++)
        {
            if(tick==5) b2Body_ApplyForceToCenter(load,(b2Vec2){0,45},true);
            b2World_Step(w,1.f/60,count);
            printf("%d %d %.9g %.9g\n",count,tick,b2Body_GetWorldCenter(load).y,b2Body_GetLinearVelocity(load).y);
        }
        b2DestroyWorld(w);
    }
}
