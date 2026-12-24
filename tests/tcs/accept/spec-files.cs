// Chapters 4 and 17: a file with a namespace, the names in it and where the program starts.
using TinySystem;

namespace Caves;

enum Kind { Bat, Slime }

record struct Cell(int X, int Y);

class Enemy
{
    public required Kind Kind;
    public Cell Cell = new Cell(0, 0);
    int hp = 3;

    // Kind and Cell name the field and the type
    public bool IsBat() => Kind == Kind.Bat;

    public void Hurt(int hp)
    {
        this.hp -= hp;
        if (this.hp < 0) Cell = Cave.Home;
    }

    public bool IsAlive() => hp > 0;
}

static class Cave
{
    public static readonly Cell Home = new Cell(1, 1);
    static int visits = 0;

    public static Enemy Make(Kind kind) => new Enemy { Kind = kind };

    public static int Visit()
    {
        visits++;
        return visits;
    }
}

class Program
{
    static void Main()
    {
        var bat = Cave.Make(Kind.Bat);
        bat.Hurt(2);
        {
            var name = "first";
            Console.WriteLine($"{name} {bat.IsAlive()}");
        }
        {
            var name = "second";
            Console.WriteLine($"{name} {bat.IsBat()} {Cave.Visit()}");
        }
    }
}
