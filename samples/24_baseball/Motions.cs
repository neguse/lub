using Lub;

// What someone does. Bind is not for the game: it is the body as it was made, to look at in the model view.
enum Motion { Idle, Ready, Run, Windup, Swing, Reach, Crouch, Throw, Bind }

// The poses of all motions, made of numbers and not of keyframes.
static class Motions
{
    public const float RunSpeed = 7.2f; // m/s
    // How far the legs swing in a second at that speed (rad). Two steps are one turn.
    const float RunRate = 11;
    const float RunSeconds = 2 * Math.PI / RunRate;
    const float BreathRate = 2.1f;

    const float ThrowSeconds = 0.45f;
    // When the ball leaves the hand: for the pitcher as a part of the whole motion, and for a throw in seconds
    public const float WindupRelease = 0.60f;
    public const float ThrowReleaseSeconds = 0.24f;
    const float ThrowRelease = ThrowReleaseSeconds / ThrowSeconds;

    // How far the legs turn on the way.
    public static float RunPhase(float distance) => distance / RunSpeed * RunRate;

    // How long a motion takes, or one turn of a motion that goes on and on.
    public static float SecondsOf(Motion motion) => motion switch
    {
        Motion.Windup => 1.1f,
        Motion.Swing => Batting.SwingSeconds,
        Motion.Throw or Motion.Reach => ThrowSeconds,
        Motion.Run => RunSeconds,
        Motion.Idle or Motion.Ready or Motion.Crouch or Motion.Bind => 2 * Math.PI / BreathRate,
    };

    // Whether it is done once. Then the time of Of goes from 0 to 1.
    public static bool IsOnce(Motion motion) => motion switch
    {
        Motion.Windup or Motion.Swing or Motion.Reach or Motion.Throw => true,
        Motion.Idle or Motion.Ready or Motion.Run or Motion.Crouch or Motion.Bind => false,
    };

    // time is in seconds or, for what is done once, from 0 to 1. contact is where the bat meets the ball.
    public static Pose Of(Motion motion, float time, float runPhase, Vec3 contact) => motion switch
    {
        Motion.Idle => Idle(time),
        Motion.Ready => Ready(),
        Motion.Run => Run(runPhase),
        Motion.Windup => Windup(time),
        Motion.Swing => Batting.SwingPose(time, contact),
        Motion.Reach => Reach(),
        Motion.Crouch => Crouch(),
        Motion.Throw => Throw(time),
        Motion.Bind => Pose.Rest() with { AsMade = true },
    };

    // Breathes.
    public static Pose Idle(float time)
    {
        var lean = 0.015f * Math.Sin(time * BreathRate);
        return Pose.Rest() with { Lean = lean, HeadPitch = -lean };
    }

    public static Pose Ready() => Pose.Rest() with
    {
        Lean = 0.28f,
        Drop = -0.10f,
        HeadPitch = -0.28f,
        LeftHand = new Vec3(-0.18f, 1.0f, 0.43f),
        RightHand = new Vec3(0.18f, 1.0f, 0.35f),
        LeftFoot = new Vec3(-0.26f, 0.12f, 0.03f),
        RightFoot = new Vec3(0.26f, 0.12f, -0.03f),
    };

    public static Pose Crouch() => Ready() with
    {
        Drop = -0.43f,
        KneeSpread = 0.85f,
        LeftHand = new Vec3(-0.09f, 0.83f, 0.43f),
        RightHand = new Vec3(0.18f, 0.55f, 0.12f),
        LeftFoot = new Vec3(-0.24f, 0.12f, -0.04f),
        RightFoot = new Vec3(0.24f, 0.12f, -0.04f),
    };

    static Pose Reach() => Pose.Rest() with
    {
        HeadPitch = -0.60f,
        LeftHand = new Vec3(-0.18f, 1.90f, 0.27f),
        RightHand = new Vec3(0.25f, 1.57f, 0.30f),
    };

