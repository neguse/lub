// The functions that Phys2d.Step takes (filter, preSolve, friction, restitution).
// Checks that filter and preSolve can disable a collision, that the mixers are called, what the shapes and contacts given to them say, that a call of Phys2d from inside each of them is an error of the frame, and that a Step without functions no longer calls those of the Step before.
using Lub;

class TestPhysicsBox2dCallbacks : IGame
{
    static readonly List<string> kinds = ["filter", "preSolve", "friction", "restitution"];
    int frame = 0;
    int errorStep = 0;
    int errorCalls = 0;
    bool errorPassed = false;
    int filterCalls = 0;
    int preSolveCalls = 0;
    int frictionCalls = 0;
    int restitutionCalls = 0;
    bool sawCallbackMetadata = false;
    bool sawPreSolvePoint = false;
    bool sawEventPoint = false;
    bool sawEventMetadata = false;

    static bool Pair(ShapeView2d a, ShapeView2d b, string lhs, string rhs)
    {
        return (a.Body == lhs && b.Body == rhs) || (a.Body == rhs && b.Body == lhs);
    }

    bool OnFilter(ShapeView2d a, ShapeView2d b)
    {
        filterCalls++;
        if (Pair(a, b, "ghost", "wall"))
        {
            var ghost = a.Body == "ghost" ? a : b;
            var wall = a.Body == "wall" ? a : b;
            sawCallbackMetadata = sawCallbackMetadata
                || (ghost.Tag == "ghost_shape"
                    && ghost.MaterialName == "ghost_material"
                    && ghost.MaterialId == 5
                    && wall.Tag == "wall_shape"
                    && wall.MaterialName == "wall_material"
                    && wall.MaterialId == 3);
            return false;
        }
        return true;
    }

    bool OnPreSolve(Contact2d contact)
    {
        preSolveCalls++;
        if (Pair(contact.A, contact.B, "pass", "wall"))
        {
            // pass comes along y = 0 and meets the left face of the wall (x = -0.08)
            var p = contact.Point;
            sawPreSolvePoint = sawPreSolvePoint || (contact.PointCount > 0 && p.X > -0.2f && p.X < 0.0f && Math.Abs(p.Y) < 0.1f);
            return false;
        }
        return true;
    }

    float MixFriction(MaterialValue a, MaterialValue b)
    {
        frictionCalls++;
        if (a.MaterialId == 7 || b.MaterialId == 7)
            return 0.25f;
        return Math.Sqrt((a.Value) * (b.Value));
    }

    float MixRestitution(MaterialValue a, MaterialValue b)
    {
        restitutionCalls++;
        if (a.MaterialId == 7 || b.MaterialId == 7)
            return 0.1f;
        return Math.Max(a.Value, b.Value);
    }

    // Phys2d must not be called in here: the call stops the function.
    bool Illegal()
    {
        errorCalls++;
        _ = Phys2d.World("callback_illegal", new WorldOptions2d { });
        errorPassed = true;
        return true;
    }

    static WorldOptions2d Options() => new WorldOptions2d
    {
        Gravity = new Vec2(0, 0),
        FixedDt = 1.0f / 60.0f,
        Substeps = 4,
        MaxSteps = 1,
        Sleep = false,
    };

