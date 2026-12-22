// Which line of a switch takes a value.
namespace BindPatterns;

enum Door { Open, Shut }
union Room(int, string);

static class Program
{
    // All that has a name has a line, so the last one is there for null alone.
    static int NumberOf(Door? door) => door switch { Door.Open => 1, Door.Shut => 2, _ => 3 };
    static int Turned(bool? isOn) => isOn switch { false or true => 1, var none => none == null ? 2 : 3 };

    static string NameOf(Room? room)
    {
        switch (room)
        {
            case string name: return name;
            case int number: return $"{number}";
            default: return "none";
        }
    }

    // Each side of each `or` takes something that is left, though not each pair of them does.
    static int Sides(Room? room, int n) => (room, n) switch { (string, 1) => 1, (int or string, 1 or 2) => 2, _ => 3 };

    static void Main()
    {
        Console.WriteLine($"{NumberOf(Door.Open)} {NumberOf(Door.Shut)} {NumberOf(null)} {Turned(true)} {Turned(null)}");
        Console.WriteLine($"{NameOf(4)} {NameOf("kitchen")} {NameOf(null)}");
        Console.WriteLine($"{Sides("a", 1)} {Sides("a", 2)} {Sides(1, 1)} {Sides(1, 2)} {Sides(1, 3)} {Sides(null, 1)}");
    }
}
