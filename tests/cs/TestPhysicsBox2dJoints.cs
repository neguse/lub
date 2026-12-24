// Phys2d joints (distance / revolute / prismatic / wheel / weld / motor / filter): declaration, new values in a later declaration, readback, enumeration of the joints of a body, counters.
// The first frame checks the declarations. The following frames step the world and check what the motor joints did:
//   motor_joint keeps the velocity of its body from the ground.
//   drag_joint pulls its body to a kinematic body (how a point is grabbed and dragged).
using Lub;

class TestPhysicsBox2dJoints : IGame
{
    WorldRef2d? world = null;
    int frame = 0;
    const int frames = 120;

    static bool Near(float got, float want, float tolerance) => Math.Abs(got - want) <= tolerance;

    static bool HasJoint(List<JointView2d> items, string key, Phys2dJointType kind)
    {
        foreach (var item in items)
        {
            if (item.Joint == key && item.Type == kind)
                return true;
        }
        return false;
    }

    BodyRef2d DynamicBody(string key, float x, float y)
    {
        var b = Phys2d.Body(world ?? throw new Exception("no world"), key, new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(x, y) });
        Phys2d.Shape(b, "solid", new CircleShape2d { Radius = 0.12f }, new ShapeOptions { Density = 1 });
        return b;
    }

    JointRef2d Named(string key) =>
        Phys2d.FindJoint(world ?? throw new Exception("no world"), key) ?? throw new Exception($"no joint {key}");

    void Joint(string key, BodyRef2d a, BodyRef2d b, JointKind2d kind) =>
        Phys2d.Joint(world ?? throw new Exception("no world"), key, new JointOptions2d { BodyA = a, BodyB = b, Kind = kind });

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var worldNow = Phys2d.World("joints", new WorldOptions2d
        {
            Gravity = new Vec2(0, 0),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        world = worldNow;
        Phys2d.Begin(worldNow);

        var ground = Phys2d.Body(worldNow, "ground", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
        Phys2d.Shape(ground, "solid", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { });

        var bob = DynamicBody("bob", 0, 1);
        var rotor = DynamicBody("rotor", 1, 0);
        var slider = DynamicBody("slider", -1, 0);
        var wheel = DynamicBody("wheel", -1, 1);
        var panel = DynamicBody("panel", 1, 1);
        var motorBody = DynamicBody("motor_body", -2, 1);
        var dragBody = DynamicBody("drag_body", 2, 1);
        var filterBody = DynamicBody("filter_body", 2, 0);
        var framed = DynamicBody("framed", -2, -1);
        var turned = DynamicBody("turned", 0, -2);
        var rested = Phys2d.Body(worldNow, "rested", new BodyOptions2d { Type = Phys2dBodyType.Dynamic, Position = new Vec2(1, -2), Angle = 0.25f });
        Phys2d.Shape(rested, "solid", new CircleShape2d { Radius = 0.12f }, new ShapeOptions { Density = 1 });
        var hand = Phys2d.Body(worldNow, "hand", new BodyOptions2d { Type = Phys2dBodyType.Kinematic, Position = new Vec2(2.5f, 1.5f) });

        Joint("distance", ground, bob, new DistanceJoint2d { Length = 1.0f, Spring = new JointSpring(2.0f, 0.7f), Motor = new JointMotor(0.0f, 5.0f) });
        Joint("hinge", ground, rotor, new RevoluteJoint2d { Motor = new JointMotor(1.0f, 3.0f), Limit = new JointLimit(-0.5f, 0.5f) });
        var firstHinge = Named("hinge");
        Joint("slider_joint", ground, slider, new PrismaticJoint2d { Axis = new Vec2(1, 0), Limit = new JointLimit(-0.5f, 0.5f), Motor = new JointMotor(0.1f, 4.0f) });
        Joint("wheel_joint", ground, wheel, new WheelJoint2d { Axis = new Vec2(0, 1), Spring = new JointSpring(2.0f, 0.7f) });
        Joint("weld_joint", ground, panel, new WeldJoint2d { LinearSpring = new JointSpring(2.0f, 0), AngularSpring = new JointSpring(2.0f, 0) });
        Joint("motor_joint", ground, motorBody, new MotorJoint2d { Velocity = new Vec2(0.5f, 0), MaxForce = 50.0f, MaxTorque = 5.0f });
        Joint("drag_joint", hand, dragBody, new MotorJoint2d { LinearSpring = new JointSpring(4.0f, 1.0f), MaxSpringForce = 100.0f });
        Phys2d.Joint(worldNow, "framed_joint", new JointOptions2d
        {
            BodyA = ground,
            BodyB = framed,
            AnchorA = new Vec2(-2.0f, -1.0f),
            AnchorB = new Vec2(0.1f, -0.05f),
            RestAngle = 0.25f,
            Kind = new PrismaticJoint2d { Axis = new Vec2(0.6f, 0.8f) },
        });
        Joint("filter_joint", ground, filterBody, new FilterJoint2d());

        // Declared again with other values, a joint takes them and stays the same joint
        Joint("hinge", ground, rotor, new RevoluteJoint2d { Motor = new JointMotor(0.5f, 4.0f), Limit = new JointLimit(-0.6f, 0.6f) });
        Joint("distance", ground, bob, new DistanceJoint2d { Length = 1.0f, Spring = new JointSpring(3.0f, 0.8f), Motor = new JointMotor(0.0f, 5.0f) });
        Joint("slider_joint", ground, slider,
            new PrismaticJoint2d { Axis = new Vec2(1, 0), Limit = new JointLimit(-0.5f, 0.5f), Motor = new JointMotor(0.1f, 4.0f), Target = 0.1f });
        var hinge = Named("hinge");
        Check.That(hinge == firstHinge, "new values made another joint");

        var info = Phys2d.JointInfo(hinge);
        if (info.View.Type != Phys2dJointType.Revolute || info.View.A != "ground" || info.View.B != "rotor")
        {
            Check.Fail("joint info missing hinge endpoint data");
            return;
        }
        Check.That(Phys2d.JointInfo(hinge).Angle != null, "revolute angle readback missing");
        Check.That(Phys2d.JointInfo(hinge).MotorTorque != null, "revolute motor torque readback missing");
        Check.That(Phys2d.JointInfo(Named("distance")).Length != null, "distance length readback missing");
        var prismatic = Phys2d.JointInfo(Named("slider_joint"));
        Check.That(prismatic.Translation != null && prismatic.Speed != null, "prismatic readback missing");
        Check.That(HasJoint(Phys2d.BodyJoints(ground), "hinge", Phys2dJointType.Revolute), "body joint enumeration missing hinge");

        if (frame == 0)
        {
            // The anchor of framed is (0.1, -0.05) away from that of the ground: 0.02 along the axis and 0.11 beside it. framed is at angle 0, 0.25 off the rest angle
            var framedInfo = Phys2d.JointInfo(Named("framed_joint"));
            var translation = framedInfo.Translation ?? throw new Exception("no translation");
            Check.That(Near(translation, 0.02f, 1e-5f), $"translation along the axis: got {translation}");
            Check.That(Near(framedInfo.LinearSeparation, 0.11f, 1e-5f), $"separation from the axis: got {framedInfo.LinearSeparation}");
            Check.That(Near(Math.Abs(framedInfo.AngularSeparation), 0.25f, 0.002f), $"separation from the rest angle: got {framedInfo.AngularSeparation}");
        }
        Phys2d.Joint(worldNow, "turned_joint", new JointOptions2d
        {
            BodyA = ground,
            BodyB = turned,
            AnchorA = new Vec2(0, -2),
            RestAngle = 0.25f,
            Kind = new RevoluteJoint2d { },
        });
        Phys2d.Joint(worldNow, "rested_joint", new JointOptions2d
        {
            BodyA = ground,
            BodyB = rested,
            AnchorA = new Vec2(1, -2),
            RestAngle = 0.25f,
            Kind = new RevoluteJoint2d { },
        });
        if (frame == 0)
        {
            // The body is at angle 0, so the joint is off its rest angle by it
            var angle = Phys2d.JointInfo(Named("turned_joint")).Angle ?? throw new Exception("no angle");
            Check.That(Near(angle, -0.25f, 0.002f), $"revolute angle with a rest angle: got {angle}");
            // A body declared at the rest angle is at rest
            var rest = Phys2d.JointInfo(Named("rested_joint")).Angle ?? throw new Exception("no rest");
            Check.That(Near(rest, 0, 1e-5f), $"revolute angle of a body at the rest angle: got {rest}");
        }

        Phys2d.Step(worldNow, 1.0f / 60.0f);
        var joints = Phys2d.Counters(worldNow).Joints;
        Check.That(joints >= 11, $"expected 11 joints, got {joints}");

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.015f, 0.015f, 0.02f) });
        Gfx.EndPass();
        frame++;
        if (frame < frames) return;

        var moved = Phys2d.BodyState(motorBody);
        // 2 seconds at 0.5 per second from x = -2
        Check.That(Near(moved.Position.X, -1.0f, 0.05f) && Near(moved.Position.Y, 1.0f, 0.05f), $"motor joint velocity: body at {moved.Position.X},{moved.Position.Y}, want -1,1");
        Check.That(Near(moved.Velocity.X, 0.5f, 0.02f), $"motor joint velocity: body moves at {moved.Velocity.X}, want 0.5");
        var dragged = Phys2d.BodyState(dragBody);
        Check.That(Near(dragged.Position.X, 2.5f, 0.02f) && Near(dragged.Position.Y, 1.5f, 0.02f), $"motor joint spring: body at {dragged.Position.X},{dragged.Position.Y}, want the hand at 2.5,1.5");
        Check.Pass();
    }
}