    static WorldRef2d DeclareErrorPair(string kind)
    {
        var world = Phys2d.World($"callback_error_{kind}", Options());
        Phys2d.Begin(world, prune: false);
        var wall = Phys2d.Body(world, "wall", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Shape(wall, "solid", new BoxShape2d { HalfSize = new Vec2(0.25f, 0.25f) }, new ShapeOptions { ContactEvents = true, PreSolve = true });
        var box = Phys2d.Body(world, "box", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 0) });
        Phys2d.Shape(box, "solid", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { Density = 1, ContactEvents = true, PreSolve = true });
        return world;
    }

    // One function in each frame, for an error stops the frame.
    void StepWithError(string kind)
    {
        var world = DeclareErrorPair(kind);
        var dt = 1.0f / 60.0f;
        Check.Error($"Phys2d.World from {kind}", "cannot be called from a function of Step");
        switch (kind)
        {
            case "filter": Phys2d.Step(world, dt, filter: (a, b) => Illegal()); break;
            case "preSolve": Phys2d.Step(world, dt, preSolve: contact => Illegal()); break;
            case "friction": Phys2d.Step(world, dt, friction: (a, b) => Illegal() ? 1 : 0); break;
            default: Phys2d.Step(world, dt, restitution: (a, b) => Illegal() ? 1 : 0); break;
        }
    }

    void StepWithoutFunctions()
    {
        var before = errorCalls;
        foreach (var kind in kinds) Phys2d.Step(DeclareErrorPair(kind), 1.0f / 60.0f);
        Check.That(before >= 4 && !errorPassed, "an error in a function of Step did not stop the function");
        Check.That(errorCalls == before, "a Step without functions called those of the Step before");
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (errorStep < kinds.Count)
        {
            errorStep++;
            StepWithError(kinds[errorStep - 1]);
            return;
        }
        if (frame == 0) StepWithoutFunctions();
        frame++;

        var world = Phys2d.World("callbacks", Options());
        Phys2d.Begin(world);

        var wall = Phys2d.Body(world, "wall", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Shape(wall, "solid", new BoxShape2d { HalfSize = new Vec2(0.08f, 2.0f) }, new ShapeOptions
        {
            Tag = "wall_shape",
            Friction = 0.8f,
            Restitution = 0.0f,
            MaterialName = "wall_material",
            MaterialId = 3,
            ContactEvents = true,
            PreSolve = true,
        });

        var ghost = Phys2d.Body(world, "ghost", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            FixedRotation = true,
            Position = new Vec2(-1.0f, 1.2f),
            Velocity = new Vec2(3.0f, 0),
        });
        Phys2d.Shape(ghost, "solid", new BoxShape2d { HalfSize = new Vec2(0.08f, 0.08f) }, new ShapeOptions
        {
            Tag = "ghost_shape",
            Density = 1,
            MaterialName = "ghost_material",
            MaterialId = 5,
            PreSolve = true,
            Filter = new CollisionFilter(0x20, CollisionFilter.All),
        });

        var pass = Phys2d.Body(world, "pass", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            FixedRotation = true,
            Position = new Vec2(-1.0f, 0.0f),
            Velocity = new Vec2(3.0f, 0),
        });
        Phys2d.Shape(pass, "solid", new BoxShape2d { HalfSize = new Vec2(0.08f, 0.08f) }, new ShapeOptions
        {
            Tag = "pass_shape",
            Density = 1,
            MaterialName = "pass_material",
            MaterialId = 6,
            PreSolve = true,
        });

        var mix = Phys2d.Body(world, "mix", new BodyOptions2d
        {
            Type = Phys2dBodyType.Dynamic,
            FixedRotation = true,
            Position = new Vec2(-1.0f, -1.2f),
            Velocity = new Vec2(3.0f, 0),
        });
        Phys2d.Shape(mix, "solid", new BoxShape2d { HalfSize = new Vec2(0.08f, 0.08f) }, new ShapeOptions
        {
            Tag = "mix_shape",
            Density = 1,
            Friction = 0.2f,
            Restitution = 0.3f,
            MaterialName = "mix_material",
            MaterialId = 7,
            ContactEvents = true,
            PreSolve = true,
        });

        Phys2d.Step(world, 1.0f / 60.0f,
            filter: (a, b) => OnFilter(a, b),
            preSolve: contact => OnPreSolve(contact),
            friction: (a, b) => MixFriction(a, b),
            restitution: (a, b) => MixRestitution(a, b));

        foreach (var e in Phys2d.Contacts(world, Phys2dEventKind.Begin))
        {
            if (Pair(e.A, e.B, "mix", "wall"))
            {
                var mixShape = e.A.Body == "mix" ? e.A : e.B;
                sawEventMetadata = sawEventMetadata
                    || (mixShape.Tag == "mix_shape" && mixShape.MaterialName == "mix_material" && mixShape.MaterialId == 7);
                // mix comes along y = -1.2 and meets the left face of the wall (x = -0.08), so the normal is along x
                sawEventPoint = sawEventPoint
                    || (e.Point.X > -0.2f && e.Point.X < 0.0f && Math.Abs(e.Point.Y + 1.2f) < 0.1f && Math.Abs(Math.Abs(e.Normal.X) - 1.0f) < 0.01f && Math.Abs(e.Normal.Y) < 0.01f);
            }
        }

        if (frame < 48)
        {
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.015f, 0.015f, 0.02f) });
            Gfx.EndPass();
            return;
        }

        var ghostState = Phys2d.BodyState(ghost);
        var passState = Phys2d.BodyState(pass);
        Check.That(filterCalls >= 1, "custom filter did not run");
        Check.That(preSolveCalls >= 1, "pre_solve did not run");
        Check.That(frictionCalls >= 1, "friction mixer did not run");
        Check.That(restitutionCalls >= 1, "restitution mixer did not run");
        Check.That(sawCallbackMetadata, "callback shape metadata was not exposed");
        Check.That(sawPreSolvePoint, "pre_solve did not get the contact point on the wall");
        Check.That(sawEventMetadata, "event shape metadata was not copied");
        Check.That(sawEventPoint, "begin event did not carry the contact point and normal on the wall");
        var overlaps = Phys2d.OverlapBounds(world, new Bounds2d(new Vec2(-0.1f, -2.0f), new Vec2(0.1f, 2.0f)), CollisionFilter.Default);
        var sawQueryMetadata = false;
        foreach (var hit in overlaps)
        {
            if (hit.Body == "wall" && hit.Tag == "wall_shape" && hit.MaterialName == "wall_material" && hit.MaterialId == 3)
                sawQueryMetadata = true;
        }
        Check.That(sawQueryMetadata, "query shape metadata was not exposed");
        Check.That(ghostState.Position.X > 0.2f, $"custom filter did not let ghost pass wall: x={ghostState.Position.X}");
        Check.That(passState.Position.X > 0.2f, $"pre_solve did not disable wall solve: x={passState.Position.X}");

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.015f, 0.015f, 0.02f) });
        Gfx.EndPass();
        Check.Pass();
    }
}
