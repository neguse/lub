namespace World;

// A game with about 1 MB of state, to be edited while it runs. steps/Steps.cs has the edits.
enum Mode { Idle, Walk, Fight }
record struct Vec(float X, float Y);
record struct Item(string Name, int Count);
record struct Resting(float Left);
record struct Chasing(Vec To, bool Fast);
union Doing(Resting, Chasing);

class Actor
{
    public required string Name;
    public required Vec At;
    public Mode Mode = Mode.Idle;
    public Doing Doing = new Resting(1f);
    public int Health = 100;
    public bool Alive = true;
    public List<Item> Items = [];
    public Actor? Enemy = null;
}

static class Program
{
    static List<Actor> actors = [];
    static Dictionary<string, Actor> byName = [];
    static List<string> words = ["one", "two"];
    static int frame = 0;

    static void Main()
    {
        if (frame == 0) Fill();
        frame++;
        for (var i = 0; i < actors.Count; i++) Move(actors[i], i);
    }

    static void Fill()
    {
        for (var i = 0; i < 3300; i++)
        {
            var actor = new Actor { Name = $"actor {i}", At = new Vec(i, -i) };
            for (var k = 0; k < i % 4; k++) actor.Items.Add(new Item(words[k % words.Count], k));
            actors.Add(actor);
            byName[actor.Name] = actor;
        }
    }

    static void Move(Actor actor, int number)
    {
        actor.At = new Vec(actor.At.X + 1f, actor.At.Y);
        actor.Mode = number % 3 == 0 ? Mode.Walk : Mode.Fight;
        actor.Enemy = actors[(number * 7 + frame) % actors.Count];
        if (number % 2 == 0) actor.Doing = new Chasing(actor.At, number % 4 == 0);
    }
}
