// Build with the pinned Box2D sources as described in TODO.md.
#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    b2Vec2 a[]={{-1,-1},{1,-1},{1,1},{-1,1}};
    for(int k=0;k<3;k++) for(int y=-5;y<=5;y++) for(int x=-4;x<=4;x++) {
        float px=.78f*x,py=.49f*y;
        b2Vec2 b[]={{px,py},{px+.45f,py+.3f},{px-.24f,py+.65f}};
        b2DistanceInput d={0};
        d.proxyA=b2MakeProxy(a,4,.07f);
        d.proxyB=b2MakeProxy(b,k+1,.22f);
        d.transform.q.c=1; d.useRadii=true;
        b2SimplexCache cache={0};
        b2DistanceOutput v=b2ComputeShapeDistance(&d,&cache,NULL,0);
        b2ShapeCastPairInput c={0};
        c.proxyA=d.proxyA;c.proxyB=d.proxyB;c.transform=d.transform;
        c.translationB=(b2Vec2){3.2f,.19f};c.maxFraction=x%2 ? 1.f : .53f;
        c.canEncroach=(y%2==0);
        b2CastOutput h=b2CastShape(&c);
        printf("%d %d %d %.9g %.9g %.9g %.9g %.9g %d %.9g %.9g %.9g %.9g %.9g\n",k,x,y,v.distance,v.pointA.x,v.pointA.y,v.pointB.x,v.pointB.y,h.hit,h.fraction,h.point.x,h.point.y,h.normal.x,h.normal.y);
    }
}
