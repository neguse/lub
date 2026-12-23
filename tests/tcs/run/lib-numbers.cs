// Math, and numbers to text and back.
namespace LibNumbers;

static class Program
{
    static void Main()
    {
        Whole();
        Real();
        Written();
        Read();
        BackAgain();
    }

    static void Whole()
    {
        Console.WriteLine($"abs {Math.Abs(-3)} {Math.Abs(3L)} {Math.Abs(-2.5f)} {Math.Abs(-0.0)}");
        Console.WriteLine($"sign {Math.Sign(-3)} {Math.Sign(0)} {Math.Sign(7L)} {Math.Sign(-0.5f)} {Math.Sign(-0.0)}");
        Console.WriteLine($"min {Math.Min(3, -4)} {Math.Min(3L, 4)} {Math.Min(0f, -0f)} {Math.Min(1.0, 0.0 / 0.0)}");
        Console.WriteLine($"max {Math.Max(3, -4)} {Math.Max(3L, 4)} {Math.Max(-0f, 0f)} {Math.Max(0.0 / 0.0, 1.0)}");
        Console.WriteLine($"clamp {Math.Clamp(5, 0, 3)} {Math.Clamp(-5L, 0, 3)} {Math.Clamp(0.5f, 0f, 1f)} {Math.Clamp(9.0, 0.0, 1.0)}");
        Console.WriteLine($"clamp on one side {Math.Clamp(1f, float.NaN, 3f)} {Math.Clamp(5.0, double.NaN, 3.0)} {Math.Clamp(-5f, 0f, float.NaN)} {Math.Clamp(9f, 0f, float.NaN)} {Math.Clamp(float.NaN, 0f, 1f)}");
        var most = int.MaxValue;
        var least = long.MinValue;
        Console.WriteLine($"wraps {most + 1} {most * 2 + 2} {least - 1}");
    }

    static void Real()
    {
        Console.WriteLine($"floor {Math.Floor(-0.5f)} {Math.Floor(1.5)} ceiling {Math.Ceiling(-0.5f)} {Math.Ceiling(1.5)}");
        Console.WriteLine($"round {Math.Round(0.5f)} {Math.Round(1.5f)} {Math.Round(2.5)} {Math.Round(-2.5)} {Math.Round(2.51)}");
        Console.WriteLine($"sqrt {Math.Sqrt(2f)} {Math.Sqrt(2.0)} {Math.Sqrt(-1f)}");
        Console.WriteLine($"sin {Math.Sin(0f)} {Math.Sin(Math.PI / 2)} cos {Math.Cos(0f)} tan {Math.Tan(0f)} atan2 {Math.Atan2(1f, 0f)} {Math.Atan2(0f, -1f)}");
        Console.WriteLine($"pow {Math.Pow(2f, 10f)} {Math.Pow(9f, 0.5f)} {Math.Pow(-2f, 3f)} exp {Math.Exp(0f)} log {Math.Log(1f)} {Math.Log(0f)}");
        Console.WriteLine($"bits {Bits.OfFloat(1f):X8} {Bits.OfDouble(-2.0):X16} {Bits.ToFloat(0x40490FDB)} {Bits.ToDouble(0x3FF8000000000000L)} {Bits.OfFloat(0f / 0f):X1}");
    }

    static void Written()
    {
        Console.WriteLine($"{0.1f} {0.1} {0.1f + 0.2f} {0.1 + 0.2} {1f / 3} {1.0 / 3} {(double)0.1f}");
        Console.WriteLine($"{100000000f} {1000000000f} {1000000000000000.0} {10000000000000000.0} {100000000000000000.0} {0.0001f} {0.00001f} {-0f} {1.5e-10}");
        Console.WriteLine($"{1f / 0f} {-1.0 / 0.0} {0f / 0f} {float.MaxValue} {double.MaxValue}");
        var x = 2.5;
        var n = 42;
        Console.WriteLine($"{x:F0} {x:F1} {x:F3} {-x:F0} {0.125:F2} {0.375f:F2} {-0.001:F2} {1e10:F1} {1f / 3:F9} {1e22:F0}");
        Console.WriteLine($"{n:D4} {-n:D4} {n:D1} {n:X1} {n:X4} {-1:X1} {-1L:X2} {255:X1}");
        Console.WriteLine($"{true} {false} {'a' + 1} {(byte)200}");
    }

    static string Int(string text) => text.ToIntOrNull() is { } n ? $"{n}" : "none";
    static string Long(string text) => text.ToLongOrNull() is { } n ? $"{n}" : "none";
    static string Float(string text) => text.ToFloatOrNull() is { } x ? $"{x}" : "none";
    static string Double(string text) => text.ToDoubleOrNull() is { } x ? $"{x}" : "none";

    static void Read()
    {
        List<string> wholes = ["12", "-12", "+12", "007", "", "-", " 1", "1 ", "1.0", "2147483647", "2147483648", "-2147483648", "-2147483649", "0x1"];
        Console.WriteLine(wholes.Select(text => Int(text)).Join(" "));
        Console.WriteLine($"{Long("9223372036854775807")} {Long("9223372036854775808")} {Long("-9223372036854775808")} {Long("-9223372036854775809")}");
        List<string> reals = ["1.5", "-.5", "5.", ".", "1e3", "1E-3", "1e", "1e400", "-1e400", "1e-400", "NaN", "nan", "Infinity", "-Infinity", "+Infinity", " 1", "1,5"];
        Console.WriteLine(reals.Select(text => Double(text)).Join(" "));
        Console.WriteLine($"{Float("0.1")} {Float("16777217")} {Float("16777217.0000001")} {Float("3.4028235e38")} {Float("3.4028236e38")} {Float("1e39")} {Float("1e-46")}");
    }

    // The shortest text of a number reads back as the number.
    static void BackAgain()
    {
        var random = new Random { Seed = 11 };
        var wrong = 0;
        for (var i = 0; i < 20000; i++)
        {
            var bits = random.NextBits();
            var x = Bits.ToFloat((int)bits);
            if (Bits.OfFloat($"{x}".ToFloatOrNull() ?? 0f) != Bits.OfFloat(x)) wrong++;
            var y = Bits.ToDouble(bits);
            if (Bits.OfDouble($"{y}".ToDoubleOrNull() ?? 0.0) != Bits.OfDouble(y)) wrong++;
            if ($"{bits}".ToLongOrNull() != bits) wrong++;
        }
        Console.WriteLine($"back again wrong {wrong}");
    }
}
