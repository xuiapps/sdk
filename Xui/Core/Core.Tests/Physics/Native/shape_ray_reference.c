// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    b2Polygon box=b2MakeBox(1,.5f);
    b2Capsule capsule={{-.8f,-.2f},{.8f,.2f},.35f};
    b2Segment edge={{1,0},{-1,0}};
    for(int shape=0;shape<3;shape++)
    for(int x=-4;x<=4;x++)
    for(int y=-3;y<=3;y++)
    {
        b2RayCastInput ray={{x*.5f,y*.5f},{2.5f,-1.25f},1};
        b2CastOutput out=shape==0 ? b2CastRayPolygon(&box,&ray) :
            shape==1 ? b2CastRayCapsule(&capsule,&ray) : b2CastRaySegment(&edge,&ray,true);
        printf("%d %d %d %d %.8g %.8g %.8g %.8g %.8g\n",shape,x,y,out.hit,out.fraction,
            out.point.x,out.point.y,out.normal.x,out.normal.y);
    }
}
