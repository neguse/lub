using Lub;

// The crane: a carriage on rails, and the head with two claws that hangs from it on one wire.
// The game moves only the carriage, the length of the wire and the pull of the claws, and the physics does the rest.
class Crane
{
    public const float CarriageY = 0.78f;
    // From the middle of the head up to the wire
    public const float HeadTop = 0.06f;
    // Home is above the chute
    public const float HomeX = 0.16f;
    public const float HomeZ = 0.275f;
    // So far to the right and to the back that the open claws do not touch the glass
    public const float MinX = -0.15f;
    public const float MinZ = -0.30f;

    // The keys of the bodies that are drawn
    public const string Head = "head";
    public const string RightClaw = "finger:r";
    public const string LeftClaw = "finger:l";
    public const string Plunger = "plunger";

    const float CarriageSpeed = 0.15f; // m/s
    const float WinchSpeed = 0.20f; // m/s
    const float ShortestWire = 0.15f;
    const float LongestWire = 0.56f;
    const float OpenAngle = 0.85f; // rad
    const float ShoulderX = 0.10f;
    const float ShoulderY = -0.01f;
    const float PlungerY = 0.02f;
    const float PlungerStroke = 0.079f;
    // The parts of the head hold together harder than a joint does by itself
    static readonly JointSpring Stiff = new JointSpring(120, 2);

    public float X = HomeX;
    public float Z = HomeZ;
    float wire = ShortestWire;
    int slackTicks = 0;

    public Vec3 Carriage() => new Vec3(X, CarriageY, Z);

    public void MoveRight(float dt)
    {
        X = Math.Max(X - CarriageSpeed * dt, MinX);
    }

    public void MoveBack(float dt)
    {
        Z = Math.Max(Z - CarriageSpeed * dt, MinZ);
    }

    // Gives true when the carriage is there.
    public bool MoveHome(float dt)
    {
        var step = CarriageSpeed * dt;
        var toX = HomeX - X;
        var toZ = HomeZ - Z;
        X += Math.Clamp(toX, -step, step);
        Z += Math.Clamp(toZ, -step, step);
        return Math.Abs(toX) < 0.002f && Math.Abs(toZ) < 0.002f;
    }

    public void PayOut(float dt)
    {
        wire = Math.Min(wire + WinchSpeed * dt, LongestWire);
    }

    // Gives true when the head is up again.
    public bool WindUp(float dt)
    {
        wire = Math.Max(wire - WinchSpeed * dt, ShortestWire);
        return wire <= ShortestWire;
    }

    // Counts the ticks in which the wire is longer than the way to the head. Called in every tick on the way down.
    public void FeelWire(WorldRef3d world)
    {
        if (world.StateOf(Head) is not { } head) return;
        slackTicks = wire - Carriage().Distance(WireEnd(head)) > 0.03f ? slackTicks + 1 : 0;
    }

    // Whether the head has come down on something: a real machine knows it too when the wire gets slack.
    // Some ticks have to pass, because the wire is also slack for a moment while the head swings.
    public bool HasLanded() => slackTicks >= 8;

    public bool IsAtBottom() => wire >= LongestWire;

    // Where the wire holds the head.
    public static Vec3 WireEnd(BodyState3d head) => head.Position + head.Rotation * new Vec3(0, HeadTop, 0);

    // pull is the force of the coil that closes the claws (N). At 0 the spring opens them.
    // dt is the time until the next declaration, in which the carriage goes where it has to be.
    public void Declare(WorldRef3d world, float pull, float dt)
    {
        var start = new Vec3(HomeX, CarriageY - ShortestWire - HeadTop, HomeZ);
        var carriage = Phys3d.Body(world, "carriage", new BodyOptions3d
        {
            Type = Phys3dBodyType.Kinematic,
            Position = new Vec3(HomeX, CarriageY, HomeZ),
        });
        Phys3d.SetTarget(carriage, Carriage(), Quat.Identity, dt);
        var head = Phys3d.Body(world, Head, new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            // A new length of the wire does not wake a body that sleeps
            Sleep = false,
            LinearDamping = 0.15f,
            AngularDamping = 0.5f,
            Position = start,
        });
        _ = Phys3d.Shape(head, "solid", new CylinderShape3d { Height = 0.08f, Radius = 0.105f, CenterY = 0.06f },
            new ShapeOptions { Density = 400, Friction = 0.3f }); // 1.1 kg
        DeclareWire(world, carriage, head);

