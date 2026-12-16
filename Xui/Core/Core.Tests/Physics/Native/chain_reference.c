// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    for(int bend=-1; bend<=1; bend++)
    for(int ix=-5; ix<=5; ix++)
    for(int iy=-2; iy<=3; iy++)
    {
        b2ChainSegment edge = {.ghost1={2,bend},.segment={{1,0},{-1,0}},.ghost2={-2,bend}};
        b2Circle ball = {{ix*.25f,iy*.125f},.33f};
        b2LocalManifold m = b2CollideChainSegmentAndCircle(&edge,&ball,b2Transform_identity);
        printf("%d %d %d %d %.9g %.9g %.9g %.9g %.9g\n",bend,ix,iy,m.pointCount,m.normal.x,m.normal.y,
            m.points[0].point.x,m.points[0].point.y,m.points[0].separation);
    }
}
