using Lub;

// Flying lasts until someone has the ball, so it may be on the ground too.
// AtFirst is the moment in which it has come to first base. In Settled only the runners go on.
enum Phase { Flying, Throwing, AtFirst, Settled, Foul }

// What happens after a hit. Who is out is not drawn by lot: it depends on who is where when.
class Play
{
    public required Phase Phase;
    // Where the ball comes down
    public required Vec3 Landing;
    // Whether someone was on the bases before the hit
    public required bool RunnersOn;
    public float Time = 0;
    public float HomeRunTime = 0;
    public Vec3 ThrowFrom = Vec3.Zero;
    float throwTime = 0;
    float throwSeconds = 0;
    float settledTime = 0;

    public void Step(Match match, float dt)
    {
        Time += dt;
        if (Phase == Phase.Settled) settledTime += dt;
        MoveBall(match, dt);
        if (Phase == Phase.Foul)
        {
            if (Time > 1.25f) match.CallFoul();
            return;
        }
        if (match.Ball.OverFence && Phase == Phase.Flying)
        {
            HomeRunTime = Time;
            match.Board.Announce("HOME RUN!", new Color(1, 0.85f, 0.25f));
            match.Runners.Advance(Field.HomeAgain);
            Phase = Phase.Settled;
        }
        match.MoveRunners(dt);
        MoveFielders(match, dt);
        if (Phase == Phase.Throwing) ThrowToFirst(match, dt);
        if (Phase == Phase.AtFirst) JudgeAtFirst(match);
        // No play takes longer than 14 seconds, whatever goes wrong
        var over = Phase == Phase.Settled ? match.Runners.AllStand() && settledTime > 0.65f : Time > 14;
        if (over) match.EndPlay();
    }

    void MoveBall(Match match, float dt)
    {
        var isLoose = Phase == Phase.Flying || Phase == Phase.Foul || match.Ball.OverFence && match.BallVisible;
        if (isLoose) match.Ball = match.Ball.Step(dt);
        // Behind the fence it is gone
        if (match.Ball.OverFence && match.Ball.Bounces > 0) match.BallVisible = false;
    }

    void MoveFielders(Match match, float dt)
    {
        var fielders = match.Fielders;
        foreach (var fielder in fielders.All)
        {
            if (fielder.Motion == Motion.Throw || fielder.Motion == Motion.Reach)
                fielder.MotionTime = Math.Min(1, fielder.MotionTime + dt / Motions.SecondsOf(fielder.Motion));
        }
        foreach (var fielder in fielders.All)
        {
            // The one before has caught it
            if (Phase == Phase.Settled) return;
            if (fielder == fielders.Chaser)
            {
                if (Phase == Phase.Flying) RunForBall(match, fielder, dt);
            }
            else if (fielder == fielders.Cover && match.Runners.Batter != null)
            {
                _ = fielder.RunTo(Field.Base(1) - new Vec3(0.25f, 0, 0.25f), Motions.RunSpeed, dt);
            }
            else
            {
                fielder.WalkHome(dt);
            }
        }
    }

    void RunForBall(Match match, Fielder fielder, float dt)
    {
        var ball = match.Ball;
        var place = ball.Position.Ground();
        var isInAir = ball.Bounces == 0 && !ball.Rolling;
        // To where it comes down, or to where it rolls
        var goal = isInAir ? Landing : (ball.Position + ball.Velocity * 0.35f).Ground();
        var farthest = Field.FenceRadius - 1.2f;
        if (goal.Length() > farthest) goal *= farthest / goal.Length();
        // Near the ball he looks at it, and puts himself so that it comes to the hand with the glove
        var way = place - fielder.At;
        var isNear = way.LengthSq() < 6.25f && ball.Position.Y < 2;
        if (isNear) goal = place - Mat4.RotateY(way.Yaw()).MulDir(new Vec3(-0.15f, 0, 0.45f));
        var isThere = fielder.RunTo(goal, Motions.RunSpeed, dt);
        if (isNear) fielder.Yaw = way.Yaw();

        // He has it when the glove gets to it, and not before
        var canCatch = isInAir ? ball.Velocity.Y < 0 : ball.Position.Y < 1.2f;
        if (canCatch && match.IsReaching(fielder) && match.BallOf(fielder).Distance(ball.Position) < 0.01f)
            Catch(match, fielder, isInAir);
        else if (isThere && !isInAir)
            fielder.Motion = Motion.Ready;
    }

    void Catch(Match match, Fielder fielder, bool isInAir)
    {
        fielder.CatchPose = match.CatchPoseOf(fielder, match.Ball.Position);
        match.Fielders.Holder = fielder;
        if (isInAir)
        {
            fielder.Start(Motion.Reach);
            match.Board.Outs++;
            match.Board.Announce("CAUGHT!", new Color(1, 0.6f, 0.3f));
            match.Runners.BatterOut(false);
            Phase = Phase.Settled;
            return;
        }
        // He throws to first base when the batter is not there yet and the way is not too long
        var depth = fielder.At.Length();
        if (match.Runners.Batter is { } batter && batter.Base < 1 && depth < 34)
        {
            fielder.Start(Motion.Throw);
            throwSeconds = Math.Max(0.25f, match.Ball.Position.Ground().Distance(Field.Base(1)) / 30);
            Phase = Phase.Throwing;
            return;
        }
        fielder.Start(Motion.Ready);
        // The deeper the ball went and the longer it took, the further they get
        var bases = depth > 72 && Time > 5.5f ? 3 : depth > 62 || Time > 4.6f ? 2 : 1;
        match.Board.Announce(bases == 1 ? "HIT!" : bases == 2 ? "DOUBLE!" : "TRIPLE!", new Color(0.55f, 1, 0.6f));
        match.Runners.Advance(bases);
        match.Runners.Batter = null;
        Phase = Phase.Settled;
    }

    void ThrowToFirst(Match match, float dt)
    {
        throwTime += dt;
        if (match.Fielders.Holder is { } thrower)
        {
            ThrowFrom = match.BallOf(thrower);
            if (throwTime >= Motions.ThrowReleaseSeconds) match.Fielders.Holder = null;
        }
        if (match.Fielders.Cover is not { } receiver) return;
        receiver.Yaw = (ThrowFrom - receiver.At).Yaw();
        if (receiver.Motion != Motion.Run) receiver.Motion = Motion.Ready;
        var part = Math.Clamp((throwTime - Motions.ThrowReleaseSeconds) / throwSeconds, 0, 1);
        var arc = new Vec3(0, Math.Sin(part * Math.PI) * 1.4f, 0);
        match.Ball = match.Ball with { Position = ThrowFrom.Lerp(match.BallOf(receiver), part) + arc };
        if (part < 1) return;
        match.Fielders.Holder = receiver;
        Phase = Phase.AtFirst;
    }

    // The one with the ball has to be at the base, and the batter not there yet.
    void JudgeAtFirst(Match match)
    {
        if (match.Fielders.Cover is not { } receiver || receiver.At.DistanceSq(Field.Base(1)) >= 0.36f) return;
        if (match.Runners.Batter is { } batter && batter.Base < 1)
        {
            match.Board.Outs++;
            match.Board.Announce("OUT!", new Color(1, 0.5f, 0.3f));
            match.Runners.BatterOut(true);
        }
        else
        {
            match.Board.Announce("SAFE!", new Color(0.5f, 1, 0.6f));
            match.Runners.Batter = null;
        }
        receiver.Start(Motion.Ready);
        Phase = Phase.Settled;
    }
}
