// Runs 40 times.
namespace Stops;

// Every bug that stops a program, one in each run. The state stays as it was at that moment, and the next run goes on with it.
enum Kind { One, Two }
record struct Point(int X, int Y);
interface IDoing
{
    int Do(List<int> xs);
}
class Reader : IDoing
{
    public required int At;
    public int Do(List<int> xs) => xs[At];
}

static class Program
{
    static int run = 0;
    static int zero = 0;
    static int less = -1;
    static List<int> kept = [1, 2, 3];
    static List<string> steps = [];
    static Dictionary<string, int> map = [("a", 1)];

    static void Main()
    {
        run++;
        steps.Add($"{run}");
        Console.WriteLine($"{run}: {kept.Count} {steps.Count} {map.Count}");
        var least = int.MinValue + zero;
        var leastLong = long.MinValue + zero;
        List<int> none = [];
        switch (run)
        {
            case 1: Console.WriteLine($"{kept[3]}"); break;
            case 2: Console.WriteLine($"{kept[less]}"); break;
            case 3: kept[kept.Count] = 5; break;
            case 4: kept[int.MinValue + zero] = 5; break;
            case 5: kept.Insert(4, 5); break;
            case 6: kept.Insert(less, 5); break;
            case 7: kept.RemoveAt(3); break;
            case 8: none.RemoveAt(0); break;
            case 9: Console.WriteLine($"{run / zero}"); break;
            case 10: Console.WriteLine($"{run % zero}"); break;
            case 11: Console.WriteLine($"{5000000000L / zero}"); break;
            case 12: Console.WriteLine($"{5000000000L % zero}"); break;
            case 13: Console.WriteLine($"{least / less}"); break;
            case 14: Console.WriteLine($"{least % less}"); break;
            case 15: Console.WriteLine($"{leastLong / less}"); break;
            case 16: Console.WriteLine($"{leastLong % less}"); break;
            case 17: throw new Exception($"thrown in {run}");
            case 18:
                foreach (var x in kept) kept.Add(x);
                break;
            case 19:
                foreach (var x in kept)
                    if (x == 1) kept.RemoveAt(kept.Count - 1);
                break;
            case 20:
                foreach (var x in kept) Add(x);
                break;
            case 21: Console.WriteLine($"{map["b"]}"); break;
            case 22: Console.WriteLine($"{kept.Where(x => x / zero > 1).Count}"); break;
            case 23: Console.WriteLine($"{kept.Sum(x => kept[x * 100])}"); break;
            case 24: Console.WriteLine($"{Through(new Reader { At = 50 })}"); break;
            case 25: _ = Deep(6); break;
            case 26: Console.WriteLine($"{(run > 0 ? throw new Exception("in an expression") : 1)}"); break;
            case 27: Console.WriteLine($"{Of(Kind.Two)}"); break;
            case 28:
                kept[0] = 77;
                map["c"] = kept[0] / (kept[0] - 77);
                break;
            case 29: Console.WriteLine($"{none.FirstOrNull(x => x > 0) ?? throw new Exception("nothing there")}"); break;
            case 30: kept[1] += kept[90]; break;
            case 31: kept[90] = Say("before"); break;
            case 32:
                Queue<int> queue = [];
                Console.WriteLine($"{queue.Dequeue()}");
                break;
            case 33: Console.WriteLine($"{Grid<int>.Make(2, 2, 0)[2, 0]}"); break;
            case 34: Console.WriteLine($"{(byte)(least % less)}"); break;
            case 35: kept[0] /= zero; break;
            case 36: throw new Exception("100% \"quoted\" 日本語");
            case 37:
                while (true) Add(kept[kept.Count - 1000]);
            default: Console.WriteLine("nothing is wrong"); break;
        }
        steps.Add("done");
    }

    static void Add(int x) => kept.Add(x);
    static int Say(string text)
    {
        Console.WriteLine(text);
        return 1;
    }
    static int Through(IDoing doing) => doing.Do(kept);
    static int Deep(int depth)
    {
        if (depth == 0) return kept[-depth - 1];
        var below = Deep(depth - 1);
        Console.WriteLine("never");
        return below;
    }
    static string Of(Kind kind) => kind switch
    {
        Kind.One => "one",
        Kind.Two => throw new Exception("two"),
    };
}
