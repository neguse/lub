// Flaps for a player who does not: when the bird is about to fall below the middle of the next gap.
class Pilot
{
    // Seconds after the last flap of the player
    const float Idle = 3;
    // How far below the middle of the gap the bird may fall
    const float Below = 0.3f;

    float sinceManual = Idle;

    // While it is, it also starts the rounds
    public bool InCharge() => sinceManual >= Idle;

    // Whether the bird flaps in this frame. `next` is the pipe that comes next.
    public bool Flap(bool manual, float dt, Bird bird, Pipe? next)
    {
        if (manual)
        {
            sinceManual = 0;
            return true;
        }
        sinceManual += dt;
        if (!InCharge()) return false;
        var middle = next is { } pipe ? pipe.GapY : 0;
        return bird.VelocityY <= 0 && bird.Y < middle - Below;
    }
}
