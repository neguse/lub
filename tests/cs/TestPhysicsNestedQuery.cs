// What a query returned does not change when the same query, or another one that shares its memory in the engine, runs while a game goes through it.
using Lub;

class TestPhysicsNestedQuery : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static void Expect(string label, int got, int want)
    {
        Check.That(got == want, $"{label}: got {got}, want {want}");
    }

    // The outer query found the 4 boxes of the row, and each of the 4 inner ones the lone box.
    static void Nested(string label, List<string> outer, List<int> inner)
    {
        Expect($"{label} outer", outer.Count, 4);
        for (int i = 1; i <= 4; i++) Check.That(outer.Contains($"row{i}"), $"{label} outer: row{i} is not in {outer.Join(" ")}");
        Expect($"{label} inner calls", inner.Count, 4);
        foreach (var n in inner) Expect($"{label} inner", n, 1);
    }

    static readonly CollisionFilter all = CollisionFilter.Default;

    static List<RayHit2d> Rays2(WorldRef2d world, float y) => Phys2d.RaycastAll(world, new Vec2(0, y), new Vec2(5, 0), all);

    static List<RayHit2d> Casts2(WorldRef2d world, float y) =>
        Phys2d.ShapeCastAll(world, new CircleShape2d { Radius = 0.05f, Center = new Vec2(0, y) }, new Vec2(5, 0), all);

    // 4 boxes in the row at y = 0 and 1 box at y = 5.
    static void Check2d()
    {
        var world = Phys2d.World("nested2d", new WorldOptions2d { Gravity = new Vec2(0, 0) });
        Phys2d.Begin(world);
        for (int i = 1; i <= 4; i++)
        {
            var row = Phys2d.Body(world, $"row{i}", new BodyOptions2d { Position = new Vec2(i, 0) });
            _ = Phys2d.Shape(row, "box", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { });
        }
        var lone = Phys2d.Body(world, "lone", new BodyOptions2d { Position = new Vec2(1, 5) });
        _ = Phys2d.Shape(lone, "box", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { });
        _ = Phys2d.Step(world, 1.0f / 60.0f);

        List<string> outer = [];
        List<int> inner = [];
        foreach (var hit in Rays2(world, 0))
        {
            inner.Add(Rays2(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("2d raycast_all", outer, inner);

        var rowBox = new Bounds2d(new Vec2(0.5f, -0.5f), new Vec2(4.5f, 0.5f));
        var loneBox = new Bounds2d(new Vec2(0.5f, 4.5f), new Vec2(1.5f, 5.5f));
        List<int> shapes = [];
        outer.Clear();
        inner.Clear();
        foreach (var shape in Phys2d.OverlapBounds(world, rowBox, all))
        {
            inner.Add(Phys2d.OverlapBounds(world, loneBox, all).Count);
            shapes.Add(Phys2d.BodyShapes(lone).Count);
            outer.Add(shape.Body);
        }
        Nested("2d overlap_bounds", outer, inner);
        Nested("2d body shapes inside overlap_bounds", outer, shapes);

        outer.Clear();
        inner.Clear();
        foreach (var hit in Rays2(world, 0))
        {
            inner.Add(Casts2(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("2d raycast_all > shape_cast_all", outer, inner);
        outer.Clear();
        inner.Clear();
        foreach (var hit in Casts2(world, 0))
        {
            inner.Add(Rays2(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("2d shape_cast_all > raycast_all", outer, inner);
        outer.Clear();
        inner.Clear();
        foreach (var hit in Casts2(world, 0))
        {
            inner.Add(Casts2(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("2d shape_cast_all > shape_cast_all", outer, inner);

        // If the core of the mover enters a box, the plane normal is undefined and it is not picked up, so place it at a height that sinks slightly into the top of the box.
        var rowMover = new CapsuleShape2d(new Vec2(0.5f, 0.35f), new Vec2(4.5f, 0.35f), 0.2f);
        var loneMover = new CapsuleShape2d(new Vec2(0.8f, 5.35f), new Vec2(1.2f, 5.35f), 0.2f);
        outer.Clear();
        inner.Clear();
        foreach (var plane in Phys2d.CollideMover(world, rowMover, all))
        {
            inner.Add(Phys2d.CollideMover(world, loneMover, all).Count);
            outer.Add(plane.Shape.Body);
        }
        Nested("2d collide_mover > collide_mover", outer, inner);
    }

    static List<RayHit3d> Rays3(WorldRef3d world, float y) => Phys3d.RaycastAll(world, new Vec3(0, y, 0), new Vec3(5, 0, 0), all);

    static List<RayHit3d> Casts3(WorldRef3d world, float y) =>
        Phys3d.ShapeCastAll(world, new SphereShape3d { Radius = 0.05f, Center = new Vec3(0, y, 0) }, new Vec3(5, 0, 0), all);

    static void Check3d()
    {
        var world = Phys3d.World("nested3d", new WorldOptions3d { Gravity = new Vec3(0, 0, 0) });
        Phys3d.Begin(world);
        for (int i = 1; i <= 4; i++)
        {
            var row = Phys3d.Body(world, $"row{i}", new BodyOptions3d { Position = new Vec3(i, 0, 0) });
            _ = Phys3d.Shape(row, "box", new BoxShape3d { HalfSize = Vec3.Splat(0.2f) }, new ShapeOptions { });
        }
        var lone = Phys3d.Body(world, "lone", new BodyOptions3d { Position = new Vec3(1, 5, 0) });
        _ = Phys3d.Shape(lone, "box", new BoxShape3d { HalfSize = Vec3.Splat(0.2f) }, new ShapeOptions { });
        _ = Phys3d.Step(world, 1.0f / 60.0f);

        List<string> outer = [];
        List<int> inner = [];
        foreach (var hit in Rays3(world, 0))
        {
            inner.Add(Rays3(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("3d raycast_all", outer, inner);
        outer.Clear();
        inner.Clear();
        foreach (var hit in Rays3(world, 0))
        {
            inner.Add(Casts3(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("3d raycast_all > shape_cast_all", outer, inner);
        outer.Clear();
        inner.Clear();
        foreach (var hit in Casts3(world, 0))
        {
            inner.Add(Rays3(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("3d shape_cast_all > raycast_all", outer, inner);
        outer.Clear();
        inner.Clear();
        foreach (var hit in Casts3(world, 0))
        {
            inner.Add(Casts3(world, 5).Count);
            outer.Add(hit.Shape.Body);
        }
        Nested("3d shape_cast_all > shape_cast_all", outer, inner);

        var rowBox = new Bounds3d(new Vec3(0.5f, -0.5f, -0.5f), new Vec3(4.5f, 0.5f, 0.5f));
        var loneBox = new Bounds3d(new Vec3(0.5f, 4.5f, -0.5f), new Vec3(1.5f, 5.5f, 0.5f));
        var rowShape = new BoxShape3d { HalfSize = new Vec3(2, 0.5f, 0.5f), Center = new Vec3(2.5f, 0, 0) };
        var loneShape = new SphereShape3d { Radius = 0.5f, Center = new Vec3(1, 5, 0) };
        List<int> boundsInner = [];
        List<int> shapeInner = [];
        List<int> bodyInner = [];
        outer.Clear();
        foreach (var shape in Phys3d.OverlapBounds(world, rowBox, all))
        {
            boundsInner.Add(Phys3d.OverlapBounds(world, loneBox, all).Count);
            shapeInner.Add(Phys3d.OverlapShape(world, loneShape, all).Count);
            outer.Add(shape.Body);
        }
        Nested("3d overlap_bounds > overlap_bounds", outer, boundsInner);
        Nested("3d overlap_bounds > overlap_shape", outer, shapeInner);
        boundsInner.Clear();
        shapeInner.Clear();
        outer.Clear();
        foreach (var shape in Phys3d.OverlapShape(world, rowShape, all))
        {
            boundsInner.Add(Phys3d.OverlapBounds(world, loneBox, all).Count);
            shapeInner.Add(Phys3d.OverlapShape(world, loneShape, all).Count);
            bodyInner.Add(Phys3d.BodyShapes(lone).Count);
            outer.Add(shape.Body);
        }
        Nested("3d overlap_shape > overlap_bounds", outer, boundsInner);
        Nested("3d overlap_shape > overlap_shape", outer, shapeInner);
        Nested("3d overlap_shape > body shapes", outer, bodyInner);

        var rowMover = new CapsuleShape3d(new Vec3(0.5f, 0.35f, 0), new Vec3(4.5f, 0.35f, 0), 0.2f);
        var loneMover = new CapsuleShape3d(new Vec3(0.8f, 5.35f, 0), new Vec3(1.2f, 5.35f, 0), 0.2f);
        outer.Clear();
        inner.Clear();
        foreach (var plane in Phys3d.CollideMover(world, rowMover, all))
        {
            inner.Add(Phys3d.CollideMover(world, loneMover, all).Count);
            outer.Add(plane.Shape.Body);
        }
        Nested("3d collide_mover > collide_mover", outer, inner);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Check2d();
        Check3d();
        Check.Pass();
    }
}
