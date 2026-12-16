// Build against the pinned native checkout using the command in the port checklist.
#include <box2d/box2d.h>
#include <stdio.h>

static b2BodyId body(b2WorldId world, b2BodyType type, float x, float y)
{
    b2BodyDef def = b2DefaultBodyDef();
    def.type = type;
    def.position = (b2Pos){x, y};
    def.enableContactRecycling = false;
    return b2CreateBody(world, &def);
}

int main(void)
{
    b2WorldDef def = b2DefaultWorldDef();
    def.gravity.y = -9.81f;
    def.enableSleep = false;
    def.enableContinuous = false;
    b2WorldId world = b2CreateWorld(&def);
    b2ShapeDef shape = b2DefaultShapeDef();
    shape.material.friction = .5f;
    b2Polygon floor = b2MakeBox(15, .5f);
    b2CreatePolygonShape(body(world, b2_staticBody, 12, -.5f), &shape, &floor);
    b2Capsule plinth = {{-3,0},{3,0},.25f};
    b2CreateCapsuleShape(body(world, b2_staticBody, 12, .25f), &shape, &plinth);
    b2Polygon box = b2MakeBox(.6f, .6f);
    b2BodyId blocks[3];
    shape.density = .55f / (1.2f * 1.2f);
    for (int i = 0; i < 3; i++)
    {
        blocks[i] = body(world, b2_dynamicBody, 12, 1.1f + 1.2f * i);
        b2CreatePolygonShape(blocks[i], &shape, &box);
    }
    for (int i = 0; i < 120; i++) b2World_Step(world, 1.f / 240, 1);
    b2BodyId stone = body(world, b2_dynamicBody, 2, 2.4f);
    b2Circle ball = {{0,0}, .32f};
    shape.density = 1.6f / (B2_PI * .32f * .32f);
    shape.material.restitution = .45f;
    b2CreateCircleShape(stone, &shape, &ball);
    b2Body_SetLinearVelocity(stone, (b2Vec2){16, .2f});
    for (int step = 0; step <= 1200; step++)
    {
        if (step % 24 == 0 || (step >= 130 && step <= 143))
        {
            printf("%d", step);
            for (int i = 0; i < 3; i++)
            {
                b2Pos pos = b2Body_GetPosition(blocks[i]);
                printf(" %.9g %.9g %.9g", pos.x, pos.y, b2Rot_GetAngle(b2Body_GetRotation(blocks[i])));
            }
            if (step >= 137 && step <= 139)
            {
                b2ContactData data[4];
                int count = b2Body_GetContactData(stone, data, 4);
                for (int j = 0; j < count; j++)
                {
                    b2Manifold manifold = data[j].manifold;
                    for (int k = 0; k < manifold.pointCount; k++)
                        printf(" %u %.9g", (unsigned)manifold.points[k].id, manifold.points[k].normalImpulse);
                }
                count = b2Body_GetContactData(blocks[0], data, 4);
                for (int j = 0; j < count; j++)
                {
                    b2BodyId a = b2Shape_GetBody(data[j].shapeIdA);
                    b2BodyId b = b2Shape_GetBody(data[j].shapeIdB);
                    if (!B2_ID_EQUALS(a, blocks[1]) && !B2_ID_EQUALS(b, blocks[1])) continue;
                    b2Manifold manifold = data[j].manifold;
                    printf(" %d", manifold.pointCount);
                    for (int k = 0; k < manifold.pointCount; k++)
                        printf(" %u %.9g", (unsigned)manifold.points[k].id, manifold.points[k].normalImpulse);
                }
            }
            puts("");
        }
        b2World_Step(world, 1.f / 240, 1);
    }
    b2DestroyWorld(world);
}