        var right = DeclareClaw(world, RightClaw, start, 1);
        var left = DeclareClaw(world, LeftClaw, start, -1);
        DeclareShoulder(world, "claw:r", head, right, 1, new JointLimit(0, OpenAngle));
        DeclareShoulder(world, "claw:l", head, left, -1, new JointLimit(-OpenAngle, 0));
        var plunger = DeclarePlunger(world, head, start, pull);
        DeclareLink(world, "link:r", plunger, right);
        DeclareLink(world, "link:l", plunger, left);
    }

    void DeclareWire(WorldRef3d world, BodyRef3d carriage, BodyRef3d head)
    {
        var top = new Vec3(0, HeadTop, 0);
        // A spring without strength and a limit make a rope: it pulls, and never pushes
        _ = Phys3d.Joint(world, "wire", new JointOptions3d
        {
            BodyA = carriage,
            BodyB = head,
            AnchorB = top,
            Kind = new DistanceJoint3d { Length = wire, Spring = new JointSpring(0, 0), Limit = new JointLimit(0.02f, wire) },
        });
        // Beside the wire a real head has a thick power cable, which is too stiff to let the head turn freely.
        // It holds only the direction, and gives way when the head lands on something.
        _ = Phys3d.Joint(world, "harness", new JointOptions3d
        {
            BodyA = carriage,
            BodyB = head,
            Kind = new MotorJoint3d { AngularSpring = new JointSpring(1.2f, 1), MaxSpringTorque = 2.5f },
        });
    }

    static BodyRef3d DeclareClaw(WorldRef3d world, string key, Vec3 start, float side)
    {
        var claw = Phys3d.Body(world, key, new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            AngularDamping = 1,
            Position = start + new Vec3(side * ShoulderX, ShoulderY, 0),
        });
        Claw.Declare(claw, side);
        return claw;
    }

    // The claw turns freely in the shoulder. What moves it is the plunger.
    static void DeclareShoulder(WorldRef3d world, string key, BodyRef3d head, BodyRef3d claw, float side, JointLimit limit)
    {
        _ = Phys3d.Joint(world, key, new JointOptions3d
        {
            Constraint = Stiff,
            BodyA = head,
            BodyB = claw,
            AnchorA = new Vec3(side * ShoulderX, ShoulderY, 0),
            Kind = new RevoluteJoint3d { Axis = Vec3.Forward, Limit = limit },
        });
    }

    // One plunger in the head moves both claws. Its spring and its weight push it down, which opens them.
    static BodyRef3d DeclarePlunger(WorldRef3d world, BodyRef3d head, Vec3 start, float pull)
    {
        var plunger = Phys3d.Body(world, Plunger, new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            Position = start + new Vec3(0, PlungerY, 0),
        });
        // 0.2 kg. It is inside of the head, so it hits nothing.
        _ = Phys3d.Shape(plunger, "solid", new BoxShape3d { HalfSize = Vec3.Splat(0.02f) },
            new ShapeOptions { Density = 3125, Filter = new CollisionFilter(1, 0) });
        _ = Phys3d.Joint(world, "actuator", new JointOptions3d
        {
            Constraint = Stiff,
            BodyA = head,
            BodyB = plunger,
            AnchorA = new Vec3(0, PlungerY, 0),
            Kind = new PrismaticJoint3d
            {
                Axis = Vec3.Up,
                Limit = new JointLimit(-PlungerStroke, 0),
                Spring = new JointSpring(4, 1),
                Target = -PlungerStroke,
            },
        });
        // The coil pulls the plunger up and the head down with the same force. No force ever acts on a prize.
        var force = Phys3d.BodyState(head).Rotation * new Vec3(0, pull, 0);
        Phys3d.AddForce(plunger, force);
        Phys3d.AddForceAt(head, -force, Phys3d.BodyState(plunger).Position);
        return plunger;
    }

    // A rod between the plunger and the lever of a claw.
    static void DeclareLink(WorldRef3d world, string key, BodyRef3d plunger, BodyRef3d claw)
    {
        _ = Phys3d.Joint(world, key, new JointOptions3d
        {
            Constraint = Stiff,
            BodyA = plunger,
            BodyB = claw,
            AnchorB = new Vec3(0, Claw.LeverY, 0),
            Kind = new DistanceJoint3d { Length = 0.104403f },
        });
    }
}
