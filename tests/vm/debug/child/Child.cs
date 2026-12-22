// The app that ../game/Game.cs looks at. It names the lines below by their numbers.
using Lub;

record struct Pos(float X, float Y);

class Player
{
    public int Hp = 3;
    public Pos At = new Pos(0, 0);
    public List<int> Items = [];
}

static class Score
{
    public static int Best = 0;
}

class Child : IGame
{
    int score = 0;
    Player player = new Player { };
    Dictionary<string, int> counts = [];

    public void Init()
    {
        player.Items.Add(7);
        counts["a"] = 1;
    }

    public void Frame(float dt)
    {
        score = score + 1;
        var doubled = score * 2;
        player.At = player.At with { X = doubled };
        player.Hp = doubled;
        if (score > 1000)
            score = 0;
    }
}
