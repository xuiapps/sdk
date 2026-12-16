// Compile with the pinned Box2D sources using the command in TODO.md.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    for(int rate=30;rate<=240;rate*=2)
    for(int kind=0;kind<2;kind++)
    for(int path=0;path<3;path++)
    for(int enabled=0;enabled<=1;enabled++) {
        b2WorldDef wd=b2DefaultWorldDef();
        wd.gravity=(b2Vec2){0,0};
        wd.maximumLinearSpeed=2000;
        wd.enableContinuous=enabled;
        b2WorldId w=b2CreateWorld(&wd);
        b2BodyDef bd=b2DefaultBodyDef();
        bd.position.x=2;
        b2ShapeDef sd=b2DefaultShapeDef();
        b2Polygon wall=b2MakeBox(.025f,1);
        b2CreatePolygonShape(b2CreateBody(w,&bd),&sd,&wall);
        bd.type=b2_dynamicBody;
        bd.position=(b2Pos){0,path==0 ? 0 : path==1 ? 1.07f : 1.3f};
        bd.linearVelocity=(b2Vec2){600,0};
        b2BodyId projectile=b2CreateBody(w,&bd);
        if(kind==0) {
            b2Circle circle={{0,0},.1f};
            b2CreateCircleShape(projectile,&sd,&circle);
        } else {
            b2Polygon box=b2MakeBox(.14f,.1f);
            b2CreatePolygonShape(projectile,&sd,&box);
        }
        b2World_Step(w,1.f/rate,1);
        printf("%d %d %d %d %.9g\n",rate,kind,path,enabled,(double)b2Body_GetPosition(projectile).x);
        b2DestroyWorld(w);
    }
}
