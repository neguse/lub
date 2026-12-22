namespace Flow;

// Loops, switches and the ways out of them.
enum Color { Red, Green, Blue, Black }
record struct Circle(double Radius);
record struct Square(double Side);
record struct Empty();
union Shape(Circle, Square, Empty);
record struct Number(int Value);
record struct Sum(Term Left, Term Right);
record struct Product(Term Left, Term Right);
union Term(Number, Sum, Product);

static class Program
{
    const int Most = int.MaxValue;

    static List<T> Of<T>(List<T> all) => all;

    static void Main()
    {
        Loops();
        Named();
        Switches();
        Changing();
        foreach (var color in Enum.GetValues<Color>()) Console.WriteLine($"{color} {Mixed(color)} {OnlySome(color)} {color < Color.Blue} {color >= Color.Green}");
        foreach (var shape in Of<Shape>([new Circle(2), new Square(3), new Empty()])) Console.WriteLine($"{Area(shape)} {IsRound(shape)} {Corners(shape)}");
        Term term = new Sum(new Number(2), new Product(new Number(3), new Sum(new Number(4), new Number(5))));
        Console.WriteLine($"{Value(term)} {Shown(term)} {Depth(term)}");
        Term deep = new Number(0);
        for (var i = 1; i <= 1000; i++) deep = new Sum(deep, new Number(i));
        Console.WriteLine($"{Value(deep)} {Depth(deep)}");
        Console.WriteLine($"{Fibonacci(20)} {IsEven(1001)} {Collatz(27)}");
        for (var i = -1; i <= 5; i++) Console.WriteLine($"{i} {Word(i)} {Early(i)}");
        foreach (var text in Of<string>(["one", "two", "", "three", "other"])) Console.WriteLine($"<{text}> {OfText(text)}");
        foreach (var number in Of<long>([-1L, 0L, 5000000000L, 7L])) Console.WriteLine($"{number} {OfLong(number)}");
        foreach (var maybe in Of<int?>([null, 0, 3, 9])) Console.WriteLine($"{maybe ?? -1} {OfMaybe(maybe)} {OfAllButNull(maybe)}");
        foreach (var maybe in Of<Shape?>([null, new Circle(1), new Empty()])) Console.WriteLine(OfMaybeShape(maybe));
        foreach (var maybe in Of<Color?>([null, Color.Red, Color.Black])) Console.WriteLine($"{OfMaybeColor(maybe)} {OfAllColors(maybe)}");
        foreach (var yes in Of<bool>([true, false])) Console.WriteLine($"{yes switch { true => "yes", false => "no" }} {(byte)(yes ? 3 : 200) switch { 3 => "three", 200 => "two hundred", _ => "else" }}");
    }

    static void Loops()
    {
        var sum = 0;
        for (var i = 0; i < 10; i++)
        {
            if (i == 3) continue;
            if (i == 8) break;
            sum += i;
        }
        for (var i = 10; i > 0; i -= 3) sum = sum * 2 + i;
        var n = 0;
        while (true)
        {
            n++;
            if (n % 2 == 0) continue;
            if (n > 10) break;
            sum += n;
        }
        while (n > 0) n -= 4;
        while (n < 0 && sum > 0)
        {
            n++;
            sum--;
            if (sum % 7 == 0) break;
        }
        for (var i = 0; i < 0; i++) sum = -1;
        for (var i = 0; false; i++) sum = -1;
        Console.WriteLine($"{sum} {n}");
        List<string> words = [];
        foreach (var x in Of<int>([])) words.Add("never");
        foreach (var x in Of<int>([1, 2, 3]))
        {
            if (x == 2) continue;
            foreach (var y in Of<int>([4, 5]))
            {
                if (y == 5 && x == 3) break;
                words.Add($"{x}{y}");
            }
        }
        Console.WriteLine(words.Join(" "));
        // A fresh variable each time around.
        List<List<int>> made = [];
        for (var i = 0; i < 3; i++)
        {
            List<int> own = [i];
            var twice = i * 2;
            own.Add(twice);
            made.Add(own);
        }
        Console.WriteLine($"{made.Select(own => $"{own[0]},{own[1]}").Join(" ")}");
    }

    static void Named()
    {
        List<string> seen = [];
    outer: for (var i = 0; i < 4; i++)
        {
        inner: foreach (var j in Of<int>([0, 1, 2, 3]))
            {
                var k = 0;
                while (true)
                {
                    k++;
                    if (i == 1) continue outer;
                    if (j == 2) break inner;
                    if (k == j) continue inner;
                    if (i == 3) break outer;
                    if (k > 3) break;
                }
                seen.Add($"{i}{j}{k}");
            }
            seen.Add($"end {i}");
        }
        Console.WriteLine(seen.Join(" "));
    }

    static void Switches()
    {
        List<string> seen = [];
        for (var i = 0; i < 6; i++)
        {
            switch (i)
            {
                case 0: seen.Add("zero"); break;
                case 1 or 2:
                    if (i == 2) break;
                    seen.Add("one");
                    break;
                case 3: continue;
                case Most: seen.Add("most"); break;
                case 4: { seen.Add("four"); break; }
                default: seen.Add("more"); break;
            }
            seen.Add($"{i}");
        }
        foreach (var color in Enum.GetValues<Color>())
            switch (color)
            {
                case Color.Red: seen.Add("r"); break;
                case Color.Green: seen.Add("g"); break;
                case Color.Blue or Color.Black: break;
            }
        Console.WriteLine(seen.Join(" "));
    }

