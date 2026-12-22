// Checks the two ways Phys3d restricts a body: BodyOptions3d.FixedRotation, and the MotionLock joint.
// Every case pairs the restricted body with a free one under the same forces, so a lock that does nothing fails the test.
using Lub;
using Lubx;

class TestPhysicsBox3dLocks : IGame
{
    const float Dt = 1.0f / 60.0f;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static BodyRef3d Box(WorldRef3d w, string key, float x, float y, float z, bool fixedRotation = false,
        bool isStatic = false)
    {
        var body = Phys3d.Body(w, key, new BodyOptions3d
        {
            Type = isStatic ? Phys3dBodyType.Static : Phys3dBodyType.Dynamic,
            FixedRotation = fixedRotation,
            Sleep = false,
            Position = new Vec3(x, y, z),
        });
        Phys3d.Shape(body, "solid", new BoxShape3d { HalfSize = new Vec3(0.2f, 0.3f, 0.4f) }, new ShapeOptions { });
        return body;
    }

    static Vec3 Up(BodyState3d pose) => new Quat(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W) * Vec3.Up;

    static float Spin(BodyState3d pose) => Math.Sqrt(pose.AngularVelocity.X * pose.AngularVelocity.X + pose.AngularVelocity.Y * pose.AngularVelocity.Y + pose.AngularVelocity.Z * pose.AngularVelocity.Z);

    // A body with FixedRotation does not turn under a torque, and turns again once the flag is taken off.
    static void CheckFixedRotation()
    {
        var w = Phys3d.World("locks:fixed", new WorldOptions3d { Gravity = new Vec3(0, 0, 0) });
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var held = Box(w, "held", 0, 0, 0, frame < 30);
            var free = Box(w, "free", 3, 0, 0);
            var torque = new Vec3(0.3f, 0.2f, 0.1f);
            Phys3d.AddTorque(held, torque);
            Phys3d.AddTorque(free, torque);
            Phys3d.Step(w, Dt);
            var hp = Phys3d.BodyState(held);
            var fp = Phys3d.BodyState(free);
            if (frame == 29)
            {
                Check.That(Spin(hp) == 0.0f, $"FixedRotation: angular velocity {Spin(hp)}");
                Check.That(Math.Abs(hp.Rotation.W) == 1.0f, $"FixedRotation: the body turned (qw {hp.Rotation.W})");
                Check.That(Spin(fp) > 0.5f, $"a free body turns under the same torque: {Spin(fp)}");
            }
            if (frame == 59)
                Check.That(Spin(hp) > 0.5f, $"FixedRotation taken off: the body turns again: {Spin(hp)}");
        }
    }

    // LinearY keeps the height under gravity and leaves the other directions free.
    // Taking the lock off lets the body fall.
    static void CheckLinearLock()
    {
        var w = Phys3d.World("locks:linear", new WorldOptions3d { Gravity = new Vec3(0, -10, 0) });
        float heldY = 0;
        for (int frame = 0; frame < 120; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            var free = Box(w, "free", 5, 2, 3);
            Phys3d.Joint(w, "lock", new JointOptions3d
            {
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3(1, 52, 3),
                Kind = new MotionLockJoint3d { LinearY = frame < 60 },
            });
            var push = new Vec3(1, 0, 0);
            Phys3d.AddForce(held, push);
            Phys3d.AddForce(free, push);
            Phys3d.Step(w, Dt);
            var hp = Phys3d.BodyState(held);
            var fp = Phys3d.BodyState(free);
            if (frame == 59)
            {
                heldY = hp.Position.Y;
                Check.That(Math.Abs(hp.Position.Y - 2.0f) < 0.01f, $"LinearY: height {hp.Position.Y}");
                Check.That(hp.Position.X > 1.3f, $"LinearY leaves x free: {hp.Position.X}");
                Check.That(fp.Position.Y < -1.0f, $"a free body falls: {fp.Position.Y}");
                var info = Phys3d.JointInfo(Phys3d.FindJoint(w, "lock") ?? throw new Exception("no joint"));
                Check.That(info.View.Type == Phys3dJointType.MotionLock, "JointInfo.Type is MotionLock");
                Check.That(info.View.A == "ground" && info.View.B == "held", "JointInfo names the bodies");
            }
            if (frame == 119)
                Check.That(hp.Position.Y < heldY - 1.0f, $"LinearY taken off: the body falls: {hp.Position.Y}");
        }
    }

    // All three linear locks hold a point: the body stays in place but still turns.
    static void CheckPointLock()
    {
        var w = Phys3d.World("locks:point", new WorldOptions3d { Gravity = new Vec3(0, -10, 0) });
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            Phys3d.Joint(w, "lock", new JointOptions3d
            {
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3(1, 52, 3),
                Kind = new MotionLockJoint3d { LinearX = true, LinearY = true, LinearZ = true },
            });
            Phys3d.AddForce(held, new Vec3(2, 0, -3));
            Phys3d.AddTorque(held, new Vec3(0.3f, 0.2f, 0.1f));
            Phys3d.Step(w, Dt);
            if (frame == 59)
            {
                var p = Phys3d.BodyState(held);
                float off = Math.Abs(p.Position.X - 1) + Math.Abs(p.Position.Y - 2) + Math.Abs(p.Position.Z - 3);
                Check.That(off < 0.02f, $"point lock: the body moved by {off}");
                Check.That(Spin(p) > 0.5f, $"point lock leaves the rotation free: {Spin(p)}");
            }
        }
    }

    // AngularXY with the z axis of the joint up keeps the body upright and leaves the spin about that axis free.
    static void CheckAngularLock()
    {
        var w = Phys3d.World("locks:angular", new WorldOptions3d { Gravity = new Vec3(0, 0, 0) });
        for (int frame = 0; frame < 60; frame++)
        {
            Phys3d.Begin(w);
            var ground = Box(w, "ground", 0, -50, 0, false, true);
            var held = Box(w, "held", 1, 2, 3);
            var free = Box(w, "free", 5, 2, 3);
            Phys3d.Joint(w, "lock", new JointOptions3d
            {
                BodyA = ground,
                BodyB = held,
                AnchorA = new Vec3(1, 52, 3),
                // Turns the z axis of the joint up
                Kind = new MotionLockJoint3d { Rotation = Quat.FromAxisAngle(new Vec3(1, 0, 0), -Math.PI / 2), AngularXY = true },
            });
            var torque = new Vec3(0.3f, 0.2f, 0.1f);
            Phys3d.AddTorque(held, torque);
            Phys3d.AddTorque(free, torque);
            Phys3d.Step(w, Dt);
            if (frame == 59)
            {
                var hp = Phys3d.BodyState(held);
                var fp = Phys3d.BodyState(free);
                Check.That(Up(hp).Y > 0.999f, $"AngularXY: the body leaned (up.y {Up(hp).Y})");
                Check.That(Math.Abs(hp.AngularVelocity.Y) > 0.5f, $"AngularXY leaves the spin about the axis free: {hp.AngularVelocity.Y}");
                Check.That(Up(fp).Y < 0.99f, $"a free body leans under the same torque: {Up(fp).Y}");
            }
        }
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        CheckFixedRotation();
        CheckLinearLock();
        CheckPointLock();
        CheckAngularLock();
        Check.Pass();
    }
}
