using Lub;

// The place with the prizes, in meters: x to the left of the screen, y up, z to the front, where the player stands.
// The camera looks from the front, so left and right in names and comments are those of the screen, and right is -x.
static class Field
{
    public const float HalfWidth = 0.375f;
    public const float HalfDepth = 0.45f;

    // The chute is a hole in the floor at the front left. These are its inner edges.
    const float ChuteX = 0.025f;
    const float ChuteZ = 0.10f;

    // What stands still: the center and the half size of each box
    static readonly List<FieldBox> Boxes = [
        // The floor, behind the chute and beside it
        new FieldBox(new Vec3(0, -0.02f, -0.175f), new Vec3(HalfWidth, 0.02f, 0.275f)),
        new FieldBox(new Vec3(-0.175f, -0.02f, 0.275f), new Vec3(0.20f, 0.02f, 0.175f)),
        // The low fences between the floor and the chute
        new FieldBox(new Vec3(0.20f, 0.07f, 0.10f), new Vec3(0.175f, 0.07f, 0.006f)),
        new FieldBox(new Vec3(0.025f, 0.07f, 0.275f), new Vec3(0.006f, 0.07f, 0.175f)),
        // The glass on the four sides
        new FieldBox(new Vec3(-HalfWidth - 0.006f, 0.31f, 0), new Vec3(0.006f, 0.31f, HalfDepth)),
        new FieldBox(new Vec3(HalfWidth + 0.006f, 0.31f, 0), new Vec3(0.006f, 0.31f, HalfDepth)),
        new FieldBox(new Vec3(0, 0.31f, -HalfDepth - 0.006f), new Vec3(HalfWidth, 0.31f, 0.006f)),
        new FieldBox(new Vec3(0, 0.31f, HalfDepth + 0.006f), new Vec3(HalfWidth, 0.31f, 0.006f)),
        // The four walls of the chute
        new FieldBox(new Vec3(0.025f, -0.25f, 0.275f), new Vec3(0.006f, 0.25f, 0.175f)),
        new FieldBox(new Vec3(0.20f, -0.25f, 0.10f), new Vec3(0.175f, 0.25f, 0.006f)),
        new FieldBox(new Vec3(HalfWidth + 0.006f, -0.25f, 0.275f), new Vec3(0.006f, 0.25f, 0.175f)),
        new FieldBox(new Vec3(0.20f, -0.25f, HalfDepth + 0.006f), new Vec3(0.175f, 0.25f, 0.006f)),
    ];

    public static void Declare(WorldRef3d world)
    {
        for (var i = 0; i < Boxes.Count; i++)
        {
            var box = Boxes[i];
            var body = Phys3d.Body(world, $"static:{i}", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = box.Center });
            _ = Phys3d.Shape(body, "solid", new BoxShape3d { HalfSize = box.HalfSize },
                new ShapeOptions { Friction = 0.5f, Restitution = 0.05f });
        }
    }

    // Far enough down to be out of the machine.
    public static bool HasFallenOut(Vec3 at) => at.Y < -0.32f;

    public static bool IsInChute(Vec3 at) => at.X > ChuteX && at.Z > ChuteZ;

    // How the body with that key stands and moves now. null when there is none.
    public static BodyState3d? StateOf(this WorldRef3d world, string key) =>
        Phys3d.FindBody(world, key) is { } body ? Phys3d.BodyState(body) : null;
}

record struct FieldBox(Vec3 Center, Vec3 HalfSize);
