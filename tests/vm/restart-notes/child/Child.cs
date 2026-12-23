// The app that ../game/Game.cs opens and edits.
using Lub;

class Crate
{
    public int Weight = 1;/* more */
}

class Child : IGame
{
    static bool isAsked = false;
    int size = 3;
    Crate crate = new Crate { /* more */ };

    public void Init() { }

    public void Frame(float dt)
    {
        if (isAsked) App.Restart(App.Self);
    }
}
