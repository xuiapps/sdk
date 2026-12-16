// Fixed-step overlap trace. Compile with the pinned sources as described in TODO.md.
#include <box2d/box2d.h>
#include <stdio.h>

int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef();
    wd.gravity = (b2Vec2){0,0};
    b2WorldId world = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    b2ShapeDef sd = b2DefaultShapeDef();
    sd.isSensor = true;
    sd.enableSensorEvents = true;
    b2Polygon box = b2MakeBox(1,1);
    b2ShapeId sensor = b2CreatePolygonShape(b2CreateBody(world,&bd), &sd, &box);
    bd.type = b2_dynamicBody;
    bd.position.x = -3;
    bd.linearVelocity.x = 2;
    sd.isSensor = false;
    b2Circle circle = {{0,0},.5f};
    b2ShapeId visitor = b2CreateCircleShape(b2CreateBody(world,&bd), &sd, &circle);
    for (int i=0; i<24; i++)
    {
        if (i == 9 || i == 12)
        {
            b2Filter f = b2Shape_GetFilter(visitor);
            f.maskBits = i == 9 ? 0 : UINT64_MAX;
            b2Shape_SetFilter(visitor,f);
        }
        b2World_Step(world,.125f,1);
        b2SensorEvents events = b2World_GetSensorEvents(world);
        printf("%d %d %d %d\n",i, events.beginCount, events.endCount, b2Shape_GetSensorCapacity(sensor));
    }
    b2DestroyWorld(world);

    // Probe a rotated capsule against a triangle, including end caps and edge crossings.
    world = b2CreateWorld(&wd);
    bd = b2DefaultBodyDef();
    sd = b2DefaultShapeDef();
    sd.isSensor = true;
    sd.enableSensorEvents = true;
    b2Vec2 vertices[] = {{-1,-1},{1,-1},{0,2}};
    b2Hull hull = b2ComputeHull(vertices,3);
    b2Polygon triangle = b2MakePolygon(&hull,0);
    sensor = b2CreatePolygonShape(b2CreateBody(world,&bd),&sd,&triangle);
    sd.isSensor = false;
    b2BodyId probe = b2CreateBody(world,&bd);
    b2Capsule capsule = {{-.6f,0},{.6f,0},.2f};
    b2CreateCapsuleShape(probe,&sd,&capsule);
    for (int angle=0; angle<3; angle++)
        for (int y=-5; y<=8; y++)
            for (int x=-6; x<=6; x++)
            {
                b2Body_SetTransform(probe,(b2Vec2){x*.31f,y*.31f},b2MakeRot(.7f*angle));
                b2World_Step(world,.01f,1);
                printf("%d %d %d %d\n",angle,x,y,b2Shape_GetSensorCapacity(sensor));
            }
    b2DestroyWorld(world);
}
