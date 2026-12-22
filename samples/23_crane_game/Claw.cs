using Lub;

// The right claw: a plate that carries the prize from below, and the rods that hold the plate.
// The left claw is its mirror image. side is 1 for the right claw (+x) and -1 for the left one.
// The origin is the shoulder, where the claw turns. The physics and the picture both read the numbers here.
static class Claw
{
    public static readonly Vec3 PlateHalfSize = new Vec3(0.025f, 0.004f, 0.065f);
    // Where the link to the plunger is held, above the shoulder
    public const float LeverY = 0.06f;
    static readonly Vec2 Plate = new Vec2(-0.07f, -0.211f);

    public static readonly List<ClawRod> Rods = [
        new ClawRod(new Vec2(0, 0), new Vec2(0.050f, -0.110f), 0.009f),
        new ClawRod(new Vec2(0.050f, -0.110f), new Vec2(-0.085f, -0.215f), 0.008f),
        new ClawRod(new Vec2(0, 0), new Vec2(0, LeverY), 0.006f),
    ];

    public static Vec3 PlateCenter(float side) => OnSide(Plate, side);

    public static Vec3 OnSide(Vec2 at, float side) => new Vec3(side * at.X, at.Y, 0);

    public static void Declare(BodyRef3d body, float side)
    {
        _ = Phys3d.Shape(body, "pad", new BoxShape3d { HalfSize = PlateHalfSize, Center = PlateCenter(side) },
            new ShapeOptions { Density = 2000, Friction = 0.9f });
        for (var i = 0; i < Rods.Count; i++)
        {
            var rod = Rods[i];
            _ = Phys3d.Shape(body, $"rod:{i}", new CapsuleShape3d(OnSide(rod.A, side), OnSide(rod.B, side), rod.Radius),
                new ShapeOptions { Density = 2000 });
        }
    }
}

record struct ClawRod(Vec2 A, Vec2 B, float Radius);
