// The game ../TestReloadNotes.cs opens in lider. Holds one instance of Target.cs.
using Lub;

class Game : IGame
{
    public ReloadNotesTarget Target = new ReloadNotesTarget { };
    public int Twice = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Twice = Target.Twice();
        if (Rules.IsOver)
            App.Restart(App.Self);
    }
}
