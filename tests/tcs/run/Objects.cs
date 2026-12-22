namespace Objects;

// Classes, what they hold from the start, interfaces, lambdas and what they keep.
interface IShape
{
    double Area();
    IShape Grown(double by);
    void Mark(List<string> marks, string sign);
    string Name(int times, bool isLoud);
}
interface INamed
{
    string Name(int times, bool isLoud);
}
interface IAlone
{
    int Only();
}
interface IVisitor<T>
{
    T Visit(Tree tree);
}
class Alone : IAlone
{
    public int Only() => 42;
}
class Circle : IShape, INamed
{
    public required double Radius;
    public int Marks = 0;
    public double Area() => Radius * Radius * 3.0;
    public IShape Grown(double by) => new Circle { Radius = Radius * by, Marks = Marks };
    public void Mark(List<string> marks, string sign)
    {
        Marks++;
        marks.Add($"{sign}{Marks}");
    }
    public string Name(int times, bool isLoud) => isLoud ? $"CIRCLE {times}" : $"circle {times}";
}
class Square : INamed, IShape
{
    public required double Side;
    public double Area() => Side * Side;
    public IShape Grown(double by)
    {
        Side *= by;
        return this;
    }
    public void Mark(List<string> marks, string sign) => marks.Add(sign);
    public string Name(int times, bool isLoud) => $"square {times} {isLoud}";
}
class Fixed : IShape
{
    public double Area() => 1;
    public IShape Grown(double by) => this;
    public void Mark(List<string> marks, string sign)
    {
    }
    public string Name(int times, bool isLoud) => "fixed";
}
class Tree
{
    public required int Value;
    public Tree? Left = null;
    public Tree? Right = null;
    public T Accept<T>(IVisitor<T> visitor) => visitor.Visit(this);
}
class Summed : IVisitor<int>
{
    public int Visit(Tree tree) => tree.Value + (tree.Left is { } left ? left.Accept<int>(this) : 0) + (tree.Right is { } right ? right.Accept<int>(this) : 0);
}
class Written : IVisitor<string>
{
    public string Visit(Tree tree)
    {
        var left = tree.Left is { } l ? l.Accept<string>(this) : "";
        var right = tree.Right is { } r ? r.Accept<string>(this) : "";
        return $"({left}{tree.Value}{right})";
    }
}
record struct Offset(float X, float Y);
class Full
{
    public bool IsOn = true;
    public byte Small = 200;
    public int Number = 1 + 2 * 3;
    public long Wide = 1L << 33;
    public float Part = 1f / 3f;
    public double Exact = 1.0 / 3.0;
    public string Text = "text";
    public Offset At = new Offset(1, 2);
    public Offset? Maybe = new Offset(3, 4);
    public Offset? Never = null;
    public Circle Round = new Circle { Radius = 2 };
    public Circle? Other = null;
    public IShape Shape = new Square { Side = 3 };
    public List<int> Numbers = [1, 2, 3];
    public Dictionary<string, int> Named = [("a", 1)];
    public Grid<byte> Cells = Grid<byte>.Make(2, 2, 9);
}
class Nothing
{
}
class Counter
{
    int count = 0;
    public int Next()
    {
        count++;
        return count;
    }
}

static class Program
{
    static readonly Offset up = new Offset(0, 1);
    static readonly List<Offset> around = [up, new Offset(1, 0), new Offset(0, -1)];
    const int Lives = 3;
    const string Title = "title";
    const float Third = 1f / 3f;
    static int created = Lives * 2;
    static List<IShape> shapes = [new Circle { Radius = 1 }, new Fixed { }];

    static void Main()
    {
        Shapes();
        Trees();
        Fields();
        Funcs();
        Same();
        Console.WriteLine($"{up} {around.Count} {around[2]} {Lives} {Title} {Third} {created} {shapes.Count}");
        IAlone alone = new Alone { };
        Console.WriteLine($"{alone.Only()}");
        var counter = new Counter { };
        Console.WriteLine($"{counter.Next()} {counter.Next()} {counter.Next() + counter.Next() * 10}");
    }

    static void Shapes()
    {
        List<string> marks = [];
        shapes.Add(new Square { Side = 2 });
        for (var i = 0; i < shapes.Count; i++)
        {
            var shape = shapes[i];
            shape.Mark(marks, "m");
            var grown = shape.Grown(1.5);
            grown.Mark(marks, "g");
            Console.WriteLine($"{shape.Area()} {grown.Area()} {shape.Name(i, true)} {grown.Name(i, false)} {shape == grown}");
        }
        Console.WriteLine(marks.Join(" "));
        List<INamed> named = [new Square { Side = 1 }, new Circle { Radius = 1 }];
        Console.WriteLine($"{named.Select(one => one.Name(2, one == named[0])).Join(" ")} {shapes.Sum(shape => shape.Area())}");
    }

    static void Trees()
    {
        var tree = new Tree { Value = 1, Left = new Tree { Value = 2, Right = new Tree { Value = 3 } }, Right = new Tree { Value = 4 } };
        Console.WriteLine($"{tree.Accept<int>(new Summed { })} {tree.Accept<string>(new Written { })}");
        tree.Left = tree.Right;
        Console.WriteLine($"{tree.Accept<int>(new Summed { })} {tree.Accept<string>(new Written { })}");
        Tree? chain = null;
        for (var i = 0; i < 5000; i++) chain = new Tree { Value = i, Left = chain };
        if (chain is { } whole) Console.WriteLine($"{whole.Accept<int>(new Summed { })}");
    }

