// The game ../TestInspect.cs opens in lider. Holds the lists and values to show in the inspector.
// Shelf.Ticks changes every frame, and Shelf.Calm changes only once, on the CalmFrame-th frame.
using Lub;

class Crate
{
    public int Hp = 0;
    public string Name = "";
    public Crate? Next = null;
}

static class Shelf
{
    public static List<Crate> Crates = [];
    public static List<int> Many = [];
    public static int Ticks = 0;
    public static int Calm = 0;
}

class Game : IGame
{
    const int CalmFrame = 60;
    int frames = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        frames++;
        Shelf.Ticks = frames;
        if (frames == 1)
        {
            var a = new Crate { Hp = 3, Name = "a" };
            var next = new Crate { Hp = 5, Name = "b" };
            a.Next = next;
            Shelf.Crates.Add(a);
            Shelf.Crates.Add(next);
            Shelf.Crates.Add(new Crate { Hp = 9 });
            for (var i = 0; i < 250; i++)
                Shelf.Many.Add(i * 2);
        }
        if (frames == CalmFrame)
            Shelf.Calm = 1;
    }
}
