// The app that ../game/Game.cs opens and edits. It ends with its second frame, and its exit code tells which code ran.
using Lub;

class Crate
{
    public int Weight = 1;/* more */
}

class Child : IGame
{
    Crate crate = new Crate { /* more */ };
    int frames = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        frames += 1;
        if (frames == 1) App.Quit(1);
    }
}
