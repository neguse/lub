using Lub;
using Lubx;

static class Ball
{
    public const string Key = "ball";
    public const float Radius = 0.108f; // 8.5 in across
    const float Density = 1190; // 6.3 kg, a ball of 14 lb

    // The ball starts with the speed and the spin of the throw. From there on only the physics moves it.
    public static void Declare(WorldRef3d world, Throw thrown)
    {
        var body = Phys3d.Body(world, Key, new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            Bullet = true,
            AngularDamping = 0.02f,
            Position = new Vec3(thrown.X, Radius + 0.001f, 0),
            Velocity = thrown.Velocity(),
            AngularVelocity = thrown.Spin(),
        });
        Phys3d.Shape(body, "solid", new SphereShape3d { Radius = Radius },
            new ShapeOptions { Density = Density, Friction = 0.2f, Restitution = 0.03f });
    }

    // Three finger holes and a ring let one see how it turns.
    public static SdfShape Shape()
    {
        var ring = Sdf.Torus(Radius, 0.0035f)
            .Rotate(new Vec3(1, 0, 0.35f).Normalize(), 1)
            .Paint(Color.Hex(0xEAC780), 0.5f, 0.18f);
        return Sdf.Sphere(Radius)
            .Paint(Color.Hex(0x194878), 0.35f, 0.12f)
            .Smin(ring, 0.002f)
            .Ssub(Sdf.Sphere(0.015f).Move(0.024f, 0.098f, 0.027f), 0.002f)
            .Ssub(Sdf.Sphere(0.015f).Move(-0.024f, 0.098f, 0.027f), 0.002f)
            .Ssub(Sdf.Sphere(0.018f).Move(0, 0.102f, -0.020f), 0.002f);
    }

    public static MeshData Model()
    {
        var mesh = Sdf.ToMesh(Shape(), 64);
        for (var i = 0; i < mesh.Colors.Count; i++)
        {
            var painted = mesh.Colors[i];
            // The ring has less blue than red, and stays as it is
            if (painted.Z > painted.X) mesh.Colors[i] = Marble(mesh.Positions[i] / Radius);
        }
        return mesh;
    }

    // Light veins through dark blue. at is on the ball of radius 1.
    static Vec3 Marble(Vec3 at)
    {
        var wave = Math.Sin(at.X * 15 + at.Y * 9 + 3 * Math.Sin(at.Z * 7));
        var vein = Math.Pow(0.5f + 0.5f * wave, 5);
        return new Vec3(0.10f + vein * 0.22f, 0.23f + vein * 0.40f, 0.43f + vein * 0.34f);
    }
}
