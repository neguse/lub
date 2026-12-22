using Lub;

// The ring stands on a base, and is a heavy disc that floats on springs: a tap makes it bounce and tilt, and the wrestlers feel it under their feet.
static class Ring
{
    public const float Radius = 2.2f;
    public const float Height = 0.4f;
    const float HomeY = 0.6f;
    public const float TopY = HomeY + Height * 0.5f;

    public static readonly Vec3 GroundCenter = new Vec3(0, -0.5f, 0);
    public static readonly Vec3 GroundHalfSize = new Vec3(8, 0.5f, 8);
    public static readonly Vec3 BaseCenter = new Vec3(0, 0.15f, 0);
    public const float BaseRadius = 1.7f;
    public const float BaseHeight = 0.3f;

    // The mass of a cylinder with the density 1, and its inertia around an axis that lies flat.
    // With them the springs can be written as a frequency (Hz) and a damping ratio: 1 comes to rest without swinging, less swings longer.
    const float Mass = 3.14159f * Radius * Radius * Height;
    const float Inertia = Mass * (3 * Radius * Radius + Height * Height) / 12;
    const float MoveHertz = 3;
    const float MoveDamping = 0.15f;
    const float TiltHertz = 1.4f;
    const float TiltDamping = 0.2f;

    public static void DeclareGround(WorldRef3d world)
    {
        // Wrestlers that fall off the ring roll here
        var ground = Phys3d.Body(world, "ground", new BodyOptions3d { Position = GroundCenter });
        _ = Phys3d.Shape(ground, "solid",
            new BoxShape3d { HalfSize = GroundHalfSize },
            new ShapeOptions { Friction = 0.7f });
        var stand = Phys3d.Body(world, "base", new BodyOptions3d { Position = BaseCenter });
        _ = Phys3d.Shape(stand, "solid",
            new CylinderShape3d { Height = BaseHeight, Radius = BaseRadius, Sides = 24 },
            new ShapeOptions { });
    }

    public static BodyRef3d Declare(WorldRef3d world)
    {
        // Without gravity it rests exactly at its home
        var body = Phys3d.Body(world, "dohyo",
            new BodyOptions3d { Type = Phys3dBodyType.Dynamic, GravityScale = 0, Position = new Vec3(0, HomeY, 0) });
        _ = Phys3d.Shape(body, "solid",
            new CylinderShape3d { Height = Height, Radius = Radius, Sides = 28 },
            new ShapeOptions { Friction = 0.9f });
        return body;
    }

    // The springs: one force back to the home, one torque back to level.
    // force = mass * (w * w * distance - 2 * damping * w * speed), with w = 2 * PI * hertz. The torque is the same with the inertia.
    public static void Hold(BodyRef3d body)
    {
        var state = Phys3d.BodyState(body);
        var move = 2 * Math.PI * MoveHertz;
        var away = new Vec3(0, HomeY, 0) - state.Position;
        Phys3d.AddForce(body, (away * (move * move) - state.Velocity * (2 * MoveDamping * move)) * Mass);
        var tilt = 2 * Math.PI * TiltHertz;
        var lean = (state.Rotation * Vec3.Up).Cross(Vec3.Up);
        Phys3d.AddTorque(body, (lean * (tilt * tilt) - state.AngularVelocity * (2 * TiltDamping * tilt)) * Inertia);
    }
}
