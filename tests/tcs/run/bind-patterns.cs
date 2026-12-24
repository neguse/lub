// Which line of a switch takes a value.
namespace BindPatterns;

enum Door { Open, Shut }
enum Wind { North, East, South, West }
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

    // Constants by their names beside values that are written out. To the grammar, names that follow one another are types.
    const int Low = 3;
    const int High = 7;
    const string Hall = "hall";
    const string Attic = "attic";
    const Wind Cold = Wind.East;
    const Wind Wet = Wind.West;
    static int OfNumber(int n) => n switch { 0 or Low or High => 1, _ => 2 };
    static int OfNumberOrNull(int? n) => n switch { 0 or Low or High => 1, null => 2, _ => 3 };
    static int OfByte(byte n) => n switch { 0 or Low or High => 1, _ => 2 };
    static int OfLong(long n) => n switch { 0 or Low or High => 1, _ => 2 };
    static int OfText(string name) => name switch { "cellar" or Hall or Attic => 1, _ => 2 };
    static int OfPair(int n, int m) => (n, m) switch { (0 or Low or High, 1) => 1, (_, 2 or Low or High) => 2, _ => 3 };
    static int OfWind(Wind wind) => wind switch { Wind.North or Cold or Wet => 1, Wind.South => 2 };
    static int OfWindOrNull(Wind? wind)
    {
        switch (wind)
        {
            case null or Wind.North or Cold or Wet: return 1;
            default: return 2;
        }
    }

    static void Main()
    {
        Console.WriteLine($"{NumberOf(Door.Open)} {NumberOf(Door.Shut)} {NumberOf(null)} {Turned(true)} {Turned(null)}");
        Console.WriteLine($"{NameOf(4)} {NameOf("kitchen")} {NameOf(null)}");
        Console.WriteLine($"{Sides("a", 1)} {Sides("a", 2)} {Sides(1, 1)} {Sides(1, 2)} {Sides(1, 3)} {Sides(null, 1)}");
        Console.WriteLine($"{OfNumber(0)} {OfNumber(3)} {OfNumber(7)} {OfNumber(4)}, {OfNumberOrNull(0)} {OfNumberOrNull(3)} {OfNumberOrNull(7)} {OfNumberOrNull(4)} {OfNumberOrNull(null)}");
        Console.WriteLine($"{OfByte(0)} {OfByte(3)} {OfByte(7)} {OfByte(4)}, {OfLong(0)} {OfLong(3)} {OfLong(7)} {OfLong(4)}");
        Console.WriteLine($"{OfText("cellar")} {OfText("hall")} {OfText("attic")} {OfText("shed")}");
        Console.WriteLine($"{OfPair(0, 1)} {OfPair(3, 1)} {OfPair(7, 1)} {OfPair(4, 2)} {OfPair(4, 3)} {OfPair(4, 7)} {OfPair(4, 4)}");
        Console.WriteLine($"{OfWind(Wind.North)} {OfWind(Wind.East)} {OfWind(Wind.South)} {OfWind(Wind.West)}");
        Console.WriteLine($"{OfWindOrNull(Wind.North)} {OfWindOrNull(Wind.East)} {OfWindOrNull(Wind.South)} {OfWindOrNull(Wind.West)} {OfWindOrNull(null)}");
    }
}
