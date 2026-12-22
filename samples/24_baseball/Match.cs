using Lub;

// Every pitch goes from BetweenPitches through Windup and Pitch to Call. Live comes before Call when the ball is hit.
enum Stage { Intro, BetweenPitches, Windup, Pitch, Live, Call, Change, End }

// The match and everything that is on the field. Nothing in it draws or asks the engine for anything.
class Match
{
    public Stage Stage = Stage.Intro;
    public float StageTime = 0;
    // Since the start of the match, also while it stands still
    public float Time = 0;

    public ScoreBoard Board = new ScoreBoard { };
    public Fielders Fielders = new Fielders { };
    public Runners Runners = new Runners { };
    public Batter Batter = new Batter { };
    public Ball Ball = new Ball(Vec3.Zero, Vec3.Zero, 0, false, false);
    public bool BallVisible = false;
    // From a hit until the next pitch is prepared
    public Play? Play = null;

    Pitch pitch = new Pitch(Vec2.Zero, false, Swing.None, new Drive(0, 0, 0));
    // The next one comes as soon as the call has been shown
    bool batterIsDone = false;
    // The match stands still for some ticks when the bat meets the ball
    float standstill = 0;
    // The seed is always the same, so every run shows the same match
    Random random = new Random { Seed = 0x0B5EBA11 };

    static readonly Color White = new Color(1, 0.98f, 0.9f);

    public void SetUp()
    {
        Fielders.GoHomeAtOnce();
        Runners = new Runners { };
        Batter = new Batter { };
        BallVisible = false;
    }

    public void Tick(float dt)
    {
        Time += dt;
        if (standstill > 0) standstill -= dt;
        else Advance(dt);
        MoveCatcher(dt);
    }

    // He is down all the time, but for the moment in which he has caught a pitch.
    void MoveCatcher(float dt)
    {
        var catcher = Fielders.At(Position.Catcher);
        if (catcher.Motion == Motion.Reach) catcher.MotionTime += dt;
        if (catcher.Motion != Motion.Reach || catcher.MotionTime > 0.5f) catcher.Motion = Motion.Crouch;
    }

    void Enter(Stage stage)
    {
        Stage = stage;
        StageTime = 0;
        if (stage == Stage.BetweenPitches) Play = null;
    }

    void Advance(float dt)
    {
        StageTime += dt;
        Board.NoticeAge += dt;
        switch (Stage)
        {
            case Stage.Intro:
                if (StageTime <= 1.8f) break;
                Board.AnnounceStart();
                Enter(Stage.BetweenPitches);
                break;
            case Stage.BetweenPitches:
                Prepare(dt);
                break;
            case Stage.Windup:
                var pitcher = Fielders.At(Position.Pitcher);
                pitcher.MotionTime += dt / Motions.SecondsOf(Motion.Windup);
                if (pitcher.MotionTime >= Motions.WindupRelease) LetGo(pitcher);
                break;
            case Stage.Pitch:
                FollowPitch(dt);
                break;
            case Stage.Live:
                Batter.SwingOn(dt);
                if (Play is { } play) play.Step(this, dt);
                break;
            case Stage.Call:
                Batter.SwingOn(dt);
                MoveRunners(dt);
                if (StageTime > 0.95f) Enter(Stage.BetweenPitches);
                break;
            case Stage.Change:
                if (StageTime > 1.8f) ChangeSides();
                break;
            case Stage.End:
                if (StageTime <= 5) break;
                Board = new ScoreBoard { };
                SetUp();
                Enter(Stage.BetweenPitches);
                break;
        }
    }

    // Waits until everyone is where he belongs, but not for long. Nobody would watch it.
    void Prepare(float dt)
    {
        foreach (var fielder in Fielders.All)
        {
            if (fielder.Position != Position.Catcher) fielder.WalkHome(dt);
        }
        MoveRunners(dt);
        if (batterIsDone)
        {
            batterIsDone = false;
            Batter = new Batter { };
            Runners.Batter = null;
            Runners.Retired = null;
            Board.NextBatter();
        }
        if (StageTime <= 1.05f || !Runners.AllStand() && StageTime <= 6) return;
        if (Board.Outs < 3)
        {
            StartPitch();
            return;
        }
        Enter(Stage.Change);
        Board.Announce("CHANGE", new Color(0.9f, 0.9f, 0.95f));
    }

    void ChangeSides()
    {
        if (Board.NextHalf())
        {
            SetUp();
            Enter(Stage.BetweenPitches);
            return;
        }
        Runners = new Runners { };
        Board.AnnounceEnd();
        Enter(Stage.End);
    }

