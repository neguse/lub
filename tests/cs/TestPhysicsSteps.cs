// The same fixed steps give the same world to the last bit, whether one Step runs four of them or four Steps run one each: how many a Step runs is up to how fast the machine draws.
// And what the functions of Step answer gets to boxes that do not move, too.
using Lub;

class TestPhysicsSteps : IGame
{
    const float tick = 1.0f / 64;
    const int ticks = 256;

    // What changes on the way, when half of the time is over
    const int nothing = 0;
    const int friction = 1;
    const int functions = 2;
    const int noFunctions = 3;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static int asked = 0;

    // Not the same each time
    static float Mix()
    {
        asked++;
        return asked % 100 < 50 ? 0.6f : 0.1f;
    }

    static bool Mixes(int change, bool late) => change == functions && late || change == noFunctions && !late;

    static float Slip(int change, bool late) => change == friction && late ? 0.05f : 0.6f;

    // A pile of boxes that another one hits, and that comes to rest
    static List<BodyState2d> Run2d(string name, int perStep, int change)
    {
        var world = Phys2d.World(name, new WorldOptions2d { FixedDt = tick, MaxSteps = 4 });
        List<BodyRef2d> boxes = [];
        asked = 0;
        for (int t = 0; t < ticks; t += perStep)
        {
            bool late = t >= ticks / 2;
            Phys2d.Begin(world);
            boxes.Clear();
            var floor = Phys2d.Body(world, "floor", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -1) });
            Phys2d.Shape(floor, "box", new BoxShape2d { HalfSize = new Vec2(10, 1) }, new ShapeOptions { });
            for (int i = 0; i < 7; i++)
            {
                var place = i < 6 ? new Vec2(0, 0.25f + i * 0.5f) : new Vec2(-4, 1);
                var speed = i < 6 ? new Vec2(0, 0) : new Vec2(12, 2);
                var box = Phys2d.Body(world, $"box{i}", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = place, Velocity = speed });
                Phys2d.Shape(box, "box", new BoxShape2d { HalfSize = new Vec2(0.25f, 0.25f) }, new ShapeOptions { Friction = Slip(change, late) });
                boxes.Add(box);
            }
            if (Mixes(change, late)) Phys2d.Step(world, tick * perStep, friction: (a, b) => Mix());
            else Phys2d.Step(world, tick * perStep);
        }
        List<BodyState2d> states = [];
        foreach (var box in boxes) states.Add(Phys2d.BodyState(box));
        return states;
    }

    static List<BodyState3d> Run3d(string name, int perStep, int change)
    {
        var world = Phys3d.World(name, new WorldOptions3d { FixedDt = tick, MaxSteps = 4 });
        List<BodyRef3d> boxes = [];
        asked = 0;
        for (int t = 0; t < ticks; t += perStep)
        {
            bool late = t >= ticks / 2;
            Phys3d.Begin(world);
            boxes.Clear();
            var floor = Phys3d.Body(world, "floor", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = new Vec3(0, -1, 0) });
            Phys3d.Shape(floor, "box", new BoxShape3d { HalfSize = new Vec3(10, 1, 10) }, new ShapeOptions { });
            for (int i = 0; i < 7; i++)
            {
                var place = i < 6 ? new Vec3(0, 0.25f + i * 0.5f, 0) : new Vec3(0.1f, 1, -4);
                var speed = i < 6 ? new Vec3(0, 0, 0) : new Vec3(0, 2, 12);
                var box = Phys3d.Body(world, $"box{i}", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = place, Velocity = speed });
                Phys3d.Shape(box, "box", new BoxShape3d { HalfSize = Vec3.Splat(0.25f) }, new ShapeOptions { Friction = Slip(change, late) });
                boxes.Add(box);
            }
            if (Mixes(change, late)) Phys3d.Step(world, tick * perStep, friction: (a, b) => Mix());
            else Phys3d.Step(world, tick * perStep);
        }
        List<BodyState3d> states = [];
        foreach (var box in boxes) states.Add(Phys3d.BodyState(box));
        return states;
    }

    // Boxes at rest on a slope, that start to slide when what holds them goes. "awake" and "asleep" have no friction: the function of the first Steps holds them, and nothing after it.
    // "asleep" sleeps when the function goes, and is woken later. "rough" has friction of its own, and loses it later.
    static readonly List<string> held = ["awake", "asleep", "rough"];

    static void Hold(string what, int t, float speed, bool awake)
    {
        string at = $"{what} at {t}: {speed} m/s, awake: {awake}";
        if (t == ticks) Check.That(awake != what.Contains("asleep") && Math.Abs(speed) < 0.01f, $"{at}, want it held");
        if (t == 2 * ticks && !what.Contains("awake")) Check.That(Math.Abs(speed) < 0.01f, $"{at}, want it held");
        if (t == 2 * ticks + 32) Check.That(speed > 1.4f, $"{at}, want it to slide");
    }

    static void Held2d()
    {
        var world = Phys2d.World("held", new WorldOptions2d { Gravity = new Vec2(3, -10), FixedDt = tick });
        for (int t = 0; t <= 2 * ticks + 32; t++)
        {
            float grip = t < 2 * ticks ? 1 : 0;
            Phys2d.Begin(world);
            var floor = Phys2d.Body(world, "floor", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -1) });
            Phys2d.Shape(floor, "box", new BoxShape2d { HalfSize = new Vec2(50, 1) }, new ShapeOptions { });
            for (int i = 0; i < held.Count; i++)
            {
                var box = Phys2d.Body(world, held[i], new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(-4 * i, 0.25f), Sleep = held[i] == "asleep" });
                Phys2d.Shape(box, "box", new BoxShape2d { HalfSize = new Vec2(0.25f, 0.25f) }, new ShapeOptions { Friction = held[i] == "rough" ? grip : 0 });
                var state = Phys2d.BodyState(box);
                Hold($"2d {held[i]}", t, state.Velocity.X, state.Awake);
                if (t == 2 * ticks) Phys2d.AddForce(box, new Vec2(0, 0));
            }
            // And one on a chain that loses the friction
            Phys2d.Chain(floor, "chain", [new Vec2(20, 11), new Vec2(10, 11), new Vec2(-10, 11), new Vec2(-20, 11)], new ChainOptions2d { Friction = grip });
            var above = Phys2d.Body(world, "above", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 10.25f), Sleep = false });
            Phys2d.Shape(above, "box", new BoxShape2d { HalfSize = new Vec2(0.25f, 0.25f) }, new ShapeOptions { });
            Hold("2d on a chain", t, Phys2d.BodyState(above).Velocity.X, true);
            if (t < ticks) Phys2d.Step(world, tick, friction: (a, b) => 0.8f);
            else Phys2d.Step(world, tick);
        }
    }

    static void Held3d()
    {
        var world = Phys3d.World("held", new WorldOptions3d { Gravity = new Vec3(3, -10, 0), FixedDt = tick });
        for (int t = 0; t <= 2 * ticks + 32; t++)
        {
            float grip = t < 2 * ticks ? 1 : 0;
            Phys3d.Begin(world);
            var floor = Phys3d.Body(world, "floor", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = new Vec3(0, -1, 0) });
            Phys3d.Shape(floor, "box", new BoxShape3d { HalfSize = new Vec3(50, 1, 50) }, new ShapeOptions { });
            for (int i = 0; i < held.Count; i++)
            {
                var box = Phys3d.Body(world, held[i], new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(-4 * i, 0.25f, 0), Sleep = held[i] == "asleep" });
                Phys3d.Shape(box, "box", new BoxShape3d { HalfSize = Vec3.Splat(0.25f) }, new ShapeOptions { Friction = held[i] == "rough" ? grip : 0 });
                var state = Phys3d.BodyState(box);
                Hold($"3d {held[i]}", t, state.Velocity.X, state.Awake);
                if (t == 2 * ticks) Phys3d.AddForce(box, new Vec3(0, 0, 0));
            }
            if (t < ticks) Phys3d.Step(world, tick, friction: (a, b) => 0.8f);
            else Phys3d.Step(world, tick);
        }
    }

    // A box that lies on a floor falls when preSolve lets it through.
    static void Dropped()
    {
        var world2 = Phys2d.World("dropped", new WorldOptions2d { FixedDt = tick });
        var world3 = Phys3d.World("dropped", new WorldOptions3d { FixedDt = tick });
        for (int t = 0; t < 2 * ticks; t++)
        {
            Phys2d.Begin(world2);
            var floor2 = Phys2d.Body(world2, "floor", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -1) });
            Phys2d.Shape(floor2, "box", new BoxShape2d { HalfSize = new Vec2(10, 1) }, new ShapeOptions { });
            var box2 = Phys2d.Body(world2, "box", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(0, 0.25f), Sleep = false });
            Phys2d.Shape(box2, "box", new BoxShape2d { HalfSize = new Vec2(0.25f, 0.25f) }, new ShapeOptions { PreSolve = true });
            Phys2d.Step(world2, tick, preSolve: c => t < ticks);

            Phys3d.Begin(world3);
            var floor3 = Phys3d.Body(world3, "floor", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = new Vec3(0, -1, 0) });
            Phys3d.Shape(floor3, "box", new BoxShape3d { HalfSize = new Vec3(10, 1, 10) }, new ShapeOptions { });
            var box3 = Phys3d.Body(world3, "box", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(0, 0.25f, 0), Sleep = false });
            Phys3d.Shape(box3, "box", new BoxShape3d { HalfSize = Vec3.Splat(0.25f) }, new ShapeOptions { PreSolve = true });
            Phys3d.Step(world3, tick, preSolve: c => t < ticks);

            float y2 = Phys2d.BodyState(box2).Position.Y;
            float y3 = Phys3d.BodyState(box3).Position.Y;
            if (t == ticks - 1) Check.That(y2 > 0.2f && y3 > 0.2f, $"boxes on the floor are at {y2} and {y3}");
            if (t == 2 * ticks - 1) Check.That(y2 < -5 && y3 < -5, $"boxes that are let through the floor are at {y2} and {y3}");
        }
    }

    static void Same(string what, int differ)
    {
        Check.That(differ == 0, $"{what}: {differ} of 7 boxes are not the same after 1 Step of 4 as after 4 of 1");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        List<string> names = ["nothing changes", "the friction changes", "a function comes", "a function goes"];
        for (int change = nothing; change <= noFunctions; change++)
        {
            int differ = 0;
            var whole2 = Run2d($"whole{change}", 4, change);
            var split2 = Run2d($"split{change}", 1, change);
            for (int i = 0; i < 7; i++) if (whole2[i] != split2[i]) differ++;
            Same($"2d, {names[change]}", differ);

            differ = 0;
            var whole3 = Run3d($"whole{change}", 4, change);
            var split3 = Run3d($"split{change}", 1, change);
            for (int i = 0; i < 7; i++) if (whole3[i] != split3[i]) differ++;
            Same($"3d, {names[change]}", differ);
        }
        Held2d();
        Held3d();
        Dropped();
        Check.Pass();
    }
}
