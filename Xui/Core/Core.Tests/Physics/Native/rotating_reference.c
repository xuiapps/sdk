// Build with the pinned v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <math.h>
#include <stdio.h>

static b2Rot rotation(float angle) { return (b2Rot){cosf(angle), sinf(angle)}; }

int main(void)
{
    b2Vec2 wall[] = {{-.025f,-.8f},{.025f,-.8f},{.025f,.8f},{-.025f,.8f}};
    b2Vec2 box[] = {{-2,-.04f},{2,-.04f},{2,.04f},{-2,.04f}};
    b2Vec2 segment[] = {{-2,0},{2,0}};
    for (int capsule = 0; capsule < 2; ++capsule)
    for (int direction = -1; direction <= 1; direction += 2)
    for (int path = 0; path < 4; ++path)
    {
        float wallX = path == 2 ? 2.4f : 1.96f;
        float dx = path == 1 ? .35f : 0;
        float angle = direction * (path == 3 ? 6.2831853f : 1.5707963f);
        float start = direction * -.78539816f;
        b2TOIInput input = {0};
        input.proxyA = b2MakeProxy(wall, 4, 0);
        input.proxyB = capsule ? b2MakeProxy(segment, 2, .06f) : b2MakeProxy(box, 4, 0);
        input.sweepA.c1 = input.sweepA.c2 = (b2Vec2){wallX,0};
        input.sweepA.q1 = input.sweepA.q2 = rotation(0);
        input.maxFraction = 1;
        float hit = 1;
        // Match constant angular speed by subdividing native's normalized rotation interpolation.
        for (int i = 0; i < 64; ++i)
        {
            float t = i / 64.f, end = (i + 1) / 64.f;
            input.sweepB.c1 = (b2Vec2){dx*t,0};
            input.sweepB.c2 = (b2Vec2){dx*end,0};
            input.sweepB.q1 = rotation(start + angle*t);
            input.sweepB.q2 = rotation(start + angle*end);
            b2TOIOutput out = b2ComputeTimeOfImpact(&input);
            if (out.state == b2_toiStateHit || out.state == b2_toiStateOverlapped)
            {
                hit = (i + out.fraction) / 64.f;
                break;
            }
            if (out.state != b2_toiStateSeparated) return 1;
        }
        printf("%d %d %d %.8f\n", capsule,direction,path,hit);
    }
}
