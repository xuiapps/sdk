#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    for(int x=-4;x<5;x++)
    for(int y=-4;y<5;y++)
    {
        b2Vec2 v={x*.32f,y*.24f};
        b2CollisionPlane p[3]={
            {.plane={{0,1},.2f},.pushLimit=10,.clipVelocity=true},
            {.plane={{.8f,.6f},.55f},.pushLimit=.45f,.clipVelocity=true},
            {.plane={{-1,0},-.8f},.pushLimit=2,.clipVelocity=false}};
        b2PlaneSolverResult r=b2SolvePlanes(v,p,3);
        b2Vec2 c=b2ClipVector(v,p,3);
        printf("%d %d %.9g %.9g %d %.9g %.9g %.9g %.9g %.9g\n",x,y,r.delta.x,r.delta.y,r.iterationCount,
            p[0].push,p[1].push,p[2].push,c.x,c.y);
    }
}