    public static Pose Run(float phase)
    {
        var swing = Math.Sin(phase);
        var pose = Pose.Rest() with
        {
            Drop = -0.28f + 0.02f * Math.Cos(2 * phase),
            Lean = 0.24f,
            Twist = 0.06f * swing,
            HeadPitch = -0.24f,
            HeadYaw = -(0.06f * swing),
            LeftFoot = RunningFoot(phase, Side.Left),
            RightFoot = RunningFoot(phase + Math.PI, Side.Right),
        };
        var (leftElbow, leftHand) = RunningArm(pose, Side.Left);
        var (rightElbow, rightHand) = RunningArm(pose, Side.Right);
        return pose with { LeftElbow = leftElbow, LeftHand = leftHand, RightElbow = rightElbow, RightHand = rightHand };
    }

    // How much of a turn the foot is on the ground, and how much in the air
    const float OnGround = 0.28f;
    const float InAir = 0.72f;

    // On the ground the foot goes back just as fast as the runner goes on, so it does not slide.
    static Vec3 RunningFoot(float phase, Side side)
    {
        var turns = phase / (2 * Math.PI);
        var part = turns - Math.Floor(turns);
        var stride = RunSpeed * RunSeconds * OnGround;
        if (part < OnGround) return new Vec3(0.17f, 0.12f, stride * (0.5f - part / OnGround)).On(side);
        var swing = (part - OnGround) / InAir;
        return new Vec3(0.17f, 0.12f + Math.Sin(swing * Math.PI) * 0.24f, stride * (-0.5f + MathUtil.Smoothstep(0, 1, swing))).On(side);
    }

    // The arm swings against the foot of its side, with a right angle in the elbow.
    static (Vec3 Elbow, Vec3 Hand) RunningArm(Pose pose, Side side)
    {
        var aside = 0.035f;
        var length = Body.Shoulder.Distance(Body.Elbow);
        var upper = Math.Sqrt(length * length - aside * aside);
        var lower = Body.Elbow.Distance(Body.Wrist);
        var angle = -pose.Foot(side).Z * 1.4f;
        var sine = Math.Sin(angle);
        var cosine = Math.Cos(angle);
        var elbow = Body.Shoulder.On(side) + new Vec3(aside, -upper * cosine, upper * sine).On(side);
        return (elbow, pose.Trunk().MulPoint(elbow + new Vec3(0, lower * sine, lower * cosine)));
    }

    // The pitcher takes the ball out of the glove, lifts the leg, steps to the front and throws.
    static Pose Windup(float time)
    {
        var rest = Pose.Rest();
        var join = MathUtil.Smoothstep(0, 0.18f, time);
        var load = MathUtil.Smoothstep(0.20f, 0.45f, time);
        var strike = MathUtil.Smoothstep(0.50f, WindupRelease, time);
        var follow = MathUtil.Smoothstep(WindupRelease, 0.90f, time);
        var lift = MathUtil.Smoothstep(0.05f, 0.35f, time);
        var step = MathUtil.Smoothstep(0.38f, 0.56f, time);
        var twist = MathUtil.Lerp(0.20f * load, -0.30f, strike) - 0.10f * follow;
        var lean = MathUtil.Lerp(-0.08f * load, 0.28f, strike) + 0.08f * follow;
        return rest with
        {
            Drop = MathUtil.Lerp(0, -0.23f, MathUtil.Smoothstep(0.38f, WindupRelease, time)),
            Twist = twist,
            Lean = lean,
            HeadPitch = -lean,
            HeadYaw = -twist,
            BallAt = MathUtil.Smoothstep(0.16f, 0.24f, time),
            LeftHand = rest.LeftHand.Lerp(new Vec3(-0.07f, 1.23f, 0.30f), join)
                .Lerp(new Vec3(-0.12f, 1.20f, 0.34f), load)
                .Lerp(new Vec3(-0.18f, 1.02f, 0.30f), strike),
            RightHand = rest.RightHand.Lerp(new Vec3(0.05f, 1.23f, 0.30f), join)
                .Lerp(new Vec3(0.44f, 1.55f, -0.17f), load)
                .Lerp(new Vec3(0.14f, 1.57f, 0.60f), strike)
                .Lerp(new Vec3(-0.20f, 0.97f, 0.40f), follow),
            LeftFoot = rest.LeftFoot.Lerp(new Vec3(-0.16f, 0.65f, 0.15f), lift).Lerp(new Vec3(-0.20f, 0.12f, 0.47f), step),
            RightFoot = rest.RightFoot.Lerp(new Vec3(0.20f, 0.12f, -0.12f), step),
        };
    }