    void StartPitch()
    {
        foreach (var fielder in Fielders.All) fielder.CatchPose = null;
        pitch = Pitch.Draw(random);
        var pitcher = Fielders.At(Position.Pitcher);
        pitcher.Start(Motion.Windup);
        Fielders.Holder = pitcher;
        BallVisible = true;
        Enter(Stage.Windup);
    }

    // The ball gets the speed with which it falls just to its goal.
    void LetGo(Fielder pitcher)
    {
        var from = this.BallOf(pitcher);
        var goal = pitch.Contact();
        var time = Math.Abs(goal.Z - from.Z) / random.Between(31, 40);
        Ball = Ball.From(from, (goal - from) / time + new Vec3(0, 0.5f * Ball.Gravity * time, 0));
        Batter.Contact = goal;
        Fielders.Holder = null;
        Enter(Stage.Pitch);
    }

    void FollowPitch(float dt)
    {
        var pitcher = Fielders.At(Position.Pitcher);
        pitcher.MotionTime = Math.Min(1, pitcher.MotionTime + dt / Motions.SecondsOf(Motion.Windup));

        var hits = pitch.Swing == Swing.Foul || pitch.Swing == Swing.Fair;
        var end = hits ? Pitch.ContactZ : Pitch.GloveZ;
        var flight = Math.Min(dt, Math.Max(0, Ball.TimeTo(end)));
        Ball = Ball.Glide(flight);

        // The catcher moves to where it will come
        var catcher = Fielders.At(Position.Catcher);
        var arrival = Ball.Position.X + Ball.Velocity.X * Math.Max(0, Ball.TimeTo(Pitch.GloveZ));
        catcher.At = catcher.At with { X = MathUtil.Lerp(catcher.At.X, arrival, Math.Min(1, dt * 12)) };

        // The swing starts early enough to hit, so it is counted back from there
        var left = Ball.TimeTo(Pitch.ContactZ);
        if (pitch.Swing != Swing.None && left < Batting.HitPhase * Batting.SwingSeconds)
            Batter.Swing = Math.Clamp(Batting.HitPhase - left / Batting.SwingSeconds, 0, 1);

        if (flight >= dt && Ball.Position.Z > end) return;
        if (hits) Hit(dt);
        else CatchPitch(catcher);
    }

    void CatchPitch(Fielder catcher)
    {
        var isBall = pitch.Swing == Swing.None && !pitch.InZone;
        if (isBall) Board.Balls++;
        else Board.Strikes++;
        Board.Announce(isBall ? "BALL" : pitch.Swing == Swing.Miss ? "SWING & MISS" : "STRIKE", White);
        catcher.Start(Motion.Reach);
        catcher.CatchPose = this.CatchPoseOf(catcher, Ball.Position);
        Fielders.Holder = catcher;
        Call();
    }

    void Hit(float dt)
    {
        standstill = 0.035f;
        var isFair = pitch.Swing == Swing.Fair;
        var drive = isFair ? pitch.Fair : Drive.DrawFoul(random);
        Ball = Ball.From(Ball.Position, drive.Velocity());
        Batter.Swing = Batting.HitPhase;
        var landing = Ball.Landing(dt);
        Play = new Play { Phase = isFair ? Phase.Flying : Phase.Foul, Landing = landing, RunnersOn = Runners.All.Count > 0 };
        Enter(Stage.Live);
        if (!isFair) return;
        Batter.AtPlate = false;
        Runners.StartFromPlate(true);
        Fielders.Chase(landing);
    }

    // A foul counts as a strike, but nobody is out by it.
    public void CallFoul()
    {
        if (Board.Strikes < 2) Board.Strikes++;
        Board.Announce("FOUL", White);
        BallVisible = false;
        Call();
    }

    void Call()
    {
        Enter(Stage.Call);
        if (Board.Strikes >= 3)
        {
            Board.Outs++;
            Board.Announce("STRIKE OUT!", new Color(1, 0.5f, 0.3f));
            batterIsDone = true;
        }
        else if (Board.Balls >= 4)
        {
            Board.Announce("WALK", new Color(0.5f, 0.9f, 1));
            Runners.Walk();
            Batter.AtPlate = false;
            batterIsDone = true;
        }
    }

    public void EndPlay()
    {
        BallVisible = false;
        batterIsDone = true;
        Enter(Stage.Call);
    }

    public void MoveRunners(float dt)
    {
        var runs = Runners.Step(dt);
        for (var i = 0; i < runs; i++) Board.AddRun();
    }
}
