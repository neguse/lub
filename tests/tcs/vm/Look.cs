namespace Look;

// What look_test looks at.
enum Color { Red, Green, Blue }
record struct Cell(int X, int Y);
record struct Card(string Name, int Cost);
record struct Asleep();
record struct Hunting(Hero Prey, Cell From);
record struct Sum(Tree Left, Tree Right);
union Tree(int, Sum);
union Mood(Asleep, Hunting, string);
interface INamed
{
    string Name();
}
class Hero : INamed
{
    public required string Title;
    public Cell At = new Cell(3, 4);
    public Color Color = Color.Green;
    public Mood Mood = new Asleep();
    public Hero? Friend = null;
    public List<Card> Cards = [];
    public string Name() => Title;
}

static class World
{
    public static int score = 12;
    public static long far = -5000000000L;
    public static float half = 0.5f;
    public static double third = 1.0 / 3.0;
    public static byte small = 200;
    public static bool on = true;
    public static int? maybe = 7;
    public static int? nothing = null;
    public static string text = "a \"quoted\"\nline";
    public static string longText = "0123456789012345678901234567890123456789 and more";
    public static Hero hero = new Hero { Title = "Ann" };
    public static INamed? named = null;
    public static List<Hero> heroes = [];
    public static Tree tree = new Sum(1, new Sum(2, 3));
}

static class Boxes
{
    static Dictionary<string, Hero> byName = [];
    static Dictionary<Cell, int> byCell = [(new Cell(1, 2), 12), (new Cell(3, 4), 34)];
    static HashSet<Color> colors = [Color.Blue, Color.Red];
    static Queue<int> waiting = [];
    static Grid<byte> grid = Grid<byte>.Make(3, 2, 9);

    static void Main()
    {
        World.named = World.hero;
        World.heroes = [World.hero, new Hero { Title = "Bob", Mood = "tired" }];
        foreach (var hero in World.heroes) byName[hero.Title] = hero;
        byName["gone"] = World.hero;
        byName["Cat"] = new Hero { Title = "Cat", Friend = World.hero };
        byName.Remove("gone");
        World.hero.Friend = byName["Cat"];
        World.hero.Mood = new Hunting(byName["Bob"], new Cell(7, 8));
        World.hero.Cards.Add(new Card("sword", 3));
        for (var i = 0; i < 4; i++) waiting.Enqueue(i * 10);
        _ = waiting.Dequeue();
        grid[2, 1] = 5;
        Console.WriteLine($"{World.score} {World.text} {World.hero.Color} {World.maybe ?? -1} {byCell[new Cell(3, 4)]}");
    }
}
