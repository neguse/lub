// Checks the two ways Phys3d restricts a body: BodyDesc3d.FixedRotation, and the MotionLock joint.
// Every case pairs the restricted body with a free one under the same forces, so a lock that does nothing fails the test.
using System;
using Lub;
using Lubx;

public static class TestPhysicsBox3dLocks
{
    const float Dt = 1.0f / 60.0f;

    public static void OnInit()
    {
        App.Config(new ConfigOpts { Backend = Environment.GetEnvironmentVariable("LUB_BACKEND") ?? "sdlgpu", Width = 64, Height = 64 });
    }

    static BodyRef3d Box(WorldRef3d w, string key, float x, float y, float z, bool fixedRotation = false,
        bool isStatic = false)
    {
        var body = Phys3d.Body(w, key, new BodyDesc3d
        {
            Type = isStatic ? Phys3d.BodyType.Static : Phys3d.BodyType.Dynamic,
            FixedRotation = fixedRotation,
            Sleep = false,
            Initial = new InitialState3d { X = x, Y = y, Z = z },
        });
        Phys3d.Box(body!, "solid", new BoxDesc3d { Hx = 0.2f, Hy = 0.3f, Hz = 0.4f });
        return body!;
    }

    static Vec3 Up(Pose3d pose) => new Quat(pose.Qx, pose.Qy, pose.Qz, pose.Qw) * Vec3.Up();

    static float Spin(Pose3d pose) => (float)Math.Sqrt(pose.Wx * pose.Wx + pose.Wy * pose.Wy + pose.Wz * pose.Wz);

