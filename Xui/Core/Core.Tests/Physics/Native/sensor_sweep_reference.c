// Probe native v3.2.0 geometry throughout a transit. Native sensor events sample the final pose.
#include <box2d/box2d.h>
#include <math.h>
#include <stdio.h>

int main(void)
{
    b2Vec2 triangle[] = {{-1,-1},{1,-1},{0,2}};
    b2Vec2 axis[] = {{-.5f,0},{.5f,0}};
    for (int direction = -1; direction <= 1; direction += 2)
    for (int lane = -2; lane <= 3; lane++)
    {
        b2DistanceInput input = {0};
        input.proxyA = b2MakeProxy(triangle, 3, 0);
        input.proxyB = b2MakeProxy(axis, 2, .2f);
        input.transform.q = (b2Rot){cosf(.6f), sinf(.6f)};
        input.useRadii = true;
        b2SimplexCache cache = {0};
        int entry = -1, exit = -1;
        for (int tick = 0; tick <= 16384; tick++)
        {
            float t = tick / 16384.f;
            input.transform.p = (b2Vec2){direction * (8*t-4), lane * .8f};
            bool inside = b2ComputeShapeDistance(&input,&cache,NULL,0).distance < 10.f / 8388608.f;
            if (inside && entry < 0) entry = tick;
            if (!inside && entry >= 0 && exit < 0) exit = tick;
        }
        printf("%d %d %d %d\n",direction,lane,entry,exit);
    }
}
