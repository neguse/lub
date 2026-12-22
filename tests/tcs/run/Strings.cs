namespace Strings;

// Text: what a constant holds, how pieces are put together, how numbers are shown.
enum Kind { First, SecondOne }
record struct Point(int X, float Y);
record struct Line(Point From, Point To, Kind Kind, string Name, bool IsOn);
record struct Lone();

static class Program
{
    static readonly List<string> hard =
    [
        "", " ", "plain", "a\"b", "a\\b", "a\nb", "a\tb", "a\0b", "a\r", "??=", "??/", "%s %d", "é", "日本語", "👍", "\u0001\u001f\u007f", "a1\u00031", "{x}", "'",
    ];

    static void Main()
    {
        foreach (var text in hard) Console.WriteLine($"{text.Utf8().Select(b => $"{b}").Join(" ")} | {text.Chars().Count} | {text.Trim().Utf8().Count}");
        Console.WriteLine("日本語 👍 \\ \" ?? /* */ // %n");
        Console.WriteLine($"{{}} {1}{2}{{{3}}} {"in"} {"a" == "b"}");
        Console.WriteLine($"");
        Pieces("x", 3);
        Equal();
        Shown();
        Formats();
        var text2 = "";
        for (var i = 0; i < 200; i++) text2 = $"{text2}{i % 10}";
        Console.WriteLine($"{text2.Utf8().Count} {text2.EndsWith("789")}");
        Console.WriteLine($"{"a,b,,c".SplitBy(",").Count} {"key=value".Cut("=") is { } cut} {"x".Replace("x", "yy")} {"abc".Contains("bc")} {("12".ToIntOrNull() ?? -1) + ("no".ToIntOrNull() ?? -1)}");
        if ("key=value=more".Cut("=") is { } both) Console.WriteLine($"{both.Before} {both.After}");
        Console.WriteLine($"{"5000000000".ToLongOrNull() ?? 0L} {"1.5".ToFloatOrNull() ?? 0f} {"1e-5".ToDoubleOrNull() ?? 0.0} {"x".ToDoubleOrNull() == null}");
        Console.WriteLine("""
            raw "text"
              with \n lines
            """);
    }

    static void Pieces(string a, int n)
    {
        var b = $"{a}";
        var c = $"{a}{a}";
        var d = $"{b}{c}{n}{b}";
        Console.WriteLine($"{b} {c} {d} {b == a} {c == $"{a}x"} {$"{$"{n}"}"}");
    }

    static void Equal()
    {
        var made = $"{"ab"}{"c"}";
        List<string> all = ["abc", made, "ab", "abd", "", "abcd"];
        Console.WriteLine(all.Select(a => all.Select(b => a == b ? "=" : a != b ? "." : "?").Join("")).Join(" "));
        Console.WriteLine($"{(all[0] == made ? "same" : "other")} {all.IndexOrNull(a => a == "abd") ?? -1}");
        string? none = null;
        string? some = made;
        Console.WriteLine($"{none == null} {some == made} {some == "x"} {none == some} {none ?? "none"}");
    }

    static void Shown()
    {
        var line = new Line(new Point(-1, 0.5f), new Point(int.MinValue, -0f), Kind.SecondOne, "n", true);
        Console.WriteLine($"{line} {new Lone()} {Kind.First} {line.From} {line == line with { IsOn = line.IsOn }} {line == line with { Name = "m" }}");
        Console.WriteLine($"{new Point(1, float.NaN) == new Point(1, float.NaN)} {new Point(1, 0f) == new Point(1, -0f)}");
        Console.WriteLine($"{1e15} {1e16} {123456789012345680.0} {1e-4} {1e-5} {0.1f} {1e10f} {16777216f} {1.0} {100.0} {-0.0} {5e-324} {1.7976931348623157e308}");
        Console.WriteLine($"{'a' + 1} {(byte)'z'} {true} {(byte)7} {-5L}");
    }

    static void Formats()
    {
        foreach (var x in Of(0, 1.005, 2.5, -0.04, 1234567.891, 1e20, 0.5, 1.5, -2.5, 99.995))
            Console.WriteLine($"{x:F0} {x:F1} {x:F2} {x:F5} {(float)x:F2}");
        foreach (var n in Whole(0, 7, -7, 1234567, int.MaxValue, int.MinValue)) Console.WriteLine($"{n:D1} {n:D3} {n:D10} {n:X1} {n:X2} {n:X8} {(long)n:D12} {(long)n:X4}");
    }
    static List<double> Of(double a, double b, double c, double d, double e, double f, double g, double h, double i, double j) => [a, b, c, d, e, f, g, h, i, j];
    static List<int> Whole(int a, int b, int c, int d, int e, int f) => [a, b, c, d, e, f];
}
