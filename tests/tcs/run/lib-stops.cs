// Runs 34 times.
namespace LibStops;

// Every wrong use of the library, one in each run. What the library held stays as it was.
static class Program
{
    static int run = 0;
    static int less = -1;
    static Dictionary<int, string> map = [(1, "one")];
    static Queue<int> queue = [];
    static HashSet<int> set = [];
    static List<string> steps = [];

    static void Main()
    {
        run++;
        steps.Add($"{run}");
        Console.WriteLine($"{run}: {steps.Count} {map.Count} {queue.Count} {set.Count}");
        var text = "a\u3042b";
        var grid = Grid<int>.Make(3, 2, 7);
        List<int> none = [];
        List<int> large = [int.MaxValue, 1, less];
        switch (run)
        {
            case 1: Console.WriteLine(map[2]); break;
            case 2: map[2] = $"{map[3]}"; break;
            case 3: Console.WriteLine($"{queue.Dequeue()}"); break;
            case 4: Console.WriteLine($"{queue.Peek()}"); break;
            case 5: Console.WriteLine($"{grid[3, 0]}"); break;
            case 6: grid[0, less] = 1; break;
            case 7: grid = Grid<int>.Make(less, 2, 0); break;
            case 8: none = Lists.Repeat(0, less); break;
            case 9: Console.WriteLine($"{Math.Abs(int.MinValue)}"); break;
            case 10: Console.WriteLine($"{Math.Abs(long.MinValue)}"); break;
            case 11: Console.WriteLine($"{Math.Sign(0f / 0f)}"); break;
            case 12: Console.WriteLine($"{Math.Sign(0.0 / 0.0)}"); break;
            case 13: Console.WriteLine($"{Math.Clamp(1, 3, 2)}"); break;
            case 14: Console.WriteLine($"{Math.Clamp(1f, 3f, 2f)}"); break;
            case 15: Console.WriteLine($"{text.ByteAt(5)}"); break;
            case 16: Console.WriteLine($"{text.ByteAt(less)}"); break;
            case 17: Console.WriteLine($"{text.CodeAt(2)}"); break;
            case 18: Console.WriteLine($"{text.CodeAt(5)}"); break;
            case 19: Console.WriteLine($"{text.NextAt(5)}"); break;
            case 20: Console.WriteLine($"{text.PreviousAt(0)}"); break;
            case 21: Console.WriteLine($"{text.PreviousAt(2)}"); break;
            case 22: Console.WriteLine(text.Slice(0, 2)); break;
            case 23: Console.WriteLine(text.Slice(1, less)); break;
            case 24: Console.WriteLine(text.Slice(4, int.MaxValue)); break;
            case 25: Console.WriteLine(text.Slice(6)); break;
            case 26: Console.WriteLine($"{text.IndexOrNull("b", 6) ?? 0}"); break;
            case 27: Console.WriteLine(Texts.CharOf(0xD800)); break;
            case 28: Console.WriteLine(Texts.CharOf(0x110000)); break;
            case 29: Console.WriteLine($"{new Random { Seed = 1 }.Next(less)}"); break;
            case 30: Console.WriteLine($"{new Random { Seed = 1 }.Pick(none)}"); break;
            case 31: Console.WriteLine($"{large.Sum(x => x)}"); break;
            case 32: Console.WriteLine($"{large.Sum(x => less - x)}"); break;
            case 33: Console.WriteLine($"{large.Sum(x => x == 1 ? 1L : long.MaxValue)}"); break;
            case 34: Console.WriteLine($"{large.Sum(x => x == 1 ? less : long.MinValue)}"); break;
            default: break;
        }
        Console.WriteLine("went on");
    }
}
