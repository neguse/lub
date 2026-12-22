// The 64 bits of a collision filter: a ray hits what has a bit of its mask as category, up to the highest one.
using Lub;

class TestBitMask : IGame
{
    const long High = 1L << 63;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static bool Hits(WorldRef2d world, float y, long mask) =>
        Phys2d.Raycast(world, new Vec2(0, y), new Vec2(2, 0), new CollisionFilter(1, mask)) != null;

    static void Box(WorldRef2d world, string key, float y, long category)
    {
        var body = Phys2d.Body(world, key, new BodyOptions2d { Position = new Vec2(1, y) });
        _ = Phys2d.Shape(body, key, new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) },
            new ShapeOptions { Filter = new CollisionFilter(category, CollisionFilter.All) });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var world = Phys2d.World("bits", new WorldOptions2d { Gravity = new Vec2(0, 0) });
        Phys2d.Begin(world);
        Box(world, "low", 0, 1);
        Box(world, "high", 5, High);
        _ = Phys2d.Step(world, 1.0f / 60.0f);

        Check.That(Hits(world, 0, 1) && Hits(world, 0, CollisionFilter.All), "a mask with the lowest bit missed the box");
        Check.That(!Hits(world, 0, 0) && !Hits(world, 0, ~1L), "a mask without the lowest bit hit the box");
        Check.That(Hits(world, 5, High) && Hits(world, 5, CollisionFilter.All), "a mask with the highest bit missed the box");
        Check.That(!Hits(world, 5, 0) && !Hits(world, 5, long.MaxValue), "a mask without the highest bit hit the box");
        Check.Pass();
    }
}
