using Lub;

// Plays by itself when it is switched on and nobody plays, one bear after the other.
class Demo
{
    public bool On = false;
    // Whether the demo has the crane now. A play that it began goes on when it is switched off.
    public bool Playing = false;
    int idleTicks = 0;
    int nextBear = 0;
    float goalX = 0;
    float goalZ = 0;

    const int TicksUntilPlay = 240;

    // idle says that nobody plays: then the demo starts at once.
    public void Toggle(bool idle)
    {
        On = !On;
        if (On && idle) idleTicks = TicksUntilPlay;
    }

    public void EndPlay()
    {
        Playing = false;
        idleTicks = 0;
    }

    // Called in every tick in which nobody plays. Gives true when the demo takes the crane.
    public bool Wait(WorldRef3d world, Bears bears)
    {
        idleTicks++;
        if (!On || idleTicks <= TicksUntilPlay) return false;
        idleTicks = 0;
        Playing = Aim(world, bears);
        return Playing;
    }

    // Takes the next bear that is in the field as the goal.
    bool Aim(WorldRef3d world, Bears bears)
    {
        for (var i = 0; i < bears.All.Count; i++)
        {
            var bear = bears.All[nextBear];
            nextBear = (nextBear + 1) % bears.All.Count;
            if (world.StateOf(bear.Key) is not { } state) continue;
            // The middle of the torso, also of a bear that lies
            var middle = state.Position + state.Rotation * new Vec3(0, 0.10f, 0);
            goalX = Math.Clamp(middle.X, Crane.MinX, Crane.HomeX);
            goalZ = Math.Clamp(middle.Z, Crane.MinZ, Crane.HomeZ);
            return true;
        }
        return false;
    }

    // Whether it holds the button down.
    public bool Holds(Stage stage, Crane crane) =>
        stage == Stage.MoveRight && crane.X > goalX + 0.005f || stage == Stage.MoveBack && crane.Z > goalZ + 0.005f;
}
