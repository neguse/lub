using Lub;

enum Tactic
{
    // Leans forward and pushes. Safe as long as the opponent holds against it.
    Push,
    // Steps back and pulls the opponent down
    Pull,
    // Steps aside and lets the opponent run past
    Dodge,
    // Stands low and holds out
    Brace,
}

// A wrestler is one capsule. Three layers move it, each one with forces only, so that the physics decides who falls:
// - Posture: a torque turns it upright, like a pole that is held on a hand. The torque has a limit, and a wrestler who leans too far falls.
// - Steps: a force brings it to the speed that it wants. It does not brake while it pushes, so it stumbles forward when the opponent is suddenly gone.
// - Tactics: two wrestlers who push hold each other up, so pushing alone decides nothing. A bout moves when one of them takes the support away.
//   How often he does that, and how deep he leans, makes the character of a wrestler.
class Wrestler
{
    const float CapsuleRadius = 0.35f;
    // Closer than this, they touch
    public const float TouchDistance = 2 * CapsuleRadius + 0.14f;
    const float ReachDistance = 2 * CapsuleRadius + 0.55f;

    // Posture. Beyond about 35 degrees gravity is stronger than MaxBalance. A push leans 15 to 25 degrees:
    // the closer these two are, the more a tap on the ring can decide.
    const float Balance = 6;
    const float BalanceDamping = 1.2f;
    const float MaxBalance = 1.55f;
    // Steps
    const float WalkSpeed = 0.9f;
    const float WalkForce = 1.5f;
    const float HomeForce = 1.5f;
    const float HomeDamping = 0.8f;
    // Tactics
    const float PullForce = 5;
    const float DodgeForce = 5.5f;
    // The torque that brings the opponent down while he is pulled or let past
    const float ThrowTorque = 3.2f;

    // 0 or 1
    public required int Index;
    public required string Name;
    public required float HomeX;
    public required Color Color;
    public required int BodyRgb;

    // The character. The wrestler pushes in pulses, and Counter is how likely he answers a deep lean of the opponent.
    public required float Push;
    public required float Lean;
    public required float PulseHertz;
    public required float PulsePhase;
    public required float Counter;

    public int Wins = 0;
    public Tactic Tactic = Tactic.Push;
    int tacticUntil = 0;
    // To which side he dodges, 1 or -1
    float side = 1;
    // How strong the pulse is now, 0 to 1. The push and the arms follow the same one.
    public float Pulse = 0;
    // Ticks that he has been lying down
    public int DownTicks = 0;
    // Ticks for which he is still squashed after a landing
    public int SquashTicks = 0;
    public BodyState3d State = new BodyState3d(Vec3.Zero, Quat.Identity, Vec3.Zero, Vec3.Zero, true);

    public Vec3 Up() => State.Rotation * Vec3.Up;

    // Nobody comes up again from 60 degrees.
    public bool IsDown() => Up().Y < 0.5f;

    public bool IsOut() => State.Position.Y < 0.35f || Flat(State.Position).LengthSq() > Ring.Radius * Ring.Radius;

    public bool HasLost() => IsOut() || DownTicks > 20;

    // Every bout has a new body, which stands at home.
    public BodyRef3d Declare(WorldRef3d world, int bout)
    {
        var body = Phys3d.Body(world, $"rikishi:{Index}", new BodyOptions3d
        {
            Type = Phys3dBodyType.Dynamic,
            Version = bout,
            Position = new Vec3(HomeX, Ring.TopY + 0.02f, 0),
            LinearDamping = 0.1f,
            AngularDamping = 0.5f,
        });
        // The friction is high: the feet stay where they are and the body tilts. He slides when a tap throws him into the air.
        _ = Phys3d.Shape(body, "solid",
            new CapsuleShape3d(new Vec3(0, CapsuleRadius, 0), new Vec3(0, 0.95f, 0), CapsuleRadius),
            new ShapeOptions { Friction = 0.85f });
        return body;
    }

    // After the step of the physics.
    public void Follow(BodyState3d next)
    {
        SquashTicks = Math.Max(SquashTicks - 1, 0);
        // A fall that ends at once is a landing
        if (State.Velocity.Y < -1.2f && next.Velocity.Y > State.Velocity.Y + 0.8f) SquashTicks = 7;
        State = next;
    }

    public void Breathe(float seconds)
    {
        Pulse = Math.Max(0, Math.Sin(seconds * PulseHertz * 2 * Math.PI + PulsePhase));
    }

    public void GoHome(BodyRef3d body)
    {
        Stand(body, MaxBalance);
        if (IsDown()) return;
        var way = Flat(new Vec3(HomeX, 0, 0) - State.Position);
        Phys3d.AddForce(body, way * HomeForce - Flat(State.Velocity) * HomeDamping);
    }

