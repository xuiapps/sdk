// Build with the pinned Box2D sources using the command in the port checklist.
#include <box2d/collision.h>
#include <inttypes.h>
#include <stdio.h>

static bool collect(int proxy, uint64_t label, void* context)
{
    (void)proxy;
    *(uint64_t*)context |= UINT64_C(1) << label;
    return true;
}

static void query(b2DynamicTree* tree, int x, int y, int width, int height, uint64_t mask)
{
    uint64_t hits = 0;
    b2AABB bounds = {{x,y}, {x+width,y+height}};
    b2DynamicTree_OverlapAABB(tree, bounds, mask, collect, &hits);
    printf("q %d %d %d %d %" PRIu64 " %" PRIu64 "\n", x, y, width, height, mask, hits);
}

int main(void)
{
    b2DynamicTree* tree = b2CreateDynamicTree(4);
    int proxies[48];
    query(tree, 0, 0, 0, 0, UINT64_MAX);
    for (int i = 0; i < 48; ++i)
    {
        int x = (i % 12) * 2, y = (i / 12) * 2;
        uint64_t category = UINT64_C(1) << (i % 4);
        b2AABB bounds = {{x,y},{x+2,y+2}};
        proxies[i] = b2CreateTreeProxy(tree, bounds, category, i);
        printf("c %d %d %d 2 2 %" PRIu64 "\n", i, x, y, category);
    }
    query(tree, 8, 2, 6, 3, 15);
    query(tree, 8, 2, 0, 0, 15);
    for (int i = 0; i < 48; i += 3)
    {
        int x = i - 16;
        b2AABB bounds = {{x,-3},{x+1,0}};
        b2DynamicTree_MoveProxy(tree, proxies[i], bounds);
        printf("m %d %d -3 1 3\n", i, x);
        query(tree, x, -1, 4, 4, 5);
    }
    for (int i = 0; i < 48; i++)
    {
        b2DestroyTreeProxy(tree, proxies[i]);
        printf("d %d\n", i);
        query(tree, 0, 0, 24, 8, 15);
    }
    proxies[0] = b2CreateTreeProxy(tree, (b2AABB){{-2,-2},{0,0}}, UINT64_MAX, 0);
    puts("c 0 -2 -2 2 2 18446744073709551615");
    query(tree, 0, 0, 0, 0, UINT64_C(1)<<63);
    query(tree, 0, 0, 0, 0, 0);
    b2DestroyDynamicTree(tree);
}
