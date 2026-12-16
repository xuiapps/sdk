# Box2D-Lite attribution

Xui.Physics.Box2DLite contains a C# port of portions of Erin Catto’s Box2D-Lite. The upstream repository distributes an MIT license, and the original C++ files also carry the copyright and permission notices reproduced below. [Upstream project](https://github.com/erincatto/box2d-lite) · [MIT license reproduced with the port](Xui/Physics/Box2DLite/LICENSE)

| Xui source | Ported material | Box2D-Lite source |
| --- | --- | --- |
| Body.cs | Box mass and moment of inertia | [Body.cpp](https://github.com/erincatto/box2d-lite/blob/master/src/Body.cpp) |
| Collision.cs | Box face selection and incident-edge clipping | [Collide.cpp](https://github.com/erincatto/box2d-lite/blob/master/src/Collide.cpp) |
| World.cs | Sequential impulses, accumulated friction, warm starting and world stepping | [Arbiter.cpp](https://github.com/erincatto/box2d-lite/blob/master/src/Arbiter.cpp) · [World.cpp](https://github.com/erincatto/box2d-lite/blob/master/src/World.cpp) |
| Pivot.cs | Two-body point-to-point joint | [Joint.cpp](https://github.com/erincatto/box2d-lite/blob/master/src/Joint.cpp) |

Xui adds convex polygon bodies and contacts, a sweep broad phase, reusable managed buffers and a centre-to-centre damped spring.

## Original source-file notices

Body.cpp, Collide.cpp and Joint.cpp carry the first copyright line. Arbiter.cpp and World.cpp carry the second. Both groups carry the same permission text.

```text
Copyright (c) 2006-2007 Erin Catto http://www.gphysics.com
Copyright (c) 2006-2009 Erin Catto http://www.gphysics.com

Permission to use, copy, modify, distribute and sell this software
and its documentation for any purpose is hereby granted without fee,
provided that the above copyright notice appear in all copies.
Erin Catto makes no representations about the suitability
of this software for any purpose.
It is provided "as is" without express or implied warranty.
```