    static void Changing()
    {
        // What a function does to a list has to be seen by the loop that calls it.
        List<int> xs = [1];
        for (var i = 0; i < xs.Count; i++)
            if (xs.Count < 20) Double(xs, xs[i]);
        Console.WriteLine($"{xs.Count} {xs[xs.Count - 1]}");
        while (xs.Count > 3) Drop(xs);
        var ys = xs;
        xs = [7, 8];
        ys.Add(xs[1]);
        Console.WriteLine($"{xs.Count} {ys.Count} {ys[3]}");
        var zs = ys;
        for (var i = 0; i < 3; i++)
        {
            zs.Add(ys.Count);
            ys = i == 1 ? xs : zs;
            ys[0] = i;
        }
        Console.WriteLine($"{zs.Select(z => $"{z}").Join(" ")} | {xs.Select(x => $"{x}").Join(" ")}");
        foreach (var x in xs) xs[1] = xs[1] + x;
        Console.WriteLine($"{xs[0]} {xs[1]}");
        // The loop stays with the list that it began with.
        List<int> walked = [];
        foreach (var z in zs)
        {
            zs = [z];
            walked.Add(z);
        }
        Console.WriteLine($"{walked.Count} {zs.Count} {zs[0]}");
    }

    static void Double(List<int> xs, int x)
    {
        xs.Add(x * 2);
        xs.Add(x * 2 + 1);
    }
    static void Drop(List<int> xs) => xs.RemoveAt(xs.Count - 1);

    static int Mixed(Color color) => color switch
    {
        Color.Red => 1,
        Color.Green or Color.Blue => 2,
        Color.Black => 3,
    };
    static string OnlySome(Color color)
    {
        switch (color)
        {
            case Color.Red: return "red";
            case Color.Black: return "black";
            default: break;
        }
        return "a color";
    }
    static double Area(Shape shape) => shape switch
    {
        Circle circle => circle.Radius * circle.Radius * 3.0,
        Square square => square.Side * square.Side,
        Empty => 0,
    };
    static bool IsRound(Shape shape) => shape is Circle;
    static int Corners(Shape shape)
    {
        if (shape is Square or Empty) return shape is Square square ? (int)square.Side + 1 : 0;
        return shape is not Circle ? -1 : -2;
    }

    static int Value(Term term) => term switch
    {
        Number number => number.Value,
        Sum sum => Value(sum.Left) + Value(sum.Right),
        Product product => Value(product.Left) * Value(product.Right),
    };
    static string Shown(Term term)
    {
        if (term is Sum sum) return $"({Shown(sum.Left)} + {Shown(sum.Right)})";
        if (term is Product product) return $"{Shown(product.Left)} * {Shown(product.Right)}";
        return term is Number number ? $"{number.Value}" : throw new Exception("no such term");
    }
    static int Depth(Term term)
    {
        switch (term)
        {
            case Sum sum: return 1 + Math.Max(Depth(sum.Left), Depth(sum.Right));
            case Product product: return 1 + Math.Max(Depth(product.Left), Depth(product.Right));
            default: return 1;
        }
    }

    static int Fibonacci(int n) => n < 2 ? n : Fibonacci(n - 1) + Fibonacci(n - 2);
    static bool IsEven(int n) => n == 0 || IsOdd(n - 1);
    static bool IsOdd(int n) => n != 0 && IsEven(n - 1);
    static int Collatz(int n)
    {
        var steps = 0;
        for (var at = n; at != 1; at = at % 2 == 0 ? at / 2 : at * 3 + 1) steps++;
        return steps;
    }

    static string Word(int n) => n switch { 0 => "zero", 1 or 3 => "odd", -1 => "less", _ => "other" };
    static string Early(int n)
    {
        if (n < 0) return "below";
        if (n == 0) return "none";
        else if (n < 3)
        {
            if (n == 1) return "one";
        }
        else return "many";
        return "two";
    }
    static int OfText(string text) => text switch { "one" => 1, "two" or "three" => 23, "" => 0, _ => -1 };
    static string OfLong(long number) => number switch { 5000000000L => "many", -1L => "less", 7L or 0L => "few", _ => "?" };
    static string OfMaybe(int? maybe) => maybe switch { null => "none", 3 => "three", { } n => $"some {n}" };
    static string OfMaybeShape(Shape? maybe) => maybe switch { null => "none", Circle circle => $"circle {circle.Radius}", _ => "not round" };
    static string OfMaybeColor(Color? maybe)
    {
        switch (maybe)
        {
            case Color.Red: return "red";
            case null: return "none";
            default: return "a color";
        }
    }
    // All but null is taken in front of the default.
    static string OfAllButNull(int? maybe)
    {
        switch (maybe)
        {
            case 0: return "zero";
            case { } n: return $"some {n}";
            default: return "none";
        }
    }
    static string OfAllColors(Color? maybe) => maybe switch { Color.Red => "red", { } color => $"some {color}", _ => "none" };
}
