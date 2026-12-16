// Reference the first return to the impact band using pinned Box2D v3.2.0 GJK.
#include <box2d/box2d.h>
#include <math.h>
#include <stdio.h>

int main(void)
{
    b2Vec2 box[] = {{-2,-.04f},{2,-.04f},{2,.04f},{-2,.04f}};
    b2Vec2 segment[] = {{-2,0},{2,0}};
    b2Vec2 origin = {0,0};
    for (int capsule = 0; capsule <= 1; ++capsule)
    for (int direction = -1; direction <= 1; direction += 2)
    for (int quarters = 1; quarters <= 8; quarters *= 2)
    {
        b2DistanceInput input = {0};
        input.proxyA = b2MakeProxy(&origin, 1, .07f);
        input.proxyB = capsule ? b2MakeProxy(segment, 2, .06f) : b2MakeProxy(box, 4, 0);
        input.transform.p = (b2Vec2){-1.7f, direction * (capsule ? .125f : .105f)};
        b2SimplexCache cache = {0};
        float target = input.proxyA.radius + input.proxyB.radius - .005f;
        bool departed = false;
        float hit = 1;
        for (int i = 0; i <= 16384; ++i)
        {
            float t = i / 16384.f;
            float angle = t * direction * quarters * 1.5707963268f;
            input.transform.q = (b2Rot){cosf(angle), sinf(angle)};
            float distance = b2ComputeShapeDistance(&input, &cache, NULL, 0).distance;
            if (departed && distance <= target + .00125f) { hit = t; break; }
            if (distance > target + .005f) departed = true;
        }
        if (!departed) return 1;
        printf("%d %d %d %.8f\n", capsule, direction, quarters, hit);
    }
}
