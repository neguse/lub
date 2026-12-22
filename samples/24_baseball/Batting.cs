using Lub;

// The batter. He looks to first base, so his left side is the one that is nearer to the pitcher.
class Batter
{
    // Not when he runs already, or walks to first base
    public bool AtPlate = true;
    // How far his swing is, from 0 to 1. null when he does not swing.
    public float? Swing = null;
    // Where the bat meets the ball. He knows it from the moment in which the pitcher lets go.
    public Vec3 Contact = new Vec3(0, 1, 0.35f);

    public void SwingOn(float dt)
    {
        if (Swing is not { } swing) return;
        var next = swing + dt / Batting.SwingSeconds;
        Swing = next < 1 ? next : null;
    }
}

// The pose of a swing and the way of the bat, so that the bat is just at the ball when it comes.
// Everything is as the batter sees it: z to his front, which is the side of first base.
static class Batting
{
    public static readonly Vec3 Spot = new Vec3(-0.85f, 0, 0);
    public const float Yaw = Math.PI / 2;
    public const float SwingSeconds = 0.55f;
    // Of the whole swing: how he waits, and when he hits
    public const float StancePhase = 0.30f;
    public const float HitPhase = 0.52f;

    static float Strike(float phase) => MathUtil.Smoothstep(0.32f, HitPhase, phase);

    static float Follow(float phase) => MathUtil.Smoothstep(HitPhase, 0.92f, phase);

    public static Mat4 Bat(float phase, Vec3 contact)
    {
        var strike = Strike(phase);
        var follow = Follow(phase);
        var gripAtHit = new Vec3(-0.18f, Math.Clamp(contact.Y + 0.15f, 0.55f, 1.30f), Math.Clamp(contact.X + 0.24f, 0.05f, 0.50f));
        var grip = new Vec3(0.16f, 1.35f, 0.30f).Lerp(gripAtHit, strike).Lerp(new Vec3(-0.34f, 1.42f, 0.15f), follow);
        // From the grip to the ball
        var way = new Vec3(-contact.Z, contact.Y, contact.X - Spot.X) - gripAtHit;
        var yaw = MathUtil.Lerp(2.35f, way.Yaw(), strike) - 1.3f * follow;
        var tilt = MathUtil.Lerp(-1.05f, -Math.Atan2(way.Y, way.Ground().Length()), strike);
        return Mat4.Translate(grip) * Mat4.RotateY(yaw) * Mat4.RotateX(MathUtil.Lerp(tilt, -0.90f, follow));
    }

    // A batter at the plate, and the bat in the world.
    public static Mat4 BatAtPlate(float phase, Vec3 contact) =>
        Mat4.Translate(Spot) * Mat4.RotateY(Yaw) * Bat(phase, contact);

    public static Pose SwingPose(float phase, Vec3 contact)
    {
        var strike = Strike(phase);
        var follow = Follow(phase);
        var bat = Bat(phase, contact);
        // Down to a low ball, and to the front or back to one that comes there
        var dropAtHit = Math.Clamp(-0.18f + (contact.Y - 1) * 0.70f, -0.62f, -0.18f);
        var lean = 0.08f + Math.Max(0, 1 - contact.Y) * 0.15f * strike * (1 - follow);
        var twist = MathUtil.Lerp(0.12f, -1.10f, strike) - 0.45f * follow;
        return Pose.Rest() with
        {
            Drop = MathUtil.Lerp(MathUtil.Lerp(-0.10f, dropAtHit, strike), -0.10f, follow),
            Shift = Math.Clamp(contact.X, -0.19f, 0.26f) * strike * (1 - follow),
            Lean = lean,
            Twist = twist,
            HeadPitch = -lean,
            HeadYaw = -Yaw - twist, // To the pitcher all the time
            LeftHand = bat.MulPoint(Vec3.Zero),
            RightHand = bat.MulPoint(new Vec3(0, 0, 0.11f)),
            LeftElbow = new Vec3(-0.35f, 1.50f, 0.55f),
            LeftFoot = new Vec3(-0.30f - 0.10f * strike, 0.12f, 0.02f),
            RightFoot = new Vec3(0.30f, 0.12f, 0.02f),
        };
    }
}
