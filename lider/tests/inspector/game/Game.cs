// The game ../TestInspector.cs opens in lider. Holds a class to show in the inspector, with a method that runs and a method that does not.
// Only the second Crate runs Hit every frame.
// Removes the first Crate on the RemoveFrame-th frame, and stops running Tick from the StopFrame-th frame.
using Lub;

class Crate
{
    public int Hp = 0;
    public string Name = "";

    public void Hit()
    {
        Hp = Hp - 1;
    }
}

static class Busy
{
    public static int Count = 0;
    public static bool Stop = false;
    public static List<Crate> Crates = [];

    public static void Tick()
    {
        Count = Count + 1;
    }

    public static void Never()
    {
        Count = 0;
    }
}

class Game : IGame
{
    const int RemoveFrame = 80;
    const int StopFrame = 140;
    int frames = 0;

    public void Init()
    {
        Busy.Crates.Add(new Crate { Hp = 3, Name = "a" });
        Busy.Crates.Add(new Crate { Hp = 5, Name = "b" });
    }

    public void Frame(float dt)
    {
        frames++;
        if (frames == RemoveFrame)
            Busy.Crates.RemoveAt(0);
        if (frames == StopFrame)
            Busy.Stop = true;
        if (!Busy.Stop)
            Busy.Tick();
        if (Busy.Crates.Count > 1)
            Busy.Crates[1].Hit();
    }
}
