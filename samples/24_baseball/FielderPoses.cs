using Lub;

// How a fielder looks at a moment of the match. The match asks for it too: the ball is caught when the hand gets to it.
static class FielderPoses
{
    // How far he can reach
    const float Reach = 1.15f;

    // The angle around y in which he stands.
    public static float FacingOf(this Match match, Fielder fielder)
    {
        if (fielder.Motion == Motion.Throw)
        {
            var turn = (Field.Base(1) - fielder.At).Yaw() - fielder.Yaw;
            // The shorter way around
            var shorter = Math.Atan2(Math.Sin(turn), Math.Cos(turn));
            return fielder.Yaw + shorter * MathUtil.Smoothstep(0, 0.20f, fielder.MotionTime);
        }
        if (fielder.Motion == Motion.Run || match.IsBusy(fielder)) return fielder.Yaw;
        return fielder.Position switch
        {
            Position.Pitcher => Math.PI,
            Position.Catcher => 0,
            _ => (-fielder.At).Yaw(), // To home plate
        };
    }

    // Whether he has to do with the ball now, and does not look to home plate.
    static bool IsBusy(this Match match, Fielder fielder)
    {
        if (match.Stage != Stage.Live || match.Play is not { } play) return false;
        return fielder == match.Fielders.Chaser || fielder == match.Fielders.Holder
            || fielder == match.Fielders.Cover && play.Phase == Phase.Throwing;
    }

    // Whether he holds the glove to a ball that comes or lies near him.
    public static bool IsReaching(this Match match, Fielder fielder) =>
        match.Stage == Stage.Live && match.Play is { } play && play.Phase == Phase.Flying && fielder == match.Fielders.Chaser
            && match.Ball.Position.Y < 2 && fielder.At.DistanceSq(match.Ball.Position.Ground()) < Reach * Reach;

    public static Pose PoseOf(this Match match, Fielder fielder)
    {
        if (fielder.Position == Position.Catcher) return match.PoseOfCatcher(fielder);
        if (match.IsReaching(fielder)) return match.CatchPoseOf(fielder, match.Ball.Position);
        if (fielder == match.Fielders.Holder && fielder.CatchPose is { } caught)
        {
            return fielder.Motion == Motion.Throw
                ? caught.Lerp(Motions.Throw(fielder.MotionTime), MathUtil.Smoothstep(0, 0.20f, fielder.MotionTime))
                : caught;
        }
        var time = Motions.IsOnce(fielder.Motion) ? fielder.MotionTime : match.Time;
        return Motions.Of(fielder.Motion, time, fielder.RunPhase, match.Batter.Contact);
    }

    static Pose PoseOfCatcher(this Match match, Fielder catcher)
    {
        var crouch = Motions.Crouch();
        if (catcher == match.Fielders.Holder && catcher.CatchPose is { } caught)
            return caught.Lerp(crouch, catcher.Motion == Motion.Reach ? MathUtil.Smoothstep(0.10f, 0.45f, catcher.MotionTime) : 1);
        if (match.Stage != Stage.Pitch) return crouch;
        // The glove is where the ball will come before it is there
        var arrival = match.Ball.Glide(Math.Max(0, match.Ball.TimeTo(Pitch.GloveZ))).Position;
        return crouch.Lerp(match.CatchPoseOf(catcher, arrival), MathUtil.Smoothstep(0, 0.20f, match.StageTime));
    }

    // The pose in which he has a ball that is there.
    public static Pose CatchPoseOf(this Match match, Fielder fielder, Vec3 ball)
    {
        var hand = Mat4.RotateY(-match.FacingOf(fielder)).MulPoint(ball - fielder.At) - new Vec3(0, 0.04f, 0.09f);
        return fielder.Position == Position.Catcher ? Motions.CatchCrouched(hand) : Motions.Catch(hand);
    }

    // Where the ball is in the world while he has it.
    public static Vec3 BallOf(this Match match, Fielder fielder) =>
        (Mat4.Translate(fielder.At) * Mat4.RotateY(match.FacingOf(fielder))).MulPoint(Rig.Make(match.PoseOf(fielder)).Ball);
}
