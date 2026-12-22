using Lub;

// Someone on the bases. Base is the one he was at last, and Goal the one he runs to. They are the same when he stands.
class Runner
{
    public required Vec3 At;
    public required int Base;
    public required int Goal;
    public float RunPhase = 0;

    public bool Runs() => Base != Goal;

    // Where he goes now, always by way of the base that comes next.
    public Vec3 Next() => Field.Base(Base < Goal ? Base + 1 : Goal);
}

// The runners of the team that bats.
class Runners
{
    public List<Runner> All = [];
    // The one who has just hit the ball, until it is clear how far he gets
    public Runner? Batter = null;
    // The last one who is out or has hit a home run. He stands there until the next batter comes.
    public Runner? Retired = null;

    public void StartFromPlate(bool hit)
    {
        var runner = new Runner { At = Batting.Spot, Base = 0, Goal = 1 };
        All.Add(runner);
        if (hit) Batter = runner;
    }

    // Lets everyone run on, and gives how many came home.
    public int Step(float dt)
    {
        var scored = 0;
        var stride = Motions.RunSpeed * dt;
        // From the end, because those who come home go out of the list
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var runner = All[i];
            if (!runner.Runs()) continue;
            var way = runner.Next() - runner.At;
            var distance = way.Length();
            runner.RunPhase += Motions.RunPhase(Math.Min(distance, stride));
            if (distance > stride)
            {
                runner.At += way / distance * stride;
                continue;
            }
            runner.At = runner.Next();
            runner.Base++;
            if (runner.Base < Field.HomeAgain) continue;
            if (runner == Batter) Retired = runner;
            All.RemoveAt(i);
            scored++;
        }
        return scored;
    }

    public bool AllStand() => All.All(runner => !runner.Runs());

    // Four balls: the batter gets first base. The others have to move only where every base behind them is taken.
    public void Walk()
    {
        var free = 1;
        while (HeadingFor(free) != null) free++;
        for (var number = free - 1; number >= 1; number--)
        {
            if (HeadingFor(number) is { } runner) runner.Goal = number + 1;
        }
        StartFromPlate(false);
    }

    Runner? HeadingFor(int number) => All.FirstOrNull(runner => runner.Goal == number);

    // The batter is out. The others move up by one base when they may, but nobody tries to come home.
    public void BatterOut(bool othersMoveUp)
    {
        if (Batter is not { } runner) return;
        Retired = runner;
        All.Remove(runner);
        Batter = null;
        if (!othersMoveUp) return;
        foreach (var other in All)
        {
            if (other.Goal < 3) other.Goal++;
        }
    }

    // A hit: the batter gets to that base, and everyone else moves on by as many.
    public void Advance(int bases)
    {
        foreach (var runner in All)
            runner.Goal = runner == Batter ? bases : Math.Min(Field.HomeAgain, runner.Base + bases);
    }
}
