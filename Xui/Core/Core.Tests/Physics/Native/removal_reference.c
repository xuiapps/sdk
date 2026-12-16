// Build against the pinned checkout using the command in the physics port guide.
#include <box2d/box2d.h>
#include <stdio.h>

static void sample(b2WorldId w)
{
    b2World_Step(w,1.f/240,1);
    b2ContactEvents contacts = b2World_GetContactEvents(w);
    b2SensorEvents sensors = b2World_GetSensorEvents(w);
    printf("%d %d %d %d\n",contacts.beginCount,contacts.endCount,sensors.beginCount,sensors.endCount);
}

int main(void)
{
    b2WorldDef wd = b2DefaultWorldDef();
    wd.gravity = (b2Vec2){0,0};
    b2WorldId w = b2CreateWorld(&wd);
    b2BodyDef bd = b2DefaultBodyDef();
    b2ShapeDef sd = b2DefaultShapeDef();
    sd.enableSensorEvents = true;
    sd.enableContactEvents = true;
    b2Circle circle = {{0,0},1};
    b2CreateCircleShape(b2CreateBody(w,&bd),&sd,&circle);
    bd.position.x = 2;
    sd.isSensor = true;
    // Mask away static scenery. Only the visitor belongs to category 2.
    sd.filter.maskBits = 2;
    b2BodyId sensor = b2CreateBody(w,&bd);
    b2CreateCircleShape(sensor,&sd,&circle);
    sd.isSensor = false;
    sd.filter = b2DefaultFilter();
    sd.filter.categoryBits = 2;
    bd.type = b2_dynamicBody;
    for (int i=0; i<3; i++)
    {
        b2BodyId visitor = b2CreateBody(w,&bd);
        b2CreateCircleShape(visitor,&sd,&circle);
        sample(w);
        sample(w);
        if (i==2) b2DestroyBody(sensor);
        b2DestroyBody(visitor);
        sample(w);
        sample(w);
    }
    b2DestroyWorld(w);
}
