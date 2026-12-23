// Runs 53 times.
namespace LibStops;

class Hero { public required int Level; }

// Every wrong use of the library, one in each run. What the library held stays as it was.
static class Program
{
    static int run = 0;
    static int less = -1;
    static Dictionary<int, string> map = [(1, "one")];
    static Queue<int> queue = [];
    static HashSet<int> set = [];
    static List<string> steps = [];
    static List<int> numbers = [];
    static List<Hero> heroes = [];

    // What the lambdas do to the list that they are asked about.
    static bool Shrunk(bool answer)
    {
        if (numbers.Count > 1) numbers.RemoveAt(0);
        if (heroes.Count > 1) heroes.RemoveAt(0);
        return answer;
    }
    static int Grown(int n)
    {
        numbers.Add(n);
        heroes.Add(new Hero { Level = n });
        return n;
    }

    static void Main()
    {
        run++;
        steps.Add($"{run}");
        Console.WriteLine($"{run}: {steps.Count} {map.Count} {queue.Count} {set.Count}");
        var text = "a\u3042b";
        var grid = Grid<int>.Make(3, 2, 7);
        List<int> none = [];
        List<int> large = [int.MaxValue, 1, less];
        numbers = [3, 1, 2];
        heroes = [new Hero { Level = 3 }, new Hero { Level = 1 }, new Hero { Level = 2 }];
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
            case 35: none = numbers.Where(n => Shrunk(true)); break;
            case 36: none = numbers.Select(n => Grown(n)); break;
            case 37: _ = numbers.Any(n => Shrunk(false)); break;
            case 38: _ = numbers.All(n => Shrunk(true)); break;
            case 39: _ = numbers.Count(n => Shrunk(true)); break;
            case 40: _ = numbers.IndexOrNull(n => Shrunk(false)); break;
            case 41: _ = numbers.FirstOrNull(n => Shrunk(false)); break;
            case 42: _ = heroes.FirstOrNull(hero => Shrunk(false)); break;
            case 43: _ = numbers.MinByOrNull(n => Grown(n)); break;
            case 44: _ = numbers.MaxByOrNull(n => Shrunk(true)); break;
            case 45: _ = heroes.MinByOrNull(hero => Shrunk(true)); break;
            case 46: _ = heroes.MaxByOrNull(hero => Grown(hero.Level)); break;
            case 47: none = numbers.OrderBy(n => Grown(n)); break;
            case 48: none = numbers.OrderByDescending(n => Shrunk(true)); break;
            case 49: _ = numbers.Sum(n => Grown(n)); break;
            case 50: _ = numbers.Sum(n => Grown(n) + 0L); break;
            case 51: _ = numbers.Sum(n => Grown(n) + 0f); break;
            case 52: _ = numbers.Sum(n => Grown(n) + 0.0); break;
            // Behind the last item it is still a step.
            case 53:
                numbers = [1];
                _ = numbers.MinByOrNull(n => Grown(n));
                break;
            default: break;
        }
        Console.WriteLine("went on");
    }
}
