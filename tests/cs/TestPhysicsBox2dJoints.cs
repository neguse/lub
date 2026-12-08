// Phys2d joints (distance / revolute / prismatic / wheel / weld / motor / filter): declaration, updates through setters, readback, enumeration of the joints of a body, counters.
// The first frame checks the declarations. The following frames step the world and check what the motor joints did:
//   motor_joint keeps the velocity of its body from the ground.
//   drag_joint pulls its body to a kinematic body (how a point is grabbed and dragged).
using System;
using Lub;

public static class TestPhysicsBox2dJoints
{
    static WorldRef? world;
    static int frame;
    const int frames = 120;

    static bool Near(float got, float want, float tolerance) => Math.Abs(got - want) <= tolerance;

    static bool HasJoint(System.Collections.Generic.List<JointView> items, string key, Phys2d.JointType kind)
    {
        foreach (var item in items)
        {
            if (item.Joint == key && item.Type == kind && item.Valid)
                return true;
        }
        return false;
    }

    static BodyRef DynamicBody(string key, float x, float y)
    {
        var b = Phys2d.Body(world!, key, new BodyDesc { Type = Phys2d.BodyType.Dynamic, Initial = new InitialState { X = x, Y = y } });
        Phys2d.Circle(b!, "solid", new CircleDesc { R = 0.12f, Density = 1 });
        return b!;
    }

    public static void OnInit()
    {
        App.Config(new ConfigOpts { Backend = Environment.GetEnvironmentVariable("LUB_BACKEND") ?? "sdlgpu", Width = 320, Height = 180 });
    }