    public void Fight(BodyRef3d body, Wrestler opponent, BodyRef3d opponentBody, int tick)
    {
        Stand(body, Tactic == Tactic.Brace ? MaxBalance * 1.5f : MaxBalance);
        if (IsDown()) return;
        var way = Flat(opponent.State.Position - State.Position);
        var distance = way.Length();
        var toward = way.Normalize();
        var velocity = Flat(State.Velocity);
        if (tick >= tacticUntil) Decide(opponent, toward, distance < TouchDistance, tick);
        switch (Tactic)
        {
            case Tactic.Pull:
                Phys3d.AddForce(body, (toward * -1.8f - velocity) * PullForce);
                if (distance < ReachDistance) Phys3d.AddTorque(opponentBody, Throw(opponent, toward));
                break;
            case Tactic.Dodge:
                var aside = new Vec3(-toward.Z * side, 0, toward.X * side);
                Phys3d.AddForce(body, (aside * 2.3f - velocity) * DodgeForce);
                if (distance < ReachDistance) Phys3d.AddTorque(opponentBody, Throw(opponent, toward) * 0.7f);
                break;
            case Tactic.Brace:
                Phys3d.AddForce(body, velocity * -WalkForce);
                break;
            case Tactic.Push:
                var speed = velocity.Dot(toward);
                var missing = Math.Max(WalkSpeed - speed, 0);
                Phys3d.AddForce(body, toward * (missing * WalkForce) - (velocity - toward * speed) * WalkForce);
                if (distance >= TouchDistance) break;
                Phys3d.AddForce(body, toward * Push * Pulse);
                Phys3d.AddTorque(body, Flat(Up().Cross(toward)) * Lean * Pulse);
                break;
        }
    }

    // The torque that turns him upright, no stronger than limit.
    void Stand(BodyRef3d body, float limit)
    {
        // The length is the sine of the lean, the direction the axis that turns it back
        var spring = Up().Cross(Vec3.Up) * Balance;
        var strength = spring.Length();
        if (strength > limit) spring *= limit / strength;
        Phys3d.AddTorque(body, spring - State.AngularVelocity * BalanceDamping);
    }

    // The torque that brings the head of the opponent down toward this wrestler.
    static Vec3 Throw(Wrestler opponent, Vec3 toward) => Flat(opponent.Up().Cross(-toward)) * ThrowTorque;

    // Chooses what to do in the next moment.
    void Decide(Wrestler opponent, Vec3 toward, bool isTouching, int tick)
    {
        var opponentLean = -Flat(opponent.Up()).Dot(toward);
        var pushedBack = -Flat(State.Velocity).Dot(toward);
        var fromCenter = Flat(State.Position).Length();
        // 1 when the edge of the ring is right behind him
        var backToEdge = fromCenter > 0.01f ? -Flat(State.Position).Dot(toward) / fromCenter : 0;
        var danger = backToEdge > 0 ? fromCenter / Ring.Radius * backToEdge : 0;

        // He is likely to answer when the opponent leans, or when he is losing ground, and now and then he just tries
        var chance = (opponentLean > 0.10f ? Counter : 0) + (pushedBack > 0.12f ? Counter * 0.8f : 0) + Counter * 0.15f;
        var dice = Dice(tick * 97 + Index * 1013);
        if (isTouching && dice < chance && danger < 0.55f)
        {
            Tactic = Dice(tick * 131 + Index * 71) < 0.5f ? Tactic.Pull : Tactic.Dodge;
            tacticUntil = tick + 18;
            side = AnySide(tick);
        }
        else if (danger > 0.62f && dice < 0.8f)
        {
            Tactic = Tactic.Dodge;
            tacticUntil = tick + 16;
            side = AnySide(tick);
        }
        else if (dice > 0.9f)
        {
            Tactic = Tactic.Brace;
            tacticUntil = tick + 12;
        }
        else
        {
            Tactic = Tactic.Push;
            tacticUntil = tick + 18 + (int)(dice * 22);
        }
    }

    float AnySide(int tick) => Dice(tick * 193 + Index * 37) < 0.5f ? -1 : 1;

    // A number from 0 to 1 that depends on nothing but n, so the same taps always lead to the same bout.
    static float Dice(int n)
    {
        var x = Math.Sin(n * 12.9898f) * 43758.5453f;
        return x - Math.Floor(x);
    }

    // What is left of v in the plane of the ring.
    static Vec3 Flat(Vec3 v) => v with { Y = 0 };
}
