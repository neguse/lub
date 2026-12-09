// Vec3d and Quat3d are struct records.
// Checks against the real box3d that arguments, results, record fields and nullable results carry their values, and that a copy is a separate value.
using System;
using Lub;

public static class TestPhys3dVecValue
{
    static int frame;

    public static void OnInit()
    {
        App.Config(new ConfigOpts { Backend = Environment.GetEnvironmentVariable("LUB_BACKEND") ?? "sdlgpu", Width = 64, Height = 64 });
    }

    static void Near(Vec3d got, float x, float y, float z, string label)
    {
        var ok = Math.Abs(got.X - x) < 1e-4f && Math.Abs(got.Y - y) < 1e-4f && Math.Abs(got.Z - z) < 1e-4f;
        Check.That(ok, label + ": got (" + got.X + ", " + got.Y + ", " + got.Z + ") expected (" + x + ", " + y + ", " + z + ")");
    }

    static WorldRef3d? world;
    static BodyRef3d? free;
    static JointRef3d? spherical;
    static JointRef3d? weld;

    static void Declare()
    {
        // No gravity, so a body moves only by the impulse this test adds
        world = Phys3d.World("vec_value", new WorldOpts3d { Gravity = new Vec3d() });
        Phys3d.Begin(world!);
        free = Phys3d.Body(world!, "free", new BodyDesc3d
        {
            Type = Phys3d.BodyType.Dynamic,
            // The identity rotation as a nullable struct field
            Initial = new InitialState3d { X = 1, Y = 2, Z = 3, Quat = new Quat3d { W = 1 } },
        });
        // The shape offset (a nullable struct field) moves the center of mass
        Phys3d.Sphere(free!, "ball", new SphereDesc3d { R = 0.25f, Offset = new Vec3d { X = 0.5f } });

        var anchor = Phys3d.Body(world!, "anchor", new BodyDesc3d { Type = Phys3d.BodyType.Static, Initial = new InitialState3d { X = 10 } });
        var hung = Phys3d.Body(world!, "hung", new BodyDesc3d { Type = Phys3d.BodyType.Dynamic, Initial = new InitialState3d { X = 10, Y = -1 } });
        Phys3d.Sphere(hung!, "ball", new SphereDesc3d { R = 0.25f });
        var fixedBody = Phys3d.Body(world!, "fixed", new BodyDesc3d { Type = Phys3d.BodyType.Dynamic, Initial = new InitialState3d { X = 10, Y = 1 } });
        Phys3d.Sphere(fixedBody!, "ball", new SphereDesc3d { R = 0.25f });
        spherical = Phys3d.Joint(world!, "spherical", new JointDesc3d
        {
            Type = Phys3d.JointType.Spherical,
            BodyA = anchor,
            BodyB = hung,
            AnchorA = new Vec3d { X = 10 },
            AnchorB = new Vec3d { X = 10 },
        });
        weld = Phys3d.Joint(world!, "weld", new JointDesc3d
        {
            Type = Phys3d.JointType.Weld,
            BodyA = anchor,
            BodyB = fixedBody,
            AnchorA = new Vec3d { X = 10, Y = 1 },
            AnchorB = new Vec3d { X = 10, Y = 1 },
        });
    }

    public static void OnFrame(float dt)
    {
        Check.Frame();
        Declare();
        if (frame == 1)
        {
            // A struct argument of a command
            Phys3d.AddImpulseCenter(free!, new Vec3d { X = 2 });
        }
        Phys3d.Step(world!, 1.0f / 60.0f);
        if (frame == 0)
        {
            // A struct result
            var center = Phys3d.Center(free!);
            Near(center, 1.5f, 2, 3, "Center");
            // A struct argument and a struct result
            var point = Phys3d.WorldPoint(free!, new Vec3d { X = 0.25f, Y = -0.5f, Z = 1 });
            Near(point, 1.25f, 1.5f, 4, "WorldPoint");
            Near(Phys3d.LocalPoint(free!, point), 0.25f, -0.5f, 1, "LocalPoint");
            // A copy is a separate value
            var copy = center;
            copy.X = 100;
            Near(center, 1.5f, 2, 3, "Center after writing to its copy");
            // Struct fields of a record result
            var mass = Phys3d.Mass(free!);
            Check.That(mass != null, "Mass missing");
            Near(mass!.Center, 1.5f, 2, 3, "MassData3d.Center");
            Near(mass.LocalCenter, 0.5f, 0, 0, "MassData3d.LocalCenter");
            // A nullable struct result: a value for a spherical joint, null for the others
            var torque = Phys3d.JointMotorTorqueVector(spherical!);
            Check.That(torque != null, "JointMotorTorqueVector of a spherical joint is null");
            if (torque != null)
                Near(torque.Value, 0, 0, 0, "JointMotorTorqueVector of a spherical joint without a motor");
            Check.That(Phys3d.JointMotorTorqueVector(weld!) == null, "JointMotorTorqueVector of a weld joint is not null");
        }
        else
        {
            var v = Phys3d.Velocity(free!);
            Check.That(v.X > 0.1f && Math.Abs(v.Y) < 1e-4f && Math.Abs(v.Z) < 1e-4f, "AddImpulseCenter: velocity is (" + v.X + ", " + v.Y + ", " + v.Z + ")");
            Check.Pass();
        }
        frame++;
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
