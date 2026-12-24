namespace Cave;

// A game that keeps something of every type, to be edited while it runs (reload.sh).
enum Kind { Slime, Bat, Ghost, Troll }
enum Way { North, East, South, West }

record struct Cell(int X, int Y);
record struct Item(string Name, int Count = 1, Kind? From = null);
record struct Idle();
record struct Hunt(Actor Prey, Cell Last);
record struct Hurt(float Left, Item? Lost);
union Mood(Idle, Hunt, Hurt);
record struct Leaf(int Value);
record struct Branch(Tree Left, Tree Right);
union Tree(Leaf, Branch, string);
union Key(Cell, Kind, string);
// Nothing below names all of its cases, so one more or one less is an edit that goes through.
union Mark(int, byte, Cell, double);
record struct Slot(Mark Mark, int Number);

interface INamed { string Name(); }
interface ISized { string Name(); int Size(int times); }

class Actor : INamed, ISized
{
    public required string Title;
    public Kind Kind = Kind.Slime;
    public Cell At = new Cell(0, 0);
    public Way? Going = null;
    public Mood Mood = new Idle();
    public Actor? Friend = null;
    public List<Item> Items = [];
    public Dictionary<Kind, int> Beaten = [];
    public string Name() => $"{Title} the {Kind}";
    public int Size(int times) => Items.Count * times;
}

class Door : INamed
{
    public required Cell At;
    public bool IsOpen = false;
    public Key Needs = "none";
    public string Name() => IsOpen ? "an open door" : "a door";
}

class Room
{
    public Grid<Cell> Floor = Grid<Cell>.Make(3, 2, new Cell(1, 1));
    public List<List<int>> Rows = [[1, 2], []];
    public Queue<Mood> Coming = [];
    public List<Way> Path = [];
    public HashSet<Key> Seen = [];
    public List<INamed> Things = [];
    public List<Slot> Slots = [];
    public Dictionary<Mark, int> ByMark = [];
}

static class Game
{
    const int Most = 6;
    static readonly Cell Start = new Cell(2, 3);
    static readonly List<string> Titles = ["Ann", "Bob", "Cid"];
    static readonly Item Coin = new Item("coin");
    static Actor? hero = null;
    static List<Actor> actors = [];
    static Dictionary<string, Actor> byTitle = [];
    static Dictionary<Cell, Item> onFloor = [];
    static Dictionary<Actor, long> score = [];
    static HashSet<Kind> kinds = [];
    static Room room = new Room { };
    static Room? next = null;
    static Tree tree = new Leaf(1);
    static Tree? spare = null;
    static Key key = Kind.Bat;
    static Mark mark = 0;
    static Mark? lastMark = null;
    static ISized? largest = null;
    static Cell camera = Start;
    static int left = Most;
    static int frame = 0;
    static double time = 0.5;
    static float gravity = 9.8f;
    static byte light = 200;
    static long seed = 12345L;
    static bool isOver = false;
    static string word = "begin";

    static void Main()
    {
        if (frame == 0) Fill();
        frame++;
        left -= frame % 2;
        time += 0.25;
        word = $"frame {frame}";
        camera = camera with { X = camera.X + 1 };
        foreach (var actor in actors) Turn(actor);
        tree = new Branch(tree, new Branch(word, new Leaf(frame)));
        if (frame % 3 == 0) tree = "cut";
        room.Coming.Enqueue(frame % 2 == 0 ? new Idle() : new Hurt(1.5f, new Item("rope")));
        if (room.Coming.Count > 4) _ = room.Coming.Dequeue();
        room.Path.Add(Way.West);
        lastMark = mark;
        mark = (frame % 3) switch { 0 => new Cell(frame, 1), 1 => (byte)frame, _ => frame };
        room.Slots.Add(new Slot(mark, frame));
        room.ByMark[mark] = frame;
        Say();
    }

    static void Fill()
    {
        foreach (var title in Titles)
        {
            var actor = new Actor { Title = title, At = Start, Kind = Kind.Bat };
            actor.Items.Add(new Item("potion", actors.Count, Kind.Troll));
            actor.Items.Add(new Item($"key of {title}"));
            actor.Friend = actors.Count > 0 ? actors[actors.Count - 1] : null;
            actors.Add(actor);
            byTitle[title] = actor;
            score[actor] = 100L * actors.Count;
            room.Things.Add(actor);
        }
        var first = actors[0];
        first.Friend = actors[2];
        first.Kind = Kind.Ghost;
        hero = first;
        largest = first;
        room.Things.Add(new Door { At = new Cell(4, 4) });
        room.Things.Add(new Door { At = new Cell(5, 4), IsOpen = true, Needs = Kind.Troll });
        room.Seen = [new Cell(1, 2), Kind.Slime, Kind.Ghost, "exit"];
        next = room;
        for (var i = 0; i < 9; i++) onFloor[new Cell(i, i % 2)] = Coin with { Count = i };
        onFloor.Remove(new Cell(3, 1));
        kinds = [Kind.Slime, Kind.Troll, Kind.Ghost];
        spare = new Branch(new Leaf(5), "twig");
    }

    static void Turn(Actor actor)
    {
        actor.At = new Cell(actor.At.X + 1, actor.At.Y);
        actor.Going = frame % 2 == 0 ? Way.South : null;
        actor.Beaten[actor.Kind] = frame;
        actor.Beaten[Kind.Slime] = frame * 2;
        actor.Mood = actor.Mood switch
        {
            Idle => hero is { } prey ? new Hunt(prey, actor.At) : new Idle(),
            Hunt hunt => new Hurt(hunt.Last.X, actor.Items.Count > 0 ? actor.Items[0] : null),
            Hurt hurt => hurt.Left > 5f ? new Idle() : new Hurt(hurt.Left + 1f, null),
        };
    }

    static string Marked(Mark mark) => mark is int x ? $"{x}" : mark is byte y ? $"byte {y}" : mark is Cell z ? $"{z}" : "another";

    static void Say()
    {
        Console.WriteLine($"{Marked(mark)} {(lastMark is { } last ? Marked(last) : "none")} {room.Slots.Select(slot => $"{Marked(slot.Mark)} {slot.Number}").Join(", ")} {room.ByMark.Count}");
        foreach (var thing in room.Things) Console.WriteLine(thing.Name());
        Console.WriteLine($"{frame} {left} {camera} {(largest is { } most ? most.Size(2) : -1)} {onFloor.Count} {kinds.Contains(Kind.Troll)} {isOver} {light} {seed} {gravity} {Coin.Name}");
    }
}
