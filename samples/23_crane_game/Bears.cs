using Lub;
using Lubx;

enum BearKind { Brown, Pink, Cream }

// A prize.
class Bear
{
    public required string Key;
    public required BearKind Kind;
    // Where it is put into the field, and which way it looks (rad)
    public required Vec3 Position;
    public required float Yaw;
    // How often it was put in. Another number puts the body back to Position.
    public int Round = 1;
    // Until it is put in again. 0 while it is in the field.
    public int TicksAway = 0;
}

// The five bears in the field: 30 cm high, 330 g.
class Bears
{
    const int TicksUntilRestocked = 150;

    public List<Bear> All = [
        new Bear { Key = "bear:0", Kind = BearKind.Brown, Position = new Vec3(-0.08f, 0.02f, -0.05f), Yaw = -0.4f },
        new Bear { Key = "bear:1", Kind = BearKind.Pink, Position = new Vec3(0.14f, 0.02f, -0.26f), Yaw = 0.7f },
        new Bear { Key = "bear:2", Kind = BearKind.Cream, Position = new Vec3(-0.15f, 0.02f, 0.18f), Yaw = -2.6f },
        new Bear { Key = "bear:3", Kind = BearKind.Brown, Position = new Vec3(0.14f, 0.02f, -0.02f), Yaw = -1.8f },
        new Bear { Key = "bear:4", Kind = BearKind.Pink, Position = new Vec3(-0.16f, 0.02f, -0.24f), Yaw = 2.2f },
    ];

    public void Declare(WorldRef3d world)
    {
        foreach (var bear in All)
        {
            if (bear.TicksAway > 0) continue;
            var body = Phys3d.Body(world, bear.Key, new BodyOptions3d
            {
                Type = Phys3dBodyType.Dynamic,
                Version = bear.Round,
                LinearDamping = 0.05f,
                AngularDamping = 0.5f, // Cloth and stuffing do not keep on rolling
                Position = bear.Position,
                Rotation = Quat.FromAxisAngle(Vec3.Up, bear.Yaw),
            });
            DeclareShapes(body);
        }
    }

    static void DeclareShapes(BodyRef3d body)
    {
        var options = new ShapeOptions { Density = 50, Friction = 0.6f, Restitution = 0.02f };
        Phys3d.Shape(body, "torso", new SphereShape3d { Radius = 0.100f, Center = new Vec3(0, 0.100f, 0) }, options);
        Phys3d.Shape(body, "head", new SphereShape3d { Radius = 0.072f, Center = new Vec3(0, 0.220f, 0) }, options);
        Phys3d.Shape(body, "arm_r", new CapsuleShape3d(new Vec3(0.080f, 0.150f, 0.010f), new Vec3(0.130f, 0.075f, 0.030f), 0.027f), options);
        Phys3d.Shape(body, "arm_l", new CapsuleShape3d(new Vec3(-0.080f, 0.150f, 0.010f), new Vec3(-0.130f, 0.075f, 0.030f), 0.027f), options);
        Phys3d.Shape(body, "leg_r", new CapsuleShape3d(new Vec3(0.050f, 0.045f, 0.020f), new Vec3(0.100f, 0.035f, 0.105f), 0.033f), options);
        Phys3d.Shape(body, "leg_l", new CapsuleShape3d(new Vec3(-0.050f, 0.045f, 0.020f), new Vec3(-0.100f, 0.035f, 0.105f), 0.033f), options);
    }

    // Takes out the bears that have fallen out of the field, and gives how many of them went through the chute.
    public int TakeOut(WorldRef3d world)
    {
        var won = 0;
        foreach (var bear in All)
        {
            if (world.StateOf(bear.Key) is not { } state || !Field.HasFallenOut(state.Position)) continue;
            bear.TicksAway = TicksUntilRestocked;
            if (Field.IsInChute(state.Position)) won++;
        }
        return won;
    }

    // Puts a bear that was away long enough into the back of the field, each time at another place.
    public void Restock()
    {
        foreach (var bear in All)
        {
            if (bear.TicksAway == 0) continue;
            bear.TicksAway--;
            if (bear.TicksAway > 0) continue;
            bear.Round++;
            bear.Position = new Vec3(
                -0.02f - bear.Round * 53 % 13 * 0.012f, 0.35f, -0.15f + bear.Round * 31 % 11 * 0.02f);
            bear.Yaw = -(bear.Round * 137 % 63) * 0.1f;
        }
    }

    // What one sees of a bear, of the same size as its shapes in the physics. The origin is between the feet.
    public static SdfShape Model(BearKind kind)
    {
        var (fur, belly) = kind switch
        {
            BearKind.Brown => (Color.Hex(0xB07A4A), Color.Hex(0xF2E3C8)),
            BearKind.Pink => (Color.Hex(0xE8A0B4), Color.Hex(0xF7D9E2)),
            BearKind.Cream => (Color.Hex(0xF0E5CE), Color.Hex(0xE0CFA8)),
        };
        var torso = Sdf.Sphere(0.100f).Move(new Vec3(0, 0.100f, 0));
        var head = Sdf.Sphere(0.072f).Move(new Vec3(0, 0.220f, 0));
        var ears = Sdf.Sphere(0.026f).Move(new Vec3(0.050f, 0.284f, 0)).MirrorX();
        var arms = Sdf.Capsule(new Vec3(0.080f, 0.150f, 0.010f), new Vec3(0.130f, 0.075f, 0.030f), 0.027f).MirrorX();
        var legs = Sdf.Capsule(new Vec3(0.050f, 0.045f, 0.020f), new Vec3(0.100f, 0.035f, 0.105f), 0.033f).MirrorX();
        var muzzle = Sdf.Sphere(0.030f).Move(new Vec3(0, 0.198f, 0.058f)).Paint(belly, 0, 0.9f);
        var tummy = Sdf.Sphere(0.052f).Move(new Vec3(0, 0.090f, 0.062f)).Paint(belly, 0, 0.9f);
        var eyes = Sdf.Sphere(0.010f).Move(new Vec3(0.028f, 0.238f, 0.062f)).MirrorX().Paint(Color.Hex(0x1E2130), 0, 0.2f);
        return torso.Smin(head, 0.02f)
            .Smin(ears, 0.012f)
            .Smin(arms, 0.015f)
            .Smin(legs, 0.015f)
            .Paint(fur, 0, 0.9f)
            .Smin(muzzle, 0.010f)
            .Smin(tummy, 0.012f)
            .Ssub(eyes, 0.004f);
    }
}