    public static void OnFrame(float dt)
    {
        world = Phys2d.World("joints", new WorldOpts
        {
            Gravity = new Vec2d { X = 0, Y = 0 },
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });
        Phys2d.Begin(world!);

        var ground = Phys2d.Body(world!, "ground", new BodyDesc { Type = Phys2d.BodyType.Static, Initial = new InitialState { X = 0, Y = 0 } });
        Phys2d.Box(ground!, "solid", new BoxDesc { Hx = 0.2f, Hy = 0.2f });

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
        var rested = Phys2d.Body(world!, "rested", new BodyDesc { Type = Phys2d.BodyType.Dynamic, Initial = new InitialState { X = 1, Y = -2, Angle = 0.25f } });
        Phys2d.Circle(rested!, "solid", new CircleDesc { R = 0.12f, Density = 1 });
        var hand = Phys2d.Body(world!, "hand", new BodyDesc { Type = Phys2d.BodyType.Kinematic, Initial = new InitialState { X = 2.5f, Y = 1.5f } });

        var distance = Phys2d.Joint(world!, "distance", new JointDesc
        {
            Type = Phys2d.JointType.Distance,
            BodyA = ground,
            BodyB = bob,
            Length = 1.0f,
            Spring = new JointSpringDesc { Enabled = true, Hertz = 2.0f, DampingRatio = 0.7f },
            Motor = new JointMotorDesc { Enabled = true, Speed = 0.0f, MaxForce = 5.0f },
        });
        var hinge = Phys2d.Joint(world!, "hinge", new JointDesc
        {
            Type = Phys2d.JointType.Revolute,
            BodyA = ground,
            BodyB = rotor,
            Motor = new JointMotorDesc { Enabled = true, Speed = 1.0f, MaxTorque = 3.0f },
            Limit = new JointLimitDesc { Enabled = true, Lower = -0.5f, Upper = 0.5f },
        });
        var prismatic = Phys2d.Joint(world!, "slider_joint", new JointDesc
        {
            Type = Phys2d.JointType.Prismatic,
            BodyA = ground,
            BodyB = slider,
            LocalAxisA = new Vec2d { X = 1, Y = 0 },
            Limit = new JointLimitDesc { Enabled = true, Lower = -0.5f, Upper = 0.5f },
            Motor = new JointMotorDesc { Enabled = true, Speed = 0.1f, MaxForce = 4.0f },
        });
        Phys2d.Joint(world!, "wheel_joint", new JointDesc
        {
            Type = Phys2d.JointType.Wheel,
            BodyA = ground,
            BodyB = wheel,
            LocalAxisA = new Vec2d { X = 0, Y = 1 },
            Spring = new JointSpringDesc { Enabled = true, Hertz = 2.0f, DampingRatio = 0.7f },
        });
        Phys2d.Joint(world!, "weld_joint", new JointDesc
        {
            Type = Phys2d.JointType.Weld,
            BodyA = ground,
            BodyB = panel,
            Spring = new JointSpringDesc { LinearHertz = 2.0f, AngularHertz = 2.0f },
        });
        Phys2d.Joint(world!, "motor_joint", new JointDesc
        {
            Type = Phys2d.JointType.Motor,
            BodyA = ground,
            BodyB = motorBody,
            Motor = new JointMotorDesc { LinearVelocity = new Vec2d { X = 0.5f, Y = 0 }, MaxForce = 50.0f, MaxTorque = 5.0f },
        });
        Phys2d.Joint(world!, "drag_joint", new JointDesc
        {
            Type = Phys2d.JointType.Motor,
            BodyA = hand,
            BodyB = dragBody,
            Spring = new JointSpringDesc { LinearHertz = 4.0f, LinearDampingRatio = 1.0f, MaxForce = 100.0f },
        });
        var framedJoint = Phys2d.Joint(world!, "framed_joint", new JointDesc
        {
            Type = Phys2d.JointType.Prismatic,
            BodyA = ground,
            BodyB = framed,
            LocalAnchorA = new Vec2d { X = -2.0f, Y = -1.0f },
            LocalAnchorB = new Vec2d { X = 0.1f, Y = -0.05f },
            LocalAxisA = new Vec2d { X = 0.6f, Y = 0.8f },
            ReferenceAngle = 0.25f,
        });
        Phys2d.Joint(world!, "filter_joint", new JointDesc
        {
            Type = Phys2d.JointType.Filter,
            BodyA = ground,
            BodyB = filterBody,
        });

        Phys2d.JointSetMotor(hinge!, new JointMotorDesc { Enabled = true, Speed = 0.5f, MaxTorque = 4.0f });
        Phys2d.JointSetLimit(hinge!, new JointLimitDesc { Enabled = true, Lower = -0.6f, Upper = 0.6f });
        Phys2d.JointSetSpring(distance!, new JointSpringDesc { Enabled = true, Hertz = 3.0f, DampingRatio = 0.8f });
        Phys2d.JointSetTarget(prismatic!, new JointTargetDesc { Translation = 0.1f });

        var info = Phys2d.JointInfo(hinge!);
        if (info == null || info.Type != Phys2d.JointType.Revolute || info.A != "ground" || info.B != "rotor")
        {
            Check.Fail("joint info missing hinge endpoint data");
            return;
        }
        Check.That(Phys2d.JointAngle(hinge!) != null, "revolute angle readback missing");
        Check.That(Phys2d.JointMotorTorque(hinge!) != null, "revolute motor torque readback missing");
        Check.That(Phys2d.JointLength(distance!) != null, "distance length readback missing");
        Check.That(Phys2d.JointTranslation(prismatic!) != null && Phys2d.JointSpeed(prismatic!) != null, "prismatic readback missing");
        Check.That(HasJoint(Phys2d.BodyJoints(ground!), "hinge", Phys2d.JointType.Revolute), "body joint enumeration missing hinge");

        // A joint reads back the anchors, the axis and the reference angle it was declared with
        var framedInfo = Phys2d.JointInfo(framedJoint!);
        Check.That(framedInfo != null && framedInfo.LocalAnchorA != null && framedInfo.LocalAnchorB != null && framedInfo.LocalAxisA != null && framedInfo.ReferenceAngle != null,
            "prismatic joint info missing its frame");
        if (framedInfo?.LocalAnchorA != null && framedInfo.LocalAnchorB != null && framedInfo.LocalAxisA != null && framedInfo.ReferenceAngle != null)
        {
            var anchorA = framedInfo.LocalAnchorA.Value;
            var anchorB = framedInfo.LocalAnchorB.Value;
            var axisA = framedInfo.LocalAxisA.Value;
            Check.That(Near(anchorA.X, -2.0f, 1e-5f) && Near(anchorA.Y, -1.0f, 1e-5f), $"anchor a: got {anchorA.X},{anchorA.Y}");
            Check.That(Near(anchorB.X, 0.1f, 1e-5f) && Near(anchorB.Y, -0.05f, 1e-5f), $"anchor b: got {anchorB.X},{anchorB.Y}");
            Check.That(Near(axisA.X, 0.6f, 1e-5f) && Near(axisA.Y, 0.8f, 1e-5f), $"axis a: got {axisA.X},{axisA.Y}");
            // Box2D turns an angle into a rotation to about 0.1 degree
            Check.That(Near(framedInfo.ReferenceAngle.Value, 0.25f, 0.002f), $"reference angle: got {framedInfo.ReferenceAngle.Value}");
        }
        var turnedJoint = Phys2d.Joint(world!, "turned_joint", new JointDesc
        {
            Type = Phys2d.JointType.Revolute,
            BodyA = ground,
            BodyB = turned,
            LocalAnchorA = new Vec2d { X = 0, Y = -2 },
            ReferenceAngle = 0.25f,
        });
        var restedJoint = Phys2d.Joint(world!, "rested_joint", new JointDesc
        {
            Type = Phys2d.JointType.Revolute,
            BodyA = ground,
            BodyB = rested,
            LocalAnchorA = new Vec2d { X = 1, Y = -2 },
            ReferenceAngle = 0.25f,
        });
        if (frame == 0)
        {
            // The body is at angle 0, so the joint is off its rest angle by the reference angle
            var angle = Phys2d.JointAngle(turnedJoint!);
            Check.That(angle != null && Near(angle.Value, -0.25f, 0.002f), $"revolute angle with a reference angle: got {angle}");
            // A body declared at the reference angle is at rest
            var rest = Phys2d.JointAngle(restedJoint!);
            Check.That(rest != null && Near(rest.Value, 0, 1e-5f), $"revolute angle of a body at the reference angle: got {rest}");
        }

        Phys2d.Step(world!, 1.0f / 60.0f);
        var counters = Phys2d.Counters(world!);
        Check.That(counters != null && counters.JointCount >= 11, "expected 11 joints, got " + (counters == null ? -1 : counters.JointCount));

        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0.015f, 0.015f, 0.02f, 1.0f } });
        Gfx.EndPass();
        frame++;
        if (frame < frames) return;

        var moved = Phys2d.Pose(motorBody);
        // 2 seconds at 0.5 per second from x = -2
        Check.That(moved != null && Near(moved.X, -1.0f, 0.05f) && Near(moved.Y, 1.0f, 0.05f), $"motor joint velocity: body at {moved?.X},{moved?.Y}, want -1,1");
        Check.That(moved != null && Near(moved.Vx, 0.5f, 0.02f), $"motor joint velocity: body moves at {moved?.Vx}, want 0.5");
        var dragged = Phys2d.Pose(dragBody);
        Check.That(dragged != null && Near(dragged.X, 2.5f, 0.02f) && Near(dragged.Y, 1.5f, 0.02f), $"motor joint spring: body at {dragged?.X},{dragged?.Y}, want the hand at 2.5,1.5");
        Check.Pass();
    }

    public static ErrorAction OnError(string message)
    {
        return Check.OnError(message);
    }
}
