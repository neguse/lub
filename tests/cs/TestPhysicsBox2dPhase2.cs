// Phys2d: round trip of world / shape / body info, the declared state of bodies (awake, enabled, sleep), forces and velocities that wait for Step, chains, sensor / body events, the Raycast / Overlap / ShapeCast queries, and a shape that is declared again with other options.
using Lub;

class TestPhysicsBox2dPhase2 : IGame
{
    int frame = 0;
    bool sawSensor = false;
    bool sawBodyMove = false;
    bool checkedQueries = false;

    static bool Near(float a, float b)
    {
        return Math.Abs(a - b) < 0.001f;
    }

    static ShapeRef2d Named(BodyRef2d body, string key) =>
        Phys2d.FindShape(body, key) ?? throw new Exception($"no shape {key}");

    static List<ShapeView2d> Segments(BodyRef2d body, string chain) =>
        Phys2d.ChainSegments(Phys2d.FindChain(body, chain) ?? throw new Exception($"no chain {chain}"));

    static string SegmentMaterials(BodyRef2d body, string chain) =>
        Segments(body, chain).Select(segment => $"{segment.MaterialId}").Join(",");

    static bool HasShape(List<ShapeView2d> items, string body, string shape)
    {
        foreach (var item in items)
        {
            if (item.Body == body && item.Shape == shape && item.Valid)
                return true;
        }
        return false;
    }

    static readonly Vec2 rayFrom = new Vec2(0, 1);
    static readonly Vec2 rayTranslation = new Vec2(0, -2);
    static readonly CollisionFilter groundOnly = new CollisionFilter(1, 1);

    static List<ShapeView2d> Around(WorldRef2d world, float x, float y) =>
        Phys2d.OverlapBounds(world, new Bounds2d(new Vec2(x - 0.05f, y - 0.05f), new Vec2(x + 0.05f, y + 0.05f)), CollisionFilter.Default);

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame = frame + 1;

