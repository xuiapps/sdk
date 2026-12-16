// Compile against the pinned checkout using the command in TODO.md.
#include <box2d/box2d.h>
#include <stdio.h>
int main(void)
{
    b2WorldDef wd=b2DefaultWorldDef();
    wd.gravity=(b2Vec2){0,0};
    b2WorldId world=b2CreateWorld(&wd);
    b2BodyDef bd=b2DefaultBodyDef();
    b2ShapeDef sd=b2DefaultShapeDef();
    bd.position.y=-1;
    b2Polygon base=b2MakeBox(20,.5f);
    b2CreatePolygonShape(b2CreateBody(world,&bd),&sd,&base);
    bd.type=b2_dynamicBody;
    b2BodyId bodies[4];
    b2Circle circle={{0,0},.5f};
    for (int i=0;i<4;i++) {
        bd.position=(b2Pos){i%2+10*(i/2),0};
        bodies[i]=b2CreateBody(world,&bd);
        b2CreateCircleShape(bodies[i],&sd,&circle);
    }
    for (int i=1;i<=70;i++) {
        if (i==61) b2Body_SetLinearVelocity(bodies[0],(b2Vec2){1,0});
        b2World_Step(world,1.f/60,1);
        printf("%d",i);
        for(int j=0;j<4;j++) printf(" %d",b2Body_IsAwake(bodies[j]));
        puts("");
    }
    b2DestroyWorld(world);
}
