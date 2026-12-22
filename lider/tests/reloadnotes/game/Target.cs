// The file TestReloadNotes edits in a window (goes into the game build).
class ReloadNotesTarget
{
    public int Hp = 40;
    public static int Best = 7;
    public int Size = 3;
    public Mood Mood = Mood.Calm;

    public int Twice()
    {
        return Hp * 2 + Best + (int)Size;
    }

    public void Cheer()
    {
        Mood = Mood.Glad;
    }
}

enum Mood { Calm, Glad }
