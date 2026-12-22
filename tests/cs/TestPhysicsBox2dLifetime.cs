// Lifetimes of Phys2d body / shape / chain / joint.
// Prune in Begin, what makes a body or a shape anew, refs of what was removed (an error), and end events of removed contacts / sensors, which keep the keys.
using Lub;

class TestPhysicsBox2dLifetime : IGame
{
    int frame = 0;
    BodyRef2d? keptRef = null;
    ShapeRef2d? keptShapeRef = null;
    ChainRef2d? staleChainRef = null;
    BodyRef2d? recreateRef = null;
    JointRef2d? staleJointRef = null;

    static bool PartMatches(ShapeView2d part, string body, string shape)
    {
        return part.Body == body && part.Shape == shape;
    }

    static bool DestroyedPair(ContactEvent2d e, string lhsBody, string lhsShape, string rhsBody, string rhsShape)
    {
        var direct = PartMatches(e.A, lhsBody, lhsShape) && PartMatches(e.B, rhsBody, rhsShape);
        var swapped = PartMatches(e.B, lhsBody, lhsShape) && PartMatches(e.A, rhsBody, rhsShape);
        if (!direct && !swapped)
            return false;
        return e.A.Valid == false && e.B.Valid == false;
    }

    static bool DestroyedSensor(SensorEvent2d e, string sensorBody, string sensorShape, string visitorBody, string visitorShape)
    {
        return PartMatches(e.Sensor, sensorBody, sensorShape)
            && PartMatches(e.Visitor, visitorBody, visitorShape)
            && e.Sensor.Valid == false
            && e.Visitor.Valid == false;
    }

