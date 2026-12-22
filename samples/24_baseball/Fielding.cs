using Lub;

enum Position { Pitcher, Catcher, FirstBase, SecondBase, ThirdBase, Shortstop, LeftField, CenterField, RightField }

// Someone of the team that does not bat.
class Fielder
{
    public required Position Position;
    // Where he waits for the ball
    public required Vec3 Home;
    public Vec3 At = Vec3.Zero;
    // Where he looked when he moved last
    public float Yaw = 0;
    public Motion Motion = Motion.Idle;
    // From 0 to 1, for a motion that is done once
    public float MotionTime = 0;
    public float RunPhase = 0;
    // How he stood when he caught the ball that he has
    public Pose? CatchPose = null;

    public void GoHomeAtOnce()
    {
        At = Home;
        Yaw = 0;
        RunPhase = 0;
        CatchPose = null;
        Start(Motion.Idle);
    }

    public void Start(Motion motion)
    {
        Motion = motion;
        MotionTime = 0;
    }

    // Runs towards the goal, and gives true when he is there.
    public bool RunTo(Vec3 goal, float speed, float dt)
    {
        var way = goal - At;
        var distance = way.Length();
        if (distance < 0.15f)
        {
            if (Motion == Motion.Run) Motion = Motion.Ready;
            return true;
        }
        var stride = Math.Min(distance, speed * dt);
        At += way / distance * stride;
        Yaw = way.Yaw();
        Motion = Motion.Run;
        RunPhase += Motions.RunPhase(stride);
        return false;
    }

    public void WalkHome(float dt)
    {
        _ = RunTo(Home, Motions.RunSpeed * 0.8f, dt);
    }
}

// The team in the field: who has the ball, and what each of them looks like.
class Fielders
{
    public List<Fielder> All = [
        new Fielder { Position = Position.Pitcher, Home = new Vec3(0, 0, Field.MoundZ) },
        new Fielder { Position = Position.Catcher, Home = new Vec3(0, 0, -2.4f) },
        new Fielder { Position = Position.FirstBase, Home = new Vec3(21, 0, 18.5f) },
        new Fielder { Position = Position.SecondBase, Home = new Vec3(11, 0, 31) },
        new Fielder { Position = Position.ThirdBase, Home = new Vec3(-21, 0, 18.5f) },
        new Fielder { Position = Position.Shortstop, Home = new Vec3(-11, 0, 31) },
        new Fielder { Position = Position.LeftField, Home = new Vec3(-27, 0, 56) },
        new Fielder { Position = Position.CenterField, Home = new Vec3(0, 0, 63) },
        new Fielder { Position = Position.RightField, Home = new Vec3(27, 0, 56) },
    ];
    // Who has the ball
    public Fielder? Holder = null;
    // Who ran for the last ball that was hit, and who came to first base for it
    public Fielder? Chaser = null;
    public Fielder? Cover = null;

    public Fielder At(Position position) =>
        All.FirstOrNull(fielder => fielder.Position == position) ?? throw new Exception($"no {position}");

    public void GoHomeAtOnce()
    {
        foreach (var fielder in All) fielder.GoHomeAtOnce();
        Holder = null;
    }

    // Sends the nearest one after a ball that comes down there. The pitcher and the catcher stay, they would get all of them.
    public void Chase(Vec3 landing)
    {
        var chaser = All.Where(fielder => fielder.Position > Position.Catcher).MinByOrNull(fielder => fielder.At.DistanceSq(landing));
        Chaser = chaser;
        Cover = At(chaser == At(Position.FirstBase) ? Position.Pitcher : Position.FirstBase);
    }
}
