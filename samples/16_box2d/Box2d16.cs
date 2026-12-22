// Four boxes fall on a floor and pile up, moved by the 2D physics. They light up for a moment when two things begin to touch.
// Run: lub samples/16_box2d/Box2d16.csproj
using Lub;
using Lubx;

// The same as V in data/16_color.vs.slang
record struct Vertex(Vec3 Position, float Pad, Color Color);

class Box2d16 : IGame
{
    const int Boxes = 4;
    static readonly Vec2 BoxHalf = new Vec2(0.26f, 0.26f);
    static readonly Vec2 FloorHalf = new Vec2(3.4f, 0.18f);

    // How many meters the screen shows on each side of its middle
    const float ViewX = 4;
    const float ViewY = 2.7f;

    // Ticks for which the boxes stay bright
    const int FlashTicks = 12;

    FixedStep step = new FixedStep { };
    int flash = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    public void Frame(float dt)
    {
        // step catches up when the screen is slow, so the world takes one step at a time
        var world = Phys2d.World("box2d16",
            new WorldOptions2d { Gravity = new Vec2(0, -10), FixedDt = step.TickDt(), MaxSteps = 1 });
        step.Add(dt);
        while (step.Next()) Tick(world);

        // The world has nothing in it before the first tick
        if (Phys2d.FindBody(world, "ground") is not { } ground) return;
        List<Vertex> vertices = [];
        AddBox(vertices, Phys2d.BodyState(ground), FloorHalf, new Color(0.28f, 0.33f, 0.36f));
        var blue = new Color(flash > 0 ? 0.32f : 0.20f, 0.62f, 0.88f);
        for (var i = 0; i < Boxes; i++)
        {
            if (Phys2d.FindBody(world, $"box:{i}") is { } box) AddBox(vertices, Phys2d.BodyState(box), BoxHalf, blue);
        }

        if (Assets.Shader("box2d16_color", "data/16_color.vs.slang", "data/16_color.fs.slang") is not { } shader) return;
        var all = Gfx.FrameData(vertices);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.03f, 0.04f, 0.055f) });
        Gfx.Draw(shader, vertices.Count, [new Binding("verts", all)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    // The bodies are declared in every tick, like what is on the GPU in every frame. What has a new key is made, and what
    // is not declared any more goes away. Position and Angle say where a body begins: after that, the physics moves it.
    void Tick(WorldRef2d world)
    {
        Phys2d.Begin(world);

        var ground = Phys2d.Body(world, "ground", new BodyOptions2d { Position = new Vec2(0, -1.55f) });
        _ = Phys2d.Shape(ground, "floor", new BoxShape2d { HalfSize = FloorHalf },
            new ShapeOptions { Density = 0, Friction = 0.85f, ContactEvents = true });

        for (var i = 0; i < Boxes; i++)
        {
            var box = Phys2d.Body(world, $"box:{i}", new BodyOptions2d
            {
                Type = Phys2dBodyType.Dynamic,
                Position = new Vec2(i % 2 == 0 ? -0.18f : 0.18f, -0.95f + i * 0.58f),
                Angle = (i - 1) * 0.08f,
            });
            _ = Phys2d.Shape(box, "solid", new BoxShape2d { HalfSize = BoxHalf },
                new ShapeOptions { Friction = 0.65f, ContactEvents = true });
        }

        _ = Phys2d.Step(world, step.TickDt());

        if (Phys2d.Contacts(world, Phys2dEventKind.Begin).Count > 0) flash = FlashTicks;
        if (flash > 0) flash--;
    }

    static void AddBox(List<Vertex> vertices, BodyState2d body, Vec2 half, Color color)
    {
        var a = OnScreen(body, new Vec2(-half.X, -half.Y));
        var b = OnScreen(body, new Vec2(half.X, -half.Y));
        var c = OnScreen(body, new Vec2(half.X, half.Y));
        var d = OnScreen(body, new Vec2(-half.X, half.Y));
        List<Vec3> corners = [a, b, c, a, c, d];
        foreach (var corner in corners) vertices.Add(new Vertex(corner, 0, color));
    }

    // Where a point of the body is on the screen, which goes from -1 to 1
    static Vec3 OnScreen(BodyState2d body, Vec2 point)
    {
        var cos = Math.Cos(body.Angle);
        var sin = Math.Sin(body.Angle);
        var x = body.Position.X + cos * point.X - sin * point.Y;
        var y = body.Position.Y + sin * point.X + cos * point.Y;
        return new Vec3(x / ViewX, y / ViewY, 0);
    }
}
