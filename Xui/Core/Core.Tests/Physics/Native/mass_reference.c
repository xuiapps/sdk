// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/collision.h>
#include <stdio.h>
int main(void)
{
    b2Vec2 vertices[]={{1,2},{4,2},{3,4},{1.5f,5}};
    b2Hull h=b2ComputeHull(vertices,4);
    for(int shape=0;shape<3;shape++)
    for(int skin=0;skin<4;skin++)
    {
        float r=.1f*(skin+1);
        b2Polygon poly=b2MakePolygon(&h,r); b2Capsule cap={vertices[0],vertices[1],r}; b2Circle ball={vertices[0],r};
        b2MassData m=shape==0 ? b2ComputeCircleMass(&ball,1.7f) : shape==1 ? b2ComputeCapsuleMass(&cap,1.7f) : b2ComputePolygonMass(&poly,1.7f);
        printf("%d %d %.8g %.8g %.8g %.8g\n",shape,skin,m.mass,m.center.x,m.center.y,m.rotationalInertia);
    }
}
