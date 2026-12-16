// Build against the pinned Box2D v3.2.0 as described in the port ledger.
#include <box2d/box2d.h>
#include <stdio.h>

int main(void)
{
    b2Vec2 box[] = {{-.3f,-.2f},{.3f,-.2f},{.3f,.2f},{-.3f,.2f}};
    b2Vec2 segment[] = {{-.2f,0},{.2f,0}};
    b2Vec2 point = {0,0};
    b2ShapeProxy shapes[] = {b2MakeProxy(&point,1,.25f), b2MakeProxy(box,4,0), b2MakeProxy(segment,2,.16f)};
    for (int a=0; a<3; ++a)
    for (int b=0; b<3; ++b)
    for (int path=0; path<5; ++path)
    {
        b2TOIInput in = {0};
        in.proxyA = shapes[a]; in.proxyB = shapes[b]; in.maxFraction = 1;
        in.sweepA.q1 = in.sweepA.q2 = in.sweepB.q1 = in.sweepB.q2 = (b2Rot){1,0};
        in.sweepA.c1 = (b2Vec2){2, path == 3 ? 1 : 0};
        in.sweepA.c2 = (b2Vec2){path == 1 ? 4 : path == 4 ? 8 : -2, in.sweepA.c1.y};
        in.sweepB.c1 = (b2Vec2){-2,0}; in.sweepB.c2 = (b2Vec2){path == 1 ? 6 : 2,0};
        if (path == 2) {
            in.sweepA.c1 = (b2Vec2){0,3}; in.sweepA.c2 = (b2Vec2){0,-3};
        }
        b2TOIOutput out = b2ComputeTimeOfImpact(&in);
        if (out.state != b2_toiStateHit && out.state != b2_toiStateSeparated) return 1;
        printf("%d %d %.3f %.3f %.3f %.3f %.3f %.3f %.3f %.3f %.8f\n",a,b,
          in.sweepA.c1.x,in.sweepA.c1.y,in.sweepA.c2.x,in.sweepA.c2.y,
          in.sweepB.c1.x,in.sweepB.c1.y,in.sweepB.c2.x,in.sweepB.c2.y,out.fraction);
    }
}
