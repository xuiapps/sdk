// Compile with the pinned Box2D sources using the command in TODO.md.
#include <box2d/collision.h>
#include <stdio.h>
extern int b2DynamicTree_Rebuild(b2DynamicTree*, bool);
typedef struct { int label; float fraction; } sample;
static float hit(const b2RayCastInput* input, int proxy, uint64_t label, void* context)
{
    (void)proxy;
    b2RayCastInput ray = *input;
    ray.origin.x -= 2*(int)(label%16);
    ray.origin.y -= 2*(int)(label/16);
    b2Polygon box = b2MakeBox(.5f,.5f);
    b2CastOutput out = b2CastRayPolygon(&box,&ray);
    if (!out.hit) return input->maxFraction;
    sample* result = context;
    result->fraction = out.fraction;
    result->label = (int)label;
    return out.fraction;
}
int main(void)
{
    b2DynamicTree* tree = b2CreateDynamicTree(4);
    for (int i=0;i<128;i++)
    {
        int label=(i*53)%128, x=2*(label%16), y=2*(label/16);
        b2CreateTreeProxy(tree,(b2AABB){{x-.5f,y-.5f},{x+.5f,y+.5f}},1u<<(label%3),label);
    }
    for (int pass=0;pass<2;pass++)
    {
        if (pass) b2DynamicTree_Rebuild(tree,true);
        for (int i=0;i<128;i++)
        {
            int ox=i%2 ? 35 : -4, oy=i%21-3, dx=i%2 ? -40 : 40, dy=i%13-6, mask=1<<(i%3);
            float max=i%4 ? 1.f : .35f;
            b2RayCastInput ray={{ox,oy},{dx,dy},max};
            sample result={-1,0};
            b2DynamicTree_CastRay(tree,&ray,mask,hit,&result);
            printf("%d %d %d %d %d %d %.6g %d %.9g\n",pass,ox,oy,dx,dy,mask,max,result.label,result.fraction);
        }
    }
    b2DestroyDynamicTree(tree);
}
