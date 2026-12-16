// Build with the Box2D v3.2.0 fixture command in the port ledger.
#include <box2d/box2d.h>
#include <math.h>
#include <stdio.h>

static b2Rot rotation(float angle) { return (b2Rot){cosf(angle), sinf(angle)}; }

int main(void)
{
    b2Vec2 arm[] = {{-2,-.04f},{2,-.04f},{2,.04f},{-2,.04f}};
    b2Vec2 courier[] = {{-.12f,-.35f},{.12f,-.35f},{.12f,.35f},{-.12f,.35f}};
    for (int sign = -1; sign <= 1; sign += 2)
    for (int spin = -1; spin <= 1; spin++)
    for (int path = 0; path < 5; path++)
    {
        float x = path == 1 ? 2.7f : path == 2 ? -2.7f : path == 3 ? -1.9f : 1.9f;
        float turn = sign * (path == 4 ? 6.2831853f : 1.5707963f);
        b2TOIInput in = {0};
        in.proxyA = b2MakeProxy(arm, 4, 0);
        in.proxyB = b2MakeProxy(courier, 4, 0);
        in.maxFraction = 1;
        float hit = 1;
        for (int i = 0; i < 128; i++) {
            float t = i / 128.f, end = (i + 1) / 128.f;
            in.sweepA.c1 = (b2Vec2){.18f*t, .1f*t};
            in.sweepA.c2 = (b2Vec2){.18f*end, .1f*end};
            in.sweepB.c1 = (b2Vec2){x, .7f-1.4f*t};
            in.sweepB.c2 = (b2Vec2){x, .7f-1.4f*end};
            in.sweepA.q1 = rotation(-sign*.78539816f + turn*t);
            in.sweepA.q2 = rotation(-sign*.78539816f + turn*end);
            in.sweepB.q1 = rotation(.1f + spin*1.1f*t);
            in.sweepB.q2 = rotation(.1f + spin*1.1f*end);
            b2TOIOutput out = b2ComputeTimeOfImpact(&in);
            if (out.state == b2_toiStateHit || out.state == b2_toiStateOverlapped) {
                hit = (i + out.fraction) / 128.f;
                break;
            }
            if (out.state != b2_toiStateSeparated) return 1;
        }
        printf("%d %d %.3f %.8f %.8f\n", sign, spin, x, turn, hit);
    }
}
