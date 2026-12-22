// The arithmetic of each kind of number, at compile time and while running, and what one kind becomes in another.
namespace BindNumbers;

static class Program
{
    const int Big = int.MaxValue;
    const long Long = 1L << 40;
    const byte Small = 200;
    const float F = 1f / 3;
    const double D = 1.0 / 3;
    static byte B(int n) => (byte)n;
    static int I(int n) => n;
    static float Fl(float f) => f;
    static double Do(double f) => f;
    static long Lo(long f) => f;
    static void Main()
    {
        byte b = 250; b += 10; Console.WriteLine($"{b}");
        b -= 20; Console.WriteLine($"{b}"); b++; b--; b--; Console.WriteLine($"{b}");
        b *= 3; Console.WriteLine($"{b}"); b /= 7; Console.WriteLine($"{b}"); b <<= 5; Console.WriteLine($"{b}"); b >>= 1; Console.WriteLine($"{b}");
        b |= 1; b &= 0x7F; b ^= 0xFF; Console.WriteLine($"{b}");
        byte c = 255; var s = c + c; Console.WriteLine($"{s} {-c} {~c} {c << 4} {c >> 1} {(byte)(c + 1)}");
        Console.WriteLine($"{Big} {unchecked1()} {I(Big) + 1} {I(int.MinValue) - 1} {I(Big) * 2} {-I(int.MinValue)}");
        Console.WriteLine($"{Lo(long.MaxValue) + 1} {Long} {Long * I(3)} {1 + Lo(2)} {I(3) / 2} {I(-3) / 2} {I(-3) % 2} {I(3) % -2} {Do(-3.5) % 2} {Fl(5.5f) % 2}");
        Console.WriteLine($"{(int)Fl(2.9f)} {(int)Fl(-2.9f)} {(int)Fl(1e20f)} {(int)Fl(-1e20f)} {(int)Do(double.NaN)} {(byte)Fl(300f)} {(byte)Fl(-5f)} {(long)Do(1e30)} {(byte)I(511)} {(byte)Lo(-1L)} {(int)Lo(1L << 33)}");
        Console.WriteLine($"{F} {D} {(float)D} {(double)F} {1e10f} {1e-7} {0.1f + 0.2f} {0.1 + 0.2} {Fl(0.1f) + 0.2} {1.0 / 0} {-1f / 0} {0.0 / 0}");
        Console.WriteLine($"{I(1) << 33} {I(-8) >> 1} {I(-8) >>> 1} {Lo(1) << 65} {Lo(-8) >>> 1} {1L << 35} {I(1) << -1}");
        Console.WriteLine($"{Do(double.NaN) == Do(double.NaN)} {Do(double.NaN) != Do(1)} {Do(double.NaN) < 1} {!(Do(double.NaN) >= 1)} {Fl(0f) == -Fl(0f)}");
        Console.WriteLine($"{'a' + 1} {'a' < I(98)} {(byte)'a'} {(float)'a'} {Small + 100} {Small}");
        float mixed = 3; double wide = Fl(0.1f); long up = I(5); Console.WriteLine($"{mixed} {wide} {up} {I(7) / 2f} {I(7) / 2 * 1.0} {16777217} {(float)I(16777217)}");
        int n = 7; n /= 2; n <<= 3; n %= 5; n = -n; n = 5 - -n; Console.WriteLine($"{n}");
        float f = 1; f += 2; f *= I(3); f /= 2; f -= 1; f++; Console.WriteLine($"{f}");
        double d = 1; d += Fl(0.1f); d -= 1L; d++; Console.WriteLine($"{d}");
        long l = 1; l += I(3); l <<= I(40); l |= 1; Console.WriteLine($"{l}");
        Console.WriteLine($"{int.MinValue} {long.MinValue} {-2147483648} {-9223372036854775808L} {0xFF} {0x7FFFFFFF} {1_000_000}");
        Console.WriteLine($"{5 / 2} {-5 / 2} {-5 % 3} {5.0 / 2} {7 >> 1} {-7 >> 1} {-7 >>> 28} {6 & 3 | 8 ^ 1} {~5}");
        Console.WriteLine($"{(int)3.99} {(int)-3.99f} {(byte)255.9} {(long)1e18} {(float)0.1} {(double)0.1f} {(float)1e300} {(int)'z'}");
        Console.WriteLine($"{float.MaxValue} {float.MinValue} {double.MaxValue} {float.NaN} {double.PositiveInfinity} {byte.MaxValue} {long.MaxValue}");
        Console.WriteLine($"{I(255):X2} {I(-1):X8} {I(5):D4} {Fl(3.14159f):F2} {Do(2.5):F0} {Do(1234.5678):F1} {b:X2} {l:X4}");
        Console.WriteLine($"{F:F3} {Big:X2} {Small:D5}");
    }
    static int unchecked1() => I(Big) + I(Big);
}
