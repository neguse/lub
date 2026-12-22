// The app that ../game/Game.cs opens. It keeps what App.JustLoaded says in its last frame.
using Lub;

class Child : IGame
{
    bool isFirst = false;

    static int Pace() => 1;

    public void Init() { }

    public void Frame(float dt)
    {
        isFirst = App.JustLoaded() && Pace() > 0;
    }
}