    static BodyOptions2d Dyn(float x, float y, int version = 0)
    {
        return new BodyOptions2d { Version = version, Type = Phys2dBodyType.Dynamic, Position = new Vec2(x, y) };
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;

        var world = Phys2d.World("lifetime", new WorldOptions2d
        {
            Gravity = new Vec2(0, 0),
            FixedDt = 1.0f / 60.0f,
            Substeps = 4,
            MaxSteps = 1,
        });

        if (frame == 1)
        {
            Phys2d.Begin(world, prune: false);
            var kept = Phys2d.Body(world, "kept", Dyn(1, 2));
            keptRef = kept;
            Phys2d.Shape(kept, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { });
            keptShapeRef = Phys2d.FindShape(kept, "solid");
            var recreate = Phys2d.Body(world, "recreate", Dyn(3, 0, 1));
            recreateRef = recreate;
            Phys2d.Shape(recreate, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { });
            var jointA = Phys2d.Body(world, "joint_a", Dyn(10, 0));
            var jointB = Phys2d.Body(world, "joint_b", Dyn(12, 0));
            Phys2d.Joint(world, "stale_joint", new JointOptions2d
            {
                BodyA = jointA,
                BodyB = jointB,
                Kind = new DistanceJoint2d { Length = 2 },
            });
            staleJointRef = Phys2d.FindJoint(world, "stale_joint");
            var versionedJointA = Phys2d.Body(world, "versioned_joint_a", Dyn(14, 0));
            var versionedJointB = Phys2d.Body(world, "versioned_joint_b", Dyn(16, 0));
            Phys2d.Joint(world, "versioned_joint", new JointOptions2d
            {
                Version = 1,
                BodyA = versionedJointA,
                BodyB = versionedJointB,
                Kind = new DistanceJoint2d { Length = 2 },
                CollideConnected = false,
            });
            var chainBody = Phys2d.Body(world, "chain_body", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, -2) });
            Phys2d.Chain(chainBody, "terrain", [new Vec2(-2, 0), new Vec2(-1, 0), new Vec2(1, 0), new Vec2(2, 0)], new ChainOptions2d { Version = 1 });
            staleChainRef = Phys2d.FindChain(chainBody, "terrain");
            _ = Phys2d.Body(world, "hash_body", Dyn(-1, 0));
            _ = Phys2d.Body(world, "explicit_body", Dyn(-3, 0, 1));
            var versionedShapeBody = Phys2d.Body(world, "versioned_shape", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(-5, 0) });
            Phys2d.Shape(versionedShapeBody, "solid", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions
            {
                Version = 1,
                ContactEvents = false,
                HitEvents = false,
                PreSolve = false,
                SensorEvents = false,
            });

            var wall = Phys2d.Body(world, "wall", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(0, 0) });
            Phys2d.Shape(wall, "solid", new BoxShape2d { HalfSize = new Vec2(0.3f, 0.3f) }, new ShapeOptions { ContactEvents = true, MaterialName = "wall", MaterialId = 10 });
            var crate = Phys2d.Body(world, "crate", Dyn(0, 0));
            Phys2d.Shape(crate, "solid", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { ContactEvents = true, MaterialName = "crate", MaterialId = 11 });

            var sensor = Phys2d.Body(world, "sensor", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(1, 0) });
            Phys2d.Shape(sensor, "zone", new BoxShape2d { HalfSize = new Vec2(0.3f, 0.3f) }, new ShapeOptions { Sensor = true, SensorEvents = true, MaterialName = "zone", MaterialId = 12 });
            var visitor = Phys2d.Body(world, "visitor", Dyn(1, 0));
            Phys2d.Shape(visitor, "solid", new BoxShape2d { HalfSize = new Vec2(0.2f, 0.2f) }, new ShapeOptions { SensorEvents = true, MaterialName = "visitor", MaterialId = 13 });

            Phys2d.Step(world, 1.0f / 60.0f);
        }
        else if (frame == 2)
        {
            Phys2d.Begin(world, prune: false);
            Phys2d.SetVelocity(recreateRef ?? throw new Exception("no recreate ref"), new Vec2(5, 0), 0);
            var recreated = Phys2d.Body(world, "recreate", Dyn(3, 0, 2));
            Phys2d.Shape(recreated, "solid", new BoxShape2d { HalfSize = new Vec2(0.1f, 0.1f) }, new ShapeOptions { });
            _ = Phys2d.Body(world, "hash_body", Dyn(-2, 0));
            _ = Phys2d.Body(world, "explicit_body", Dyn(-4, 0, 1));
            var versionedJointA = Phys2d.Body(world, "versioned_joint_a", Dyn(14, 0));
            var versionedJointB = Phys2d.Body(world, "versioned_joint_b", Dyn(16, 0));
            Phys2d.Joint(world, "versioned_joint", new JointOptions2d
            {
                Version = 1,
                BodyA = versionedJointA,
                BodyB = versionedJointB,
                Kind = new DistanceJoint2d { Length = 2 },
                CollideConnected = true,
            });
            var versionedShapeBody = Phys2d.Body(world, "versioned_shape", new BodyOptions2d { Type = Phys2dBodyType.Static, Position = new Vec2(-5, 0) });
            Phys2d.Shape(versionedShapeBody, "solid", new BoxShape2d { HalfSize = new Vec2(0.5f, 0.2f) }, new ShapeOptions
            {
                Version = 1,
                ContactEvents = true,
                HitEvents = true,
                PreSolve = true,
                SensorEvents = true,
            });
            Phys2d.Step(world, 1.0f / 60.0f);
            var recreatedPoseOrNull = BodyStateOf(world, "recreate");
            Check.That(recreatedPoseOrNull is { } recreatedPose && Math.Abs(recreatedPose.Velocity.X) <= 0.001f, "stale command mutated recreated body");
            var hashPoseOrNull = BodyStateOf(world, "hash_body");
            Check.That(hashPoseOrNull is { } hashPose && hashPose.Position.X >= -2.01f && hashPose.Position.X <= -1.99f, "a new Position did not make the body anew");
            var explicitPoseOrNull = BodyStateOf(world, "explicit_body");
            Check.That(explicitPoseOrNull is { } explicitPose && explicitPose.Position.X >= -4.01f && explicitPose.Position.X <= -3.99f, "a new Position did not make the body anew because its Version was the same");
            var versionedJoint = Phys2d.FindJoint(world, "versioned_joint") ?? throw new Exception("no versioned joint");
            Check.That(Phys2d.JointInfo(versionedJoint).View.B == "versioned_joint_b", "the joint is gone after a new CollideConnected");
            var versionedShape = Phys2d.FindShape(versionedShapeBody, "solid") ?? throw new Exception("no versioned shape");
            var versionedInfo = Phys2d.ShapeInfo(versionedShape);
            var width = versionedInfo.Bounds.Max.X - versionedInfo.Bounds.Min.X;
            Check.That(width >= 0.95f && width <= 1.05f, $"a new form did not make the shape anew because its Version was the same: width {width}, want 1");
            Check.That(versionedInfo.ContactEvents && versionedInfo.HitEvents && versionedInfo.PreSolve && versionedInfo.SensorEvents, "the event flags were not applied");
            var poseOrNull = BodyStateOf(world, "kept");
            Check.That(poseOrNull is { } pose && pose.Position.X >= 0.99f && pose.Position.X <= 1.01f, "prune=false did not preserve undeclared body");
        }
        else if (frame == 3)
        {
            Phys2d.Begin(world);
            // A body that goes in the Step takes its commands with it
            Phys2d.SetVelocity(keptRef ?? throw new Exception("no kept ref"), new Vec2(4, 0), 0);
            Phys2d.Step(world, 1.0f / 60.0f);
            Check.That(BodyStateOf(world, "kept") == null, "prune=true did not remove undeclared body");
            var sawContactEnd = false;
            foreach (var e in Phys2d.Contacts(world, Phys2dEventKind.End))
                sawContactEnd = sawContactEnd || DestroyedPair(e, "wall", "solid", "crate", "solid");
            Check.That(sawContactEnd, "destroyed contact end did not retain tombstone keys");
            var sawSensorEnd = false;
            foreach (var e in Phys2d.Sensors(world, Phys2dEventKind.End))
                sawSensorEnd = sawSensorEnd || DestroyedSensor(e, "sensor", "zone", "visitor", "solid");
            Check.That(sawSensorEnd, "destroyed sensor end did not retain tombstone keys");
        }
        else
        {
            UseGone(frame - 4);
            return;
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.015f, 0.015f, 0.02f) });
        Gfx.EndPass();
    }

    // A ref of something that is gone is an error. One in each frame, for an error stops the frame.
    void UseGone(int step)
    {
        if (step == 0)
        {
            Check.Error("BodyState of a body that is gone", "the body is gone");
            _ = Phys2d.BodyState(keptRef ?? throw new Exception("no kept ref"));
        }
        else if (step == 1)
        {
            Check.Error("BodyShapes of a body that is gone", "the body is gone");
            _ = Phys2d.BodyShapes(keptRef ?? throw new Exception("no kept ref"));
        }
        else if (step == 2)
        {
            Check.Error("ShapeInfo of a shape that is gone", "the shape is gone");
            _ = Phys2d.ShapeInfo(keptShapeRef ?? throw new Exception("no kept shape ref"));
        }
        else if (step == 3)
        {
            Check.Error("ChainSegments of a chain that is gone", "the chain is gone");
            _ = Phys2d.ChainSegments(staleChainRef ?? throw new Exception("no stale chain ref"));
        }
        else if (step == 4)
        {
            Check.Error("JointInfo of a joint that is gone", "the joint is gone");
            _ = Phys2d.JointInfo(staleJointRef ?? throw new Exception("no stale joint ref"));
        }
        else
        {
            Check.Pass();
        }
    }

    static BodyState2d? BodyStateOf(WorldRef2d world, string key) => Phys2d.FindBody(world, key) is { } body ? Phys2d.BodyState(body) : null;
}
