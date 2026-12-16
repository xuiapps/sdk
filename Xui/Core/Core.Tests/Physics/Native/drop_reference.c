// Rebuild using the circle fixture command in the port checklist, substituting drop_reference.
#include <box2d/box2d.h>
#include <stdio.h>

int main(void)
{
    b2WorldDef settings = b2DefaultWorldDef();
    settings.gravity.y = -9.81f;
    settings.enableSleep = false;
    b2WorldId world = b2CreateWorld(&settings);
    b2BodyDef body = b2DefaultBodyDef();
    body.position.y = -.5f;
    b2BodyId floor = b2CreateBody(world, &body);
    b2ShapeDef shape = b2DefaultShapeDef();
    b2Polygon base = b2MakeBox(5, .5f);
    b2CreatePolygonShape(floor, &shape, &base);
    body.position.y = 2;
    body.type = b2_dynamicBody;
    b2BodyId box = b2CreateBody(world, &body);
    b2Polygon square = b2MakeBox(.5f, .5f);
    b2CreatePolygonShape(box, &shape, &square);
    for (int step = 1; step <= 480; step++)
    {
        b2World_Step(world, 1.0f / 240, 1);
        if (step == 1 || step == 60 || step == 120 || step == 180 || step == 480)
            printf("%d %.9g %.9g\n", step, b2Body_GetPosition(box).y, b2Body_GetLinearVelocity(box).y);
    }
    b2DestroyWorld(world);
}
