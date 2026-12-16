// Compile with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/collision.h>
#include <stdio.h>
#include <stdint.h>
static uint32_t state = 901;
static float coordinate(void) { state = 1664525u * state + 1013904223u; return ((int)(state >> 24)-128)/32.f; }
int main(void)
{
    for(int row=0; row<128; row++)
    {
        b2Vec2 p[8]; int count = 3 + row % 6;
        for(int i=0;i<count;i++) {p[i].x=coordinate(); p[i].y=coordinate();}
        if(row%4==0) p[count-1]=p[0];
        if(row%5==0) for(int i=0;i<count;i++) p[i].y=.001f*p[i].y;
        b2Hull h=b2ComputeHull(p,count);
        printf("%d",count);
        for(int i=0;i<count;i++) printf(" %.9g %.9g",p[i].x,p[i].y);
        printf(" %d %d",h.count,b2ValidateHull(&h));
        for(int i=0;i<h.count;i++) printf(" %.9g %.9g",h.points[i].x,h.points[i].y);
        puts("");
    }
}