        var world = Phys2d.World("phase2", new WorldOptions2d
        {
            Gravity = new Vec2(0, 0),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        if (frame == 1)
        {
            Check.That(Phys2d.StepInfo(world) == new StepInfo(0, 0, false, 0, 0, 0, 0, 0, 0, 0), "StepInfo before the first Step is not 0");
            Phys2d.Step(world, 0);
            Check.That(Phys2d.StepInfo(world).Steps == 0, "a Step of no time without Begin did a step");
        }
        Phys2d.Begin(world);
        var worldInfo = Phys2d.WorldInfo(world);
        if (!Near(worldInfo.FixedDt, 1.0f / 60.0f)
            || worldInfo.Substeps != 4
            || worldInfo.MaxSteps != 1
            || worldInfo.Gravity != new Vec2(0, 0))
        {
            Check.Fail("world info did not round-trip declaration");
            return;
        }

        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Shape(ground, "floor", new SegmentShape2d(new Vec2(-3, -0.5f), new Vec2(3, -0.5f)), new ShapeOptions { Filter = new CollisionFilter(1, CollisionFilter.All) });

        var sensor = Phys2d.Body(world, "sensor", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Shape(sensor, "zone", new BoxShape2d { HalfSize = new Vec2(0.3f, 0.35f) }, new ShapeOptions
        {
            Sensor = true,
            SensorEvents = true,
            Filter = new CollisionFilter(4, CollisionFilter.All),
        });

        var rock = Phys2d.Body(world, "rock", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(2, 0) });
        Phys2d.Shape(rock, "hull", new PolygonShape2d([new Vec2(-0.3f, -0.2f), new Vec2(0.35f, -0.15f), new Vec2(0.2f, 0.25f), new Vec2(-0.25f, 0.3f)], 0.01f), new ShapeOptions { Filter = new CollisionFilter(8, CollisionFilter.All) });

        var terrain = Phys2d.Body(world, "terrain", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Chain(terrain, "path", [new Vec2(-3, -0.8f), new Vec2(-1, -0.8f), new Vec2(1, -0.8f), new Vec2(3, -0.8f)], new ChainOptions2d
        {
            Version = 1,
            MaterialName = "terrain",
            Materials = [
                new SurfaceMaterial(0.7f, 0, 9),
                new SurfaceMaterial(0.7f, 0, 9),
                new SurfaceMaterial(0.7f, 0, 9),
                new SurfaceMaterial(0.7f, 0, 9),
            ],
            Friction = 0.7f,
            Filter = new CollisionFilter(0x10, CollisionFilter.All),
        });
        // Far from everything else: these only show which material each segment takes
        var marks = Phys2d.Body(world, "marks", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(100, 0) });
        Phys2d.Chain(marks, "open", [new Vec2(0, 0), new Vec2(1, 0), new Vec2(2, 0), new Vec2(3, 0), new Vec2(4, 0)], new ChainOptions2d
        {
            Materials = [
                new SurfaceMaterial(0.6f, 0, 11),
                new SurfaceMaterial(0.6f, 0, 12),
                new SurfaceMaterial(0.6f, 0, 13),
                new SurfaceMaterial(0.6f, 0, 14),
                new SurfaceMaterial(0.6f, 0, 15),
            ],
        });
        Phys2d.Chain(marks, "loop", [new Vec2(0, 10), new Vec2(1, 10), new Vec2(1, 11), new Vec2(0, 11)], new ChainOptions2d
        {
            Loop = true,
            Materials = [
                new SurfaceMaterial(0.6f, 0, 21),
                new SurfaceMaterial(0.6f, 0, 22),
                new SurfaceMaterial(0.6f, 0, 23),
                new SurfaceMaterial(0.6f, 0, 24),
            ],
        });

        var mover = Phys2d.Body(world, "mover", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            FixedRotation = true,
            Position = new Vec2(-1, 0),
        });
        var sleepy = Phys2d.Body(world, "sleepy", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            Awake = false,
            Position = new Vec2(-2.5f, 1.0f),
        });
        Phys2d.Shape(sleepy, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { Density = 1 });
        var disabled = Phys2d.Body(world, "disabled", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            Enabled = false,
            Position = new Vec2(-2.5f, 1.5f),
        });
        Phys2d.Shape(disabled, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { Density = 1 });
        var nosleep = Phys2d.Body(world, "nosleep", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            Sleep = false,
            SleepThreshold = 0.2f,
            Position = new Vec2(-2.8f, 2.0f),
        });
        Phys2d.Shape(nosleep, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { Density = 1 });
        Phys2d.Shape(mover, "capsule", new CapsuleShape2d(new Vec2(-0.15f, 0), new Vec2(0.15f, 0), 0.1f), new ShapeOptions
        {
            Density = 1,
            Tag = "player",
            MaterialName = "player",
            MaterialId = 7,
            ContactEvents = true,
            HitEvents = true,
            SensorEvents = true,
            PreSolve = true,
            Filter = new CollisionFilter(2, CollisionFilter.All),
        });
        var preCommandVelocity = Phys2d.BodyState(mover);
        Phys2d.AddImpulse(mover, new Vec2(0.001f, 0));
        Phys2d.SetVelocity(mover, new Vec2(2.0f, 0), 0);
        Phys2d.SetMass(mover, 2.0f, 1.0f, new Vec2(0.05f, 0));
        var queuedVelocity = Phys2d.BodyState(mover);
        if (!Near(queuedVelocity.Velocity.X, preCommandVelocity.Velocity.X) || !Near(queuedVelocity.Velocity.Y, preCommandVelocity.Velocity.Y))
        {
            Check.Fail("queued velocity command applied before step");
            return;
        }
        if (sawSensor && sawBodyMove && checkedQueries)
        {
            var before = Named(mover, "capsule");
            Phys2d.Shape(mover, "capsule", new CapsuleShape2d(new Vec2(-0.15f, 0), new Vec2(0.15f, 0), 0.1f), new ShapeOptions
            {
                Density = 1.25f,
                Friction = 0.25f,
                Restitution = 0.4f,
                MaterialName = "runtime",
                MaterialId = 11,
                Filter = new CollisionFilter(0x20, 0x20),
            });
            Check.That(Named(mover, "capsule") == before, "other options made another shape");
            var runtimeInfo = Phys2d.ShapeInfo(before);
            if (runtimeInfo.View.MaterialName != "runtime"
                || runtimeInfo.View.MaterialId != 11
                || !Near(runtimeInfo.Friction, 0.25f)
                || !Near(runtimeInfo.Restitution, 0.4f)
                || !Near(runtimeInfo.Density, 1.25f))
            {
                Check.Fail("the new material options of a shape did not round-trip");
                return;
            }
            if (runtimeInfo.Filter != new CollisionFilter(0x20, 0x20))
            {
                Check.Fail("the new filter options of a shape did not round-trip");
                return;
            }
            if (runtimeInfo.ContactEvents || runtimeInfo.HitEvents || runtimeInfo.SensorEvents || runtimeInfo.PreSolve)
            {
                Check.Fail("the new event options of a shape did not round-trip");
                return;
            }
            Check.Pass();
            return;
        }
        Phys2d.Step(world, 1.0f / 60.0f);
        var floorShape = Named(ground, "floor");
        var sensorShape = Named(sensor, "zone");
        var moverShape = Named(mover, "capsule");
        var info = Phys2d.StepInfo(world);
        if (info.Steps != 1)
        {
            Check.Fail($"unexpected step count: {info.Steps}");
            return;
        }
        var sleepyPose = Phys2d.BodyState(sleepy);
        if (sleepyPose.Awake != false)
        {
            Check.Fail("body awake runtime declaration did not apply");
            return;
        }
        Check.That(HasShape(Around(world, -2.5f, 1.0f), "sleepy", "solid"), "a query missed a body that sleeps");
        Check.That(!HasShape(Around(world, -2.5f, 1.5f), "disabled", "solid"), "a query found a body that is not enabled");
        var chainSegments = Segments(terrain, "path");
        if (chainSegments.Count != 1 || chainSegments[0].Chain != "path")
        {
            Check.Fail("chain segment enumeration missing terrain segment");
            return;
        }
        if (chainSegments[0].MaterialName != "terrain" || chainSegments[0].MaterialId != 9)
        {
            Check.Fail($"chain segment metadata/material missing: material={chainSegments[0].MaterialName} material_id={chainSegments[0].MaterialId}");
            return;
        }
        // A segment takes the material of the point it starts at. The end points of an open chain are ghosts, so its segments start at the 2nd and 3rd points
        Check.That(SegmentMaterials(marks, "open") == "12,13", $"open chain segment materials: got {SegmentMaterials(marks, "open")}, want 12,13");
        Check.That(SegmentMaterials(marks, "loop") == "21,22,23,24", $"loop chain segment materials: got {SegmentMaterials(marks, "loop")}, want 21,22,23,24");
        var terrainShapes = Phys2d.BodyShapes(terrain);
        if (terrainShapes.Count != 1 || terrainShapes[0].Chain != "path")
        {
            Check.Fail("body shape enumeration missing chain segment");
            return;
        }
        var moverShapes = Phys2d.BodyShapes(mover);
        if (moverShapes.Count != 1 || moverShapes[0].Shape != "capsule")
        {
            Check.Fail("body shape enumeration missing mover capsule");
            return;
        }
        var moverInfo = Phys2d.ShapeInfo(moverShape);
        var floorInfo = Phys2d.ShapeInfo(floorShape);
        if (!Near(floorInfo.Density, 1))
        {
            Check.Fail("the default density was not 1");
            return;
        }
        if (!moverInfo.View.Valid
            || moverInfo.View.Body != "mover"
            || moverInfo.View.Shape != "capsule"
            || moverInfo.Kind != Phys2dShapeKind.Capsule
            || moverInfo.View.Tag != "player"
            || moverInfo.View.MaterialName != "player"
            || moverInfo.View.MaterialId != 7)
        {
            Check.Fail("shape info identity/material metadata missing");
            return;
        }
        if (!Near(moverInfo.Density, 1)
            || moverInfo.Sensor
            || !moverInfo.ContactEvents
            || !moverInfo.HitEvents
            || !moverInfo.SensorEvents
            || !moverInfo.PreSolve)
        {
            Check.Fail("shape info physical/event flags missing");
            return;
        }
        if (moverInfo.Filter != new CollisionFilter(2, CollisionFilter.All))
        {
            Check.Fail("shape info filter missing");
            return;
        }
        if (moverInfo.Bounds.Min.X >= moverInfo.Bounds.Max.X)
        {
            Check.Fail("shape info aabb missing");
            return;
        }
        if (!Phys2d.ShapeTestPoint(sensorShape, new Vec2(0, 0)))
        {
            Check.Fail("shape test_point missed sensor center");
            return;
        }
        if (!Phys2d.ShapeTestPoint(Named(rock, "hull"), new Vec2(2, 0)))
        {
            Check.Fail("polygon test_point missed rock center");
            return;
        }
        var sensorAabb = Phys2d.ShapeInfo(sensorShape).Bounds;
        if (sensorAabb.Min.X > -0.29f || sensorAabb.Max.X < 0.29f)
        {
            Check.Fail("shape aabb missing sensor extents");
            return;
        }
        var closest = Phys2d.ShapeClosestPoint(sensorShape, new Vec2(1, 0));
        if (closest.X < 0.25f || closest.X > 0.36f)
        {
            Check.Fail($"shape closest_point unexpected x={closest.X}");
            return;
        }
        if (Phys2d.ShapeRaycast(floorShape, rayFrom, rayTranslation) is not { } shapeHit || shapeHit.Point.Y > -0.49f || shapeHit.Point.Y < -0.51f)
        {
            Check.Fail("shape raycast missed floor");
            return;
        }
        // The floor is 3/4 of the way along the ray, out of reach for half of the ray, and 5/6 of the way along 9/10 of it
        Check.That(Near(shapeHit.Fraction, 0.75f), $"shape raycast fraction: got {shapeHit.Fraction}");
        Check.That(Phys2d.ShapeRaycast(floorShape, rayFrom, rayTranslation * 0.5f) == null, "half of the ray hit the floor");
        if (Phys2d.ShapeRaycast(floorShape, rayFrom, rayTranslation * 0.9f) is { } near)
            Check.That(Near(near.Fraction, 0.75f / 0.9f) && Near(near.Point.Y, -0.5f), $"shape raycast with 0.9 of the ray: got {near.Fraction} at y {near.Point.Y}");
        else
            Check.Fail("0.9 of the ray missed the floor");
        var velocity = Phys2d.BodyState(mover);
        if (velocity.Velocity.X <= 0)
        {
            Check.Fail("velocity readback did not move right");
            return;
        }
        var mass = Phys2d.Mass(mover);
        if (!Near(mass.Mass, 2.0f))
        {
            Check.Fail("mass readback missing");
            return;
        }
        if (!Near(mass.Inertia, 1.0f) || !Near(mass.LocalCenter.X, 0.05f))
        {
            Check.Fail("mass data override did not round-trip");
            return;
        }
        var center = Phys2d.Mass(mover).Center;
        var worldOrigin = Phys2d.WorldPoint(mover, new Vec2(0, 0));
        var localOrigin = Phys2d.LocalPoint(mover, worldOrigin);
        if (!Near(localOrigin.X, 0) || !Near(localOrigin.Y, 0))
        {
            Check.Fail("point conversion did not round-trip");
            return;
        }
        var velocityAtCenter = Phys2d.VelocityAt(mover, center);
        if (velocityAtCenter.X <= 0)
        {
            Check.Fail("point velocity readback missing");
            return;
        }

        foreach (var ev in Phys2d.BodyEvents(world))
        {
            if (ev.Body == "mover")
                sawBodyMove = true;
        }

        foreach (var ev in Phys2d.Sensors(world, Phys2dEventKind.Begin))
        {
            if (ev.Sensor.Body == "sensor" && ev.Sensor.Shape == "zone" && ev.Visitor.Body == "mover")
                sawSensor = true;
        }

        if (!checkedQueries)
        {
            if (Phys2d.Raycast(world, rayFrom, rayTranslation, groundOnly) is not { } hit || hit.Shape.Body != "ground" || hit.Shape.Shape != "floor")
            {
                Check.Fail("closest raycast missed ground");
                return;
            }
            var hits = Phys2d.RaycastAll(world, rayFrom, rayTranslation, groundOnly);
            Check.That(hits.Any(h => h.Shape.Body == "ground"), "raycast_all missed ground");
            var overlaps = Phys2d.OverlapBounds(world, new Bounds2d(new Vec2(-0.4f, -0.4f), new Vec2(0.4f, 0.4f)), new CollisionFilter(1, 4));
            Check.That(HasShape(overlaps, "sensor", "zone"), "overlap_bounds missed sensor zone");
            if (Phys2d.ShapeCast(world, new CircleShape2d { Radius = 0.1f, Center = rayFrom }, rayTranslation, groundOnly) is not { } cast || cast.Shape.Body != "ground" || cast.Shape.Shape != "floor")
            {
                Check.Fail("closest shape_cast missed ground");
                return;
            }
            var castHits = Phys2d.ShapeCastAll(world, new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f), Center = rayFrom }, rayTranslation, groundOnly);
            Check.That(castHits.Any(h => h.Shape.Body == "ground"), "shape_cast_all missed ground");
            checkedQueries = true;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.02f, 0.02f, 0.025f) });
        Gfx.EndPass();

        if (frame > 120)
        {
            var pose = Phys2d.BodyState(mover);
            Check.Fail($"sensor/body events not observed sensor={sawSensor} body_move={sawBodyMove} x={pose.Position.X}");
        }
    }
}