    static void Fields()
    {
        var a = new Full { };
        var b = new Full { Number = 9, Never = up, Text = "other", Shape = a.Round, Numbers = a.Numbers };
        b.Round.Radius++;
        b.Numbers.Add(4);
        b.Small += 100;
        b.Maybe = null;
        b.Cells[1, 1] = b.Small;
        foreach (var x in Of(a, b))
        {
            Console.WriteLine($"{x.IsOn} {x.Small} {x.Number} {x.Wide} {x.Part} {x.Exact} {x.Text} {x.At} {x.Maybe != null} {x.Never == null} {x.Round.Radius}");
            Console.WriteLine($"{x.Other == null} {x.Shape.Area()} {x.Numbers.Count} {x.Named["a"]} {x.Cells[1, 1]} {x.Cells[0, 1]}");
        }
        _ = new Nothing { };
        Console.WriteLine($"{new Nothing { } == new Nothing { }}");
    }
    static List<Full> Of(Full a, Full b) => [a, b];

    static void Funcs()
    {
        var number = 3;
        var text = "t";
        var circle = new Circle { Radius = 2 };
        var at = new Offset(5, 6);
        Offset? maybe = at;
        Console.WriteLine($"{Twice(x => x * number + (int)at.X, 4)} {Doubled(x => $"{x}{text}", 4)}");
        Console.WriteLine(Asked(() => $"{number} {text} {circle.Radius} {at} {maybe is { } there && there == at}"));
        circle.Radius = 7;
        number++;
        Console.WriteLine(Asked(() => $"{number} {circle.Radius}"));
        // One in the other, and handed on.
        Console.WriteLine($"{Twice(x => Twice(y => x * 10 + y + number, 1), 2)} {Passed(x => x + number, 5)}");
        for (var i = 0; i < 3; i++) Console.WriteLine(Asked(() => $"{i} {Asked(() => $"{i * number}")}"));
        Console.WriteLine($"{Folded([1, 2, 3, 4], 0.5, (sum, x) => sum * 2 + x)} {Folded(["a", "b"], number, (sum, x) => sum * 10 + x.Utf8().Count)}");
        Console.WriteLine($"{Chosen(true, () => 1L, () => 1L / (number - 4))} {Four((a, b, c, d) => a + b * c - d)}");
        Console.WriteLine($"{Optional(null)} {Optional(3)}");
        var folded = new Folder { By = 3 };
        Console.WriteLine($"{folded.All([1, 2, 3])}");
        Console.WriteLine($"{Down(5, n => n * number)}");
    }

    static int Twice(Func<int, int> f, int x) => f(f(x));
    static string Doubled(Func<int, string> f, int x) => $"{f(x)}{f(x)}";
    static string Asked(Func<string> f) => f();
    static int Passed(Func<int, int> f, int x) => Twice(f, x) + Twice(y => f(y) * 2, x);
    static double Folded<T>(List<T> xs, double from, Func<double, T, double> f)
    {
        var sum = from;
        foreach (var x in xs) sum = f(sum, x);
        return sum;
    }
    static long Chosen(bool first, Func<long> a, Func<long> b) => first ? a() : b();
    static int Four(Func<int, int, int, int, int> f) => f(1, 2, 3, 4);
    static string Optional(int? by) => Asked(() => by is { } n ? $"{n}" : "none");
    static int Down(int n, Func<int, int> f) => n == 0 ? 0 : f(n) + Down(n - 1, m => f(m) + n);

    static void Same()
    {
        var a = new Circle { Radius = 1 };
        var b = new Circle { Radius = 1 };
        IShape shape = a;
        INamed named = a;
        Circle? maybe = a;
        Console.WriteLine($"{a == b} {a == a} {shape == a} {maybe == a} {maybe != b} {named.Name(0, false)}");
        List<Circle> circles = [a, b, a];
        Console.WriteLine($"{circles.Contains(b)} {circles.Count(circle => circle == a)}");
        Dictionary<Circle, string> names = [(a, "a"), (b, "b")];
        a.Radius = 100;
        Console.WriteLine($"{names[a]} {names[b]}");
        HashSet<IShape> set = [a, b, a];
        Console.WriteLine($"{set.Count} {set.Contains(shape)}");
    }
}
class Folder
{
    public required int By;
    int calls = 0;
    int One(int x)
    {
        calls++;
        return x * By;
    }
    // The second lambda keeps the folder, and reads it only where nothing leads to.
    public string All(List<int> xs) => $"{xs.Sum(x => One(x))} {calls} {xs.Sum(x => true ? x : By)} {AllAsLongAs(xs, xs.Count)}";
    static int AllAsLongAs(List<int> xs, int count) => xs.Sum(x => count == count ? x : 0);
    // Nobody calls it, and yet others call a Func that is like its lambda.
    public int Uncalled(List<int> xs) => xs.Sum(x => x + By) + xs.Sum(x => x * 2);
}
