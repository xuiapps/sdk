// Build against the pinned checkout using the command in the physics port guide.
#include <box2d/box2d.h>
#include <inttypes.h>
#include <stdio.h>

static void sample(b2WorldId world, b2ShapeId shape, uint64_t category, uint64_t mask, int group)
{
    b2Shape_SetFilter(shape, (b2Filter){category, mask, group});
    int begins = 0, ends = 0;
    for (int i = 0; i < 4; i++)
    {
        b2World_Step(world, 1.f / 240, 1);
        b2ContactEvents events = b2World_GetContactEvents(world);
        begins += events.beginCount;
        ends += events.endCount;
    }
    printf("%" PRIu64 " %" PRIu64 " %d %d %d\n", category, mask, group, begins, ends);
}

int main(void)
{
    b2WorldDef def = b2DefaultWorldDef();
    def.gravity = (b2Vec2){0,0};
    def.enableSleep = false;
    b2WorldId world = b2CreateWorld(&def);
    b2BodyDef body = b2DefaultBodyDef();
    b2Circle circle = {{0,0}, 1};
    b2ShapeDef shape = b2DefaultShapeDef();
    shape.enableContactEvents = true;
    shape.filter = (b2Filter){1,2,7};
    b2CreateCircleShape(b2CreateBody(world,&body), &shape, &circle);
    body.type = b2_dynamicBody;
    body.position.x = 2;
    shape.filter = (b2Filter){2,1,0};
    b2ShapeId moving = b2CreateCircleShape(b2CreateBody(world,&body), &shape, &circle);
    sample(world,moving,2,1,0);
    sample(world,moving,2,1,0);
    sample(world,moving,4,0,0);
    sample(world,moving,4,0,7);
    sample(world,moving,4,0,7);
    sample(world,moving,4,0,-7);
    sample(world,moving,2,1,0);
    sample(world,moving,6,1,0);
    b2DestroyWorld(world);
}
