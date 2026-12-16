// Build against the pinned upstream checkout; see Xui/Physics/Box2D/TODO.md.
#include <box2d/collision.h>
#include <stdio.h>

static void ray(float x, float y, float dx, float dy, float limit)
{
    b2Circle circle = {{1, -2}, 1.5f};
    b2RayCastInput input = {{x,y}, {dx,dy}, limit};
    b2CastOutput hit = b2CastRayCircle(&circle, &input);
    printf("ray %.9g %.9g %.9g %.9g %.9g %d %.9g %.9g %.9g %.9g %.9g\n",
           x,y,dx,dy,limit,hit.hit,hit.normal.x,hit.normal.y,hit.point.x,hit.point.y,hit.fraction);
}

static void pair(int capsule, float x, float y, float c, float s)
{
    b2Transform transform = {{x,y}, {c,s}};
    b2Circle a = {{0,0}, 1}, b = {{.5f,0}, .5f};
    b2Capsule rail = {{-1,0},{1,0},.5f};
    b2LocalManifold m = capsule ? b2CollideCapsuleAndCircle(&rail,&b,transform)
                                : b2CollideCircles(&a,&b,transform);
    b2LocalManifoldPoint p = m.points[0];
    printf("%s %.9g %.9g %.9g %.9g %d %.9g %.9g %.9g %.9g %.9g %u\n",
           capsule ? "capsule" : "circle",x,y,c,s,m.pointCount,m.normal.x,m.normal.y,
           p.point.x,p.point.y,p.separation,(unsigned)p.id);
}

int main(void)
{
    ray(-3,-2,8,0,1); ray(-3,-.5f,8,0,1); ray(-3,-2,8,0,.2f);
    ray(1,-2,0,0,1); ray(2.5f,-2,0,0,1); ray(.5f,-2,0,3,1);
    ray(-2,1,5,-4,1); ray(-2,-4,-1,0,1); ray(1,-2,1e-20f,0,1);
    pair(0,-.5f,0,1,0); pair(0,1.01f,0,1,0); pair(0,1.03f,0,1,0);
    pair(0,.6f,.2f,0,1); pair(0,1,0,1,0);
    pair(1,0,.2f,0,1); pair(1,-2.1f,0,1,0); pair(1,1.25f,.2f,1,0);
    pair(1,.5f,2,1,0); pair(1,.5f,0,1,0);
    return 0;
}
