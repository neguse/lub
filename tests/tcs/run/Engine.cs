// Runs 20 times.
// Every kind of value goes to an engine in C and comes back, and the engine calls what it is given.
using Lub;

namespace EngineCalls;

class Holder
{
    public required int Held;
    public int Add(int more)
    {
        Held += more;
        return Held;
    }
}

static class Program
{
    static int run = 0;
    static readonly Options kept = new Options { };
    static readonly List<Named> keptNames = [new Named("first", new Point(0, 0, false), Side.Left)];

    static string Tell(Shape shape) => shape switch
    {
        Ring ring => $"ring {ring.Radius}",
        Named named => $"{named}",
        int number => $"number {number}",
        string text => $"text {text}",
        List<int> numbers => $"{numbers.Select(n => $"{n}").Join("+")}",
    };

    static string TellNamed(Named? named) => named is { } one ? $"{one}" : "no named";
    static string TellPoint(Point? point) => point is { } one ? $"{one}" : "no point";
    static string TellNumber(int? number) => number is { } one ? $"{one}" : "no number";

    static void Values()
    {
        Engine.Reset();
        Console.WriteLine($"{Engine.Not(true)} {Engine.Not(false)} {Engine.NextByte(255)} {Engine.NextInt(-5)} {Engine.NextLong(4294967295L)}");
        Console.WriteLine($"{Engine.HalfFloat(0.1f)} {Engine.HalfDouble(0.1)} {Engine.Twice("né")} {Engine.Twice("")} {Engine.Other(Side.Up)} {Engine.Other(Side.Right)}");
        var point = new Point(250, 0.5, true);
        Console.WriteLine($"{Engine.Moved(point, 7)} {point}");
        Console.WriteLine($"{TellNamed(Engine.NamedOrNull("a", null))} {TellNamed(Engine.NamedOrNull("b", point))} {TellNamed(Engine.NamedOrNull("", point))}");
        Console.WriteLine($"{Engine.TextOrNull("some") ?? "no text"} {Engine.TextOrNull(null) ?? "no text"} {TellNumber(Engine.NumberOrNull(4))} {TellNumber(Engine.NumberOrNull(null))}");
    }

    static void Shapes()
    {
        List<int> none = [];
        List<Shape> all = [new Ring(3), new Named("n", new Point(1, 2, false), Side.Left), 7, "seven", none];
        foreach (var one in all) Console.WriteLine($"{Tell(one)} -> {Tell(Engine.Turned(one))} -> {Tell(TurnedTwice(one))}");
    }

    // A large value goes on to the engine as it was handed to the function.
    static Shape TurnedTwice(Shape shape) => Engine.Turned(Engine.Turned(shape));

    static void Lists()
    {
        foreach (var one in Engine.Many(3, "x")) Console.WriteLine($"{one}");
        List<int> numbers = [1, 2, 3];
        Engine.PutSum(numbers);
        Engine.PutSum(numbers);
        Console.WriteLine($"{Engine.Sum(numbers)} {Engine.Sum([])} {numbers.Count} {Engine.Many(0, "x").Count}");
    }

    static void Objects()
    {
        // What the engine puts into an object that has been there for long is still there after everything else has gone.
        Console.WriteLine($"{kept.Title} {kept.Points.Count} {Tell(kept.Shape)} {keptNames[0].Name}");
        kept.Points.Add(new Point(1, run, false));
        var same = Engine.Grown(kept);
        Console.WriteLine($"{same == kept} {kept.Width} {kept.Title} {TellPoint(kept.At)} {kept.Points.Count} {Tell(kept.Shape)}");
        if (kept.Next is { } next) Console.WriteLine($"next {next.Title} {next.Width} {next.Next == null}");
        Console.WriteLine($"{Engine.NewOrNull(false) == null}");
        if (Engine.NewOrNull(true) is { } made) Console.WriteLine($"{made.Title} {made.Width} {made.Points.Count} {TellPoint(made.At)} {Tell(made.Shape)}");
        Engine.PutNamed(keptNames, $"run {run}");
        Console.WriteLine($"{keptNames[0]}");
        var canvas = new Canvas { Id = 4 };
        canvas.Draw("one", Side.Right);
        canvas.Draw("two", Side.Left);
        Console.WriteLine($"{canvas.Lines()} {canvas.Id}");
    }

    static void Funcs()
    {
        var holder = new Holder { Held = 1 };
        var by = run + 2;
        Console.WriteLine($"{Engine.Apply(n => n * by, 3)} {Engine.Apply(n => n + 1, 0)} {Engine.Apply(n => holder.Add(n), 4)} {holder.Held}");
        Console.WriteLine(Engine.Told((named, more) => $"{named.Name} {named.At.Y} {more ?? "nothing"} {by}", null));
        Console.WriteLine(Engine.Told((named, more) => $"{named} {more ?? "nothing"}", $"more {run}"));
        List<Point> made = [new Point(0, 0, false), new Point(1, 1, false)];
        Engine.Run(null, made);
        Engine.Run(() => new Point(9, by, true), made);
        // In another order: what is written first runs first, and a function stays an argument.
        Engine.Run(into: Counted(made), make: () => new Point(8, by, false));
        Engine.Run(into: Counted(made), make: null);
        RunOn(into: made, make: () => new Point(6, by, false));
        Console.WriteLine($"{Engine.Apply(times: Counted(made).Count, one: n => n + by)}");
        Console.WriteLine($"{made.Select(p => $"{p}").Join(" ")}");
        // The engine calls the program, which calls the engine.
        Console.WriteLine($"{Engine.Apply(n => Engine.Apply(m => m + n, 2), 3)}");
    }

    static List<Point> Counted(List<Point> all)
    {
        Console.WriteLine($"{all.Count}");
        return all;
    }
    static void RunOn(Func<Point> make, List<Point> into) => Engine.Run(into: Counted(into), make: make);
    static int Fail(int n) => n > 20 ? throw new Exception($"{n} is too many") : n + 5;

    static void Main()
    {
        run++;
        Console.WriteLine($"run {run} of {Engine.Runs()}");
        switch (run % 5)
        {
            case 1: Values(); break;
            case 2: Shapes(); break;
            case 3:
                Lists();
                Objects();
                break;
            case 4: Funcs(); break;
            default:
                if (run == 5) Console.WriteLine($"{Engine.Broken("the engine is not well")}");
                if (run == 10) Console.WriteLine($"{Engine.Apply(n => Fail(n), 9)}");
                if (run == 15) Console.WriteLine($"{Engine.Apply(n => Engine.Broken($"at {n}"), 2)}");
                Console.WriteLine("no bug");
                break;
        }
    }
}