    // A body with FixedRotation does not turn under a torque, and turns again once the flag is taken off.
    static void CheckFixedRotation()
    {
        var w = Phys3d.World("locks:fixed", new WorldOpts3d { Gravity = new Vec3d { X = 0, Y = 0, Z = 0 } })!;
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var held = Box(w, "held", 0, 0, 0, frame < 30);
            var free = Box(w, "free", 3, 0, 0);
            var torque = new Vec3d { X = 0.3f, Y = 0.2f, Z = 0.1f };
            Phys3d.AddTorque(held, torque);
            Phys3d.AddTorque(free, torque);
            Phys3d.Step(w, Dt);
            var hp = Phys3d.Pose(held)!;
            var fp = Phys3d.Pose(free)!;
            if (frame == 29)
            {
                Check.That(Spin(hp) == 0.0f, "FixedRotation: angular velocity " + Spin(hp));
                Check.That(Math.Abs(hp.Qw) == 1.0f, "FixedRotation: the body turned (qw " + hp.Qw + ")");
                Check.That(Spin(fp) > 0.5f, "a free body turns under the same torque: " + Spin(fp));
            }
            if (frame == 59)
                Check.That(Spin(hp) > 0.5f, "FixedRotation taken off: the body turns again: " + Spin(hp));
        }
    }

    // LockLinearY keeps the height under gravity and leaves the other directions free.
    // Taking the lock off lets the body fall.
    static void CheckLinearLock()
    {
        var w = Phys3d.World("locks:linear", new WorldOpts3d { Gravity = new Vec3d { X = 0, Y = -10, Z = 0 } })!;
        float heldY = 0;
        for (int frame = 0; frame < 120; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            var free = Box(w, "free", 5, 2, 3);
            var joint = Phys3d.Joint(w, "lock", new JointDesc3d
            {
                Type = Phys3d.JointType.MotionLock,
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3d { X = 1, Y = 2, Z = 3 },
                AnchorB = new Vec3d { X = 1, Y = 2, Z = 3 },
                LockLinearY = frame < 60,
            });
            Check.That(joint != null, "MotionLock joint was not made");
            var push = new Vec3d { X = 1, Y = 0, Z = 0 };
            Phys3d.AddForceCenter(held, push);
            Phys3d.AddForceCenter(free, push);
            Phys3d.Step(w, Dt);
            var hp = Phys3d.Pose(held)!;
            var fp = Phys3d.Pose(free)!;
            if (frame == 59)
            {
                heldY = hp.Y;
                Check.That(Math.Abs(hp.Y - 2.0f) < 0.01f, "LockLinearY: height " + hp.Y);
                Check.That(hp.X > 1.3f, "LockLinearY leaves x free: " + hp.X);
                Check.That(fp.Y < -1.0f, "a free body falls: " + fp.Y);
                var info = Phys3d.JointInfo(joint!);
                Check.That(info != null && info.Type == Phys3d.JointType.MotionLock, "JointInfo.Type is MotionLock");
                Check.That(info != null && info.A == "ground" && info.B == "held", "JointInfo names the bodies");
            }
            if (frame == 119)
                Check.That(hp.Y < heldY - 1.0f, "LockLinearY taken off: the body falls: " + hp.Y);
        }
    }

    // All three linear locks hold a point: the body stays in place but still turns.
    static void CheckPointLock()
    {
        var w = Phys3d.World("locks:point", new WorldOpts3d { Gravity = new Vec3d { X = 0, Y = -10, Z = 0 } })!;
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            Phys3d.Joint(w, "lock", new JointDesc3d
            {
                Type = Phys3d.JointType.MotionLock,
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3d { X = 1, Y = 2, Z = 3 },
                AnchorB = new Vec3d { X = 1, Y = 2, Z = 3 },
                LockLinearX = true,
                LockLinearY = true,
                LockLinearZ = true,
            });
            Phys3d.AddForceCenter(held, new Vec3d { X = 2, Y = 0, Z = -3 });
            Phys3d.AddTorque(held, new Vec3d { X = 0.3f, Y = 0.2f, Z = 0.1f });
            Phys3d.Step(w, Dt);
            if (frame == 59)
            {
                var p = Phys3d.Pose(held)!;
                float off = Math.Abs(p.X - 1) + Math.Abs(p.Y - 2) + Math.Abs(p.Z - 3);
                Check.That(off < 0.02f, "point lock: the body moved by " + off);
                Check.That(Spin(p) > 0.5f, "point lock leaves the rotation free: " + Spin(p));
            }
        }
    }

    // LockAngularXY with Axis = up keeps the body upright and leaves the spin about that axis free.
    static void CheckAngularLock()
    {
        var w = Phys3d.World("locks:angular", new WorldOpts3d { Gravity = new Vec3d { X = 0, Y = 0, Z = 0 } })!;
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            var free = Box(w, "free", 5, 2, 3);
            Phys3d.Joint(w, "lock", new JointDesc3d
            {
                Type = Phys3d.JointType.MotionLock,
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3d { X = 1, Y = 2, Z = 3 },
                AnchorB = new Vec3d { X = 1, Y = 2, Z = 3 },
                Axis = new Vec3d { X = 0, Y = 1, Z = 0 },
                LockAngularXY = true,
            });
            var torque = new Vec3d { X = 0.3f, Y = 0.2f, Z = 0.1f };
            Phys3d.AddTorque(held, torque);
            Phys3d.AddTorque(free, torque);
            Phys3d.Step(w, Dt);
            if (frame == 59)
            {
                var hp = Phys3d.Pose(held)!;
                var fp = Phys3d.Pose(free)!;
                Check.That(Up(hp).Y > 0.999f, "LockAngularXY: the body leaned (up.y " + Up(hp).Y + ")");
                Check.That(Math.Abs(hp.Wy) > 0.5f, "LockAngularXY leaves the spin about the axis free: " + hp.Wy);
                Check.That(Up(fp).Y < 0.99f, "a free body leans under the same torque: " + Up(fp).Y);
            }
        }
    }

    public static void OnFrame(float dt)
    {
        CheckFixedRotation();
        CheckLinearLock();
        CheckPointLock();
        CheckAngularLock();
        Check.Pass();
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
