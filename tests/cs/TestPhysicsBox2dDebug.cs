// What Phys2d.Debug draws of each kind of shape (polygons, circles, capsules, segments), and the profile and the counters of a world.
using Lub;

class TestPhysicsBox2dDebug : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var world = Phys2d.World("debug", new WorldOptions2d {
            Gravity = new Vec2(0, -10),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        Phys2d.Begin(world);

        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -1) });
        _ = Phys2d.Shape(ground, "box", new BoxShape2d { HalfSize = new Vec2(2, 0.1f) }, new ShapeOptions { Density = 0 });
        _ = Phys2d.Shape(ground, "rail", new SegmentShape2d(new Vec2(-2, 0.3f), new Vec2(2, 0.3f)), new ShapeOptions { });

        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(-0.5f, 1) });
        _ = Phys2d.Shape(ball, "circle", new CircleShape2d { Radius = 0.2f }, new ShapeOptions { Density = 1 });

        var capsuleBody = Phys2d.Body(world, "capsule", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0.6f, 1.2f) });
        _ = Phys2d.Shape(capsuleBody, "capsule", new CapsuleShape2d(new Vec2(-0.2f, 0), new Vec2(0.2f, 0), 0.1f), new ShapeOptions { Density = 1 });

        _ = Phys2d.Step(world, 1.0f / 60.0f);

        var dbg = Phys2d.Debug(world, new DebugOptions2d { Shapes = true, Bounds = true, Mass = true });
        Check.That(dbg.Polygons.Count >= 1, $"expected polygon data, got {dbg.Polygons.Count}");
        Check.That(dbg.Circles.Count >= 1, $"expected circle data, got {dbg.Circles.Count}");
        Check.That(dbg.Capsules.Count >= 1, $"expected capsule data, got {dbg.Capsules.Count}");
        Check.That(dbg.Segments.Count >= 1, $"expected segment data, got {dbg.Segments.Count}");
        var profile = Phys2d.Profile(world);
        if (profile.Step < 0)
        {
            Check.Fail("profile step missing");
            return;
        }
        var counters = Phys2d.Counters(world);
        Check.That(counters.Bodies >= 3, $"expected body counters, got {counters.Bodies}");
        Check.That(counters.Shapes >= 4, $"expected shape counters, got {counters.Shapes}");

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.01f, 0.015f, 0.02f) });
        Gfx.EndPass();

        Check.Pass();
    }
}
