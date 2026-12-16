// Rebuild using the circle fixture command in the port checklist, substituting bounce_reference.
#include <box2d/box2d.h>
#include <stdio.h>

int main(void)
{
    b2WorldDef settings = b2DefaultWorldDef();
    settings.gravity.y = -9.81f;
    settings.enableSleep = false;
    b2WorldId world = b2CreateWorld(&settings);
    b2BodyDef body = b2DefaultBodyDef();
    // Match the managed scalar path, which rebuilds contact geometry each step.
    body.enableContactRecycling = false;
    body.position.y = -.5f;
    b2BodyId floor = b2CreateBody(world, &body);
    b2ShapeDef shape = b2DefaultShapeDef();
    b2Capsule base = {{-5,0},{5,0},.5f};
    b2CreateCapsuleShape(floor, &shape, &base);
    body.position.y = 2;
    body.type = b2_dynamicBody;
    b2BodyId box = b2CreateBody(world, &body);
    shape.material.restitution = .65f;
    b2Circle ball = {{0,0},.5f};
    b2CreateCircleShape(box, &shape, &ball);
    for (int step = 1; step <= 720; step++)
    {
        b2World_Step(world, 1.0f / 240, 1);
        printf("%d %.9g %.9g\n", step, b2Body_GetPosition(box).y, b2Body_GetLinearVelocity(box).y);
    }
    b2DestroyWorld(world);
}
