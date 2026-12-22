// Vec3 and Quat are values.
// Checks against the real Box3D that arguments, results, fields of records and results that may be null carry their values, and that a copy is a separate value.
using Lub;

class TestPhys3dVecValue : IGame
{
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static void Near(Vec3 got, float x, float y, float z, string label)
    {
        var ok = Math.Abs(got.X - x) < 1e-4f && Math.Abs(got.Y - y) < 1e-4f && Math.Abs(got.Z - z) < 1e-4f;
        Check.That(ok, $"{label}: got ({got.X}, {got.Y}, {got.Z}) expected ({x}, {y}, {z})");
    }

    WorldRef3d? world = null;
    BodyRef3d? free = null;
    JointRef3d? spherical = null;
    JointRef3d? weld = null;

    void Declare()
    {
        // No gravity, so a body moves only by the impulse this test adds
        var worldNow = Phys3d.World("vec_value", new WorldOptions3d { Gravity = new Vec3(0, 0, 0) });
        world = worldNow;
        Phys3d.Begin(worldNow);
        var f = Phys3d.Body(worldNow, "free", new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            Position = new Vec3(1, 2, 3),
            Rotation = new Quat(0, 0, 0, 1),
        });
        free = f;
        // The shape offset (Center) moves the center of mass
        Phys3d.Shape(f, "ball", new SphereShape3d { Radius = 0.25f, Center = new Vec3(0.5f, 0, 0) }, new ShapeOptions { });

        var anchor = Phys3d.Body(worldNow, "anchor", new BodyOptions3d { Type = Phys3dBodyType.Static, Position = new Vec3(10, 0, 0) });
        var hung = Phys3d.Body(worldNow, "hung", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(10, -1, 0) });
        Phys3d.Shape(hung, "ball", new SphereShape3d { Radius = 0.25f }, new ShapeOptions { });
        var fixedBody = Phys3d.Body(worldNow, "fixed", new BodyOptions3d { Type = Phys3dBodyType.Dynamic, Position = new Vec3(10, 1, 0) });
        Phys3d.Shape(fixedBody, "ball", new SphereShape3d { Radius = 0.25f }, new ShapeOptions { });
        Phys3d.Joint(worldNow, "spherical", new JointOptions3d
        {
            BodyA = anchor,
            BodyB = hung,
            AnchorB = new Vec3(0, 1, 0),
            Kind = new SphericalJoint3d { },
        });
        spherical = Phys3d.FindJoint(worldNow, "spherical");
        Phys3d.Joint(worldNow, "weld", new JointOptions3d
        {
            BodyA = anchor,
            BodyB = fixedBody,
            AnchorA = new Vec3(0, 1, 0),
            Kind = new WeldJoint3d { },
        });
        weld = Phys3d.FindJoint(worldNow, "weld");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Declare();
        if (frame == 1)
        {
            // A struct argument of a command
            Phys3d.AddImpulse(free ?? throw new Exception("no free"), new Vec3(2, 0, 0));
        }
        Phys3d.Step(world ?? throw new Exception("no world"), 1.0f / 60.0f);
        if (frame == 0)
        {
            // A struct result
            var f = free ?? throw new Exception("no free");
            var center = Phys3d.Mass(f).Center;
            Near(center, 1.5f, 2, 3, "Center");
            // A struct argument and a struct result
            var point = Phys3d.WorldPoint(f, new Vec3(0.25f, -0.5f, 1));
            Near(point, 1.25f, 1.5f, 4, "WorldPoint");
            Near(Phys3d.LocalPoint(f, point), 0.25f, -0.5f, 1, "LocalPoint");
            // A copy is a separate value
            var copy = center with { X = 100 };
            Near(copy, 100, 2, 3, "a changed copy of Center");
            Near(center, 1.5f, 2, 3, "Center after its copy changed");
            // Struct fields of a record result
            var m = Phys3d.Mass(f);
            Near(m.Center, 1.5f, 2, 3, "MassData3d.Center");
            Near(m.LocalCenter, 0.5f, 0, 0, "MassData3d.LocalCenter");
            // A nullable struct result: a value for a spherical joint, null for the others
            var torqueOrNull = Phys3d.JointInfo(spherical ?? throw new Exception("no spherical")).MotorTorqueVector;
            Check.That(torqueOrNull != null, "JointMotorTorqueVector of a spherical joint is null");
            if (torqueOrNull is { } torque)
                Near(torque, 0, 0, 0, "JointMotorTorqueVector of a spherical joint without a motor");
            Check.That(Phys3d.JointInfo(weld ?? throw new Exception("no weld")).MotorTorqueVector == null, "JointMotorTorqueVector of a weld joint is not null");
        }
        else
        {
            var v = Phys3d.BodyState(free ?? throw new Exception("no free"));
            Check.That(v.Velocity.X > 0.1f && Math.Abs(v.Velocity.Y) < 1e-4f && Math.Abs(v.Velocity.Z) < 1e-4f, $"AddImpulseCenter: velocity is ({v.Velocity.X}, {v.Velocity.Y}, {v.Velocity.Z})");
            Check.Pass();
        }
        frame++;
    }
}
