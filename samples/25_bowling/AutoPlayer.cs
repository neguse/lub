using Lub;

// Bowls by itself while nobody presses anything, and hands over at the first press.
class AutoPlayer
{
    public bool Playing = false;
    int idleTicks = 0;
    // The throw it is after
    Throw goal = new Throw(0, 0, 0, 0);
    // The seed is always the same, so a run without a player is the same every time
    Random random = new Random { Seed = 0x25B0713 };

    // Someone has pressed. Gives true when that ended the automatic play: such a press does nothing else.
    public bool TakeOver()
    {
        var ended = Playing;
        Playing = false;
        idleTicks = 0;
        return ended;
    }

    // Called in every tick in which the player could press and does not.
    public void Wait()
    {
        idleTicks++;
        if (idleTicks <= 240) return;
        Playing = true;
        idleTicks = 0;
        ChooseThrow();
    }

    // The ball runs out to one side and comes back into the pocket, 7.5 cm beside the 1 pin.
    public void ChooseThrow()
    {
        var side = random.NextSingle() < 0.5f ? 1f : -1f;
        var x = side * (0.12f + random.NextSingle() * 0.06f);
        var hook = side * (18 + random.NextSingle() * 4);
        var power = 0.82f + random.NextSingle() * 0.08f;
        var straight = new Throw(x, 0, hook, power);
        // How far the hook carries the ball to the side: 40 cm at 8.9 m/s, and more when it is slower
        var drift = 0.40f + (8.9f - straight.Speed()) * 0.3f;
        var angle = (side * (0.075f + drift) - x) / 18.3f;
        var error = side * (random.NextSingle() * 0.006f - 0.003f);
        goal = straight with { Angle = angle + error };
    }

    // Whether it presses now, when what swings in this stage is near enough to the goal.
    public bool Presses(Stage stage, Throw aim) => Playing && stage switch
    {
        Stage.Aim => Math.Abs(aim.X - goal.X) < 0.02f,
        Stage.Angle => Math.Abs(aim.Angle - goal.Angle) < 0.006f,
        Stage.Hook => Math.Abs(aim.Hook - goal.Hook) < 2.5f,
        Stage.Power => Math.Abs(aim.Power - goal.Power) < 0.04f,
        Stage.Roll or Stage.Settle or Stage.Score or Stage.End => false,
    };
}
