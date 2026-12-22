// CastMover, CollideMover and Explode of Phys2d.
using Lub;

class TestPhysicsBox2dPhase3 : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var world = Phys2d.World("phase3", new WorldOptions2d {
            Gravity = new Vec2(0, 0),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        Phys2d.Begin(world);

        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -0.2f) });
        _ = Phys2d.Shape(ground, "solid", new BoxShape2d { HalfSize = new Vec2(4, 0.2f) }, new ShapeOptions { Filter = new CollisionFilter(1, CollisionFilter.All) });

        var ball = Phys2d.Body(world, "ball", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(1, 0.6f) });
        _ = Phys2d.Shape(ball, "solid", new CircleShape2d { Radius = 0.2f }, new ShapeOptions { Density = 1, Filter = new CollisionFilter(2, CollisionFilter.All) });

        var groundOnly = new CollisionFilter(1, 1);
        var cast = Phys2d.CastMover(world, new CapsuleShape2d(new Vec2(0, 1.2f), new Vec2(0, 2.0f), 0.2f), new Vec2(0, -2.0f), groundOnly);
        Check.That(cast > 0 && cast < 1, $"cast_mover fraction out of range: {cast}");

        var planes = Phys2d.CollideMover(world, new CapsuleShape2d(new Vec2(0, 0.1f), new Vec2(0, 0.9f), 0.2f), groundOnly);
        Check.That(planes.Count >= 1 && planes.All(plane => plane.Shape.Body == "ground"), $"collide_mover: {planes.Count} planes, want those of the ground");

        Phys2d.Explode(world, new Vec2(0, 0.6f), 2, 0, 20);
        _ = Phys2d.Step(world, 1.0f / 60.0f);

        var state = Phys2d.BodyState(ball);
        Check.That(state.Velocity.X > 0.1f, $"explode did not push ball outward: vx={state.Velocity.X}");

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.015f, 0.015f, 0.02f) });
        Gfx.EndPass();

        Check.Pass();
    }
}
