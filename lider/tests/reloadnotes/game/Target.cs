// The file TestReloadNotes edits in a window (goes into the game build).
class ReloadNotesTarget
{
    public int Hp = 40;
    public static int Best = 7;
    public int Size = 3;
    public Mood Mood = Mood.Angry;
    public Hat Hat = new Hat { };

    public int Twice()
    {
        return Hp * 2 + Best + (int)Size;
    }
}

enum Mood { Calm, Angry }

class Hat { public int Size = 1; }

static class Rules { public static bool IsOver = false; }
