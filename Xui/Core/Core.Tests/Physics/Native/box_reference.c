// Build against the pinned native checkout using the command in the port checklist.
#include <box2d/collision.h>
#include <stdio.h>

static void pair(float x, float y)
{
    b2Polygon shape = b2MakeBox(.5f, .5f);
    b2Transform transform = {{x,y}, {1,0}};
    b2LocalManifold m = b2CollidePolygons(&shape, &shape, transform);
    printf("%.9g %.9g %d", x, y, m.pointCount);
    for (int i = 0; i < m.pointCount; i++) printf(" %u", (unsigned)m.points[i].id);
    puts("");
}

int main(void)
{
    pair(1.01f, 1.01f);
    pair(-1.01f, 1.01f);
    pair(1.01f, -1.01f);
    pair(-1.01f, -1.01f);
    pair(1.018f, 1.018f);
    pair(1.01f, .25f);
}