    public static Pose Throw(float time)
    {
        var ready = Ready();
        var load = MathUtil.Smoothstep(0.20f, 0.40f, time);
        var release = MathUtil.Smoothstep(0.40f, ThrowRelease, time);
        var follow = MathUtil.Smoothstep(ThrowRelease, 0.90f, time);
        var twist = MathUtil.Lerp(0.25f * load, -0.25f, release);
        var lean = 0.10f + 0.15f * release;
        // The hand goes around the shoulder and not through it
        var around = new Vec3(0.15f * Math.Sin(load * Math.PI) * (1 - release), 0, 0);
        return ready with
        {
            Drop = -0.12f,
            Twist = twist,
            Lean = lean,
            HeadPitch = -lean,
            HeadYaw = -twist,
            BallAt = MathUtil.Smoothstep(0.10f, 0.28f, time),
            LeftHand = new Vec3(-0.08f, 1.03f, 0.30f).Lerp(new Vec3(-0.18f, 1.0f, 0.30f), load),
            RightHand = new Vec3(0.03f, 1.03f, 0.30f)
                .Lerp(new Vec3(0.42f, 1.45f, -0.15f), load)
                .Lerp(new Vec3(0.10f, 1.36f, 0.63f), release)
                .Lerp(new Vec3(-0.20f, 0.95f, 0.30f), follow) + around,
            RightElbow = ready.RightElbow.Lerp(new Vec3(0.35f, 1.0f, 0.55f), follow),
        };
    }

    // Someone who holds the glove at hand, as seen from where he stands. The lower it is, the more he bends his knees.
    public static Pose Catch(Vec3 hand)
    {
        var ready = Ready();
        var low = 1 - MathUtil.Smoothstep(0.10f, 0.90f, hand.Y);
        var drop = MathUtil.Lerp(Math.Clamp(hand.Y - 1.15f, -0.60f, 0), -0.74f, low);
        var lean = 0.24f + 0.39f * low;
        return ready with
        {
            Drop = drop,
            Shift = -0.4f * low * (1 - low),
            Lean = lean,
            HeadPitch = -lean - 0.32f * MathUtil.Smoothstep(1.4f, 1.8f, hand.Y),
            KneeSpread = MathUtil.Lerp(ready.KneeSpread, 0.85f, low),
            LeftHand = hand,
            RightHand = new Vec3(0.20f, 1.0f + drop, 0.30f),
            LeftElbow = GlovesElbow,
            LeftFoot = ready.LeftFoot.Lerp(new Vec3(-0.24f, 0.12f, -0.04f), low),
            RightFoot = ready.RightFoot.Lerp(new Vec3(0.24f, 0.12f, -0.04f), low),
        };
    }

    // The same for the catcher, who is down already.
    public static Pose CatchCrouched(Vec3 hand)
    {
        var low = 1 - MathUtil.Smoothstep(0.10f, 0.75f, hand.Y);
        var high = MathUtil.Smoothstep(0.85f, 1.50f, hand.Y);
        var drop = -0.43f - 0.31f * low + 0.15f * high;
        var lean = 0.28f + 0.35f * low;
        return Crouch() with
        {
            Drop = drop,
            Lean = lean,
            HeadPitch = -lean - 0.15f * high,
            LeftHand = hand,
            RightHand = new Vec3(0.18f, 0.85f + drop * 0.70f, 0.12f),
            LeftElbow = GlovesElbow,
        };
    }

    static readonly Vec3 GlovesElbow = new Vec3(-0.35f, 1.10f, 0.55f);
}
