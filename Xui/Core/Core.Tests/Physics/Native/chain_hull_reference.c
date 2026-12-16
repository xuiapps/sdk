// Build with the v3.2.0 fixture flags in the port ledger.
#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    for (int shape=0; shape<2; ++shape)
    for (int bend=-1; bend<=1; ++bend)
    for (int x=-6; x<=6; ++x)
    for (int y=-1; y<=2; ++y)
    {
        b2ChainSegment chain={.ghost1={2,bend},.segment={{1,0},{-1,0}},.ghost2={-2,bend}};
        b2SimplexCache cache={0};
        b2Vec2 p={.25f*x,.13f*y};
        b2Transform xf={p,{.96f,.28f}};
        b2Capsule cap={{-.35f,0},{.35f,0},.17f};
        b2Polygon box=b2MakeBox(.35f,.2f);
        box.radius=.06f;
        b2LocalManifold m=shape ? b2CollideChainSegmentAndPolygon(&chain,&box,xf,&cache)
                                : b2CollideChainSegmentAndCapsule(&chain,&cap,xf,&cache);
        printf("%d %d %d %d %d %.9g %.9g",shape,bend,x,y,m.pointCount,m.normal.x,m.normal.y);
        for(int i=0;i<m.pointCount;i++)
            printf(" %d %.9g %.9g %.9g",m.points[i].id,m.points[i].point.x,m.points[i].point.y,m.points[i].separation);
        puts("");
    }
}
