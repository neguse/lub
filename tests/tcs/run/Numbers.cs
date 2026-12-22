namespace Numbers;

// Every operator on numbers, with the values where machines, compilers and languages part ways. The values come out of lists, so that no
// compiler can work them out beforehand; the last part asks the same of constants.
static class Program
{
    static readonly List<int> ints =
    [
        0, 1, -1, 2, -2, 7, -7, 31, 32, 33, 63, 64, 255, 256, 65535, 65536, 46340, 46341, 1234567, -1234567, 1073741824, -1073741824,
        int.MaxValue, int.MaxValue - 1, int.MinValue, int.MinValue + 1,
    ];
    static readonly List<long> longs =
    [
        0L, 1L, -1L, 2L, -2L, 7L, -7L, 63L, 64L, 255L, 256L, 4294967295L, 4294967296L, 3037000499L, 3037000500L, 2147483647L, -2147483648L,
        2147483648L, 9007199254740993L, -9007199254740993L, 1234567890123456789L, long.MaxValue, long.MaxValue - 1L, long.MinValue, long.MinValue + 1L,
    ];
    static readonly List<float> floats =
    [
        0f, -0f, 1f, -1f, 0.1f, -0.1f, 0.5f, 1.5f, 2.5f, -2.5f, 1e-45f, 1.1754944e-38f, 3.4028235e38f, -3.4028235e38f, 16777216f, 16777218f,
        255f, 255.5f, 256f, 300f, -0.9f, 2147483500f, 2147483648f, -2147483648f, -2147483900f, 9.2233715e18f, 9.223372e18f, -9.223372e18f, 1e20f,
        float.PositiveInfinity, float.NegativeInfinity, float.NaN,
    ];
    static readonly List<double> doubles =
    [
        0.0, -0.0, 1.0, -1.0, 0.1, 0.2, 0.30000000000000004, 0.5, 1.5, 2.5, -2.5, 5e-324, 2.2250738585072014e-308, 1.7976931348623157e308,
        9007199254740992.0, 9007199254740994.0, 255.0, 255.99, 256.0, -0.99, 2147483647.0, 2147483647.5, 2147483648.0, -2147483648.0,
        -2147483648.5, -2147483649.0, 9223372036854774784.0, 9223372036854775807.0, -9223372036854775808.0, 1e300, 16777217.0, 3.4028235677973366e38,
        double.PositiveInfinity, double.NegativeInfinity, double.NaN,
    ];
    static readonly List<byte> bytes = [0, 1, 2, 7, 127, 128, 254, 255];
    static readonly List<int> amounts = [0, 1, 7, 8, 31, 32, 33, 63, 64, 65, -1, -31, -32, -33, -64];

    static void Main()
    {
        Ints();
        Longs();
        Floats();
        Doubles();
        Bytes();
        Conversions();
        Mixed();
        Constants();
        Assignments();
    }

    static string Row(List<int> xs) => xs.Select(x => $"{x}").Join(" ");
    static string RowOfLongs(List<long> xs) => xs.Select(x => $"{x}").Join(" ");
    static string RowOfFloats(List<float> xs) => xs.Select(x => $"{x}").Join(" ");
    static string RowOfDoubles(List<double> xs) => xs.Select(x => $"{x}").Join(" ");
    static string Bit(bool x) => x ? "1" : "0";

    static void Ints()
    {
        foreach (var a in ints)
        {
            Console.WriteLine($"int {a}");
            Console.WriteLine($"+ {Row(ints.Select(b => a + b))}");
            Console.WriteLine($"- {Row(ints.Select(b => a - b))}");
            Console.WriteLine($"* {Row(ints.Select(b => a * b))}");
            Console.WriteLine($"/ {Row(ints.Where(b => b != 0 && !(b == -1 && a == int.MinValue)).Select(b => a / b))}");
            Console.WriteLine($"% {Row(ints.Where(b => b != 0 && !(b == -1 && a == int.MinValue)).Select(b => a % b))}");
            Console.WriteLine($"& {Row(ints.Select(b => a & b))}");
            Console.WriteLine($"| {Row(ints.Select(b => a | b))}");
            Console.WriteLine($"^ {Row(ints.Select(b => a ^ b))}");
            Console.WriteLine($"<< {Row(amounts.Select(b => a << b))}");
            Console.WriteLine($">> {Row(amounts.Select(b => a >> b))}");
            Console.WriteLine($">>> {Row(amounts.Select(b => a >>> b))}");
            Console.WriteLine($"- ~ {-a} {~a}");
            Console.WriteLine($"? {ints.Select(b => $"{Bit(a < b)}{Bit(a <= b)}{Bit(a > b)}{Bit(a >= b)}{Bit(a == b)}{Bit(a != b)}").Join(" ")}");
        }
    }

    static void Longs()
    {
        foreach (var a in longs)
        {
            Console.WriteLine($"long {a}");
            Console.WriteLine($"+ {RowOfLongs(longs.Select(b => a + b))}");
            Console.WriteLine($"- {RowOfLongs(longs.Select(b => a - b))}");
            Console.WriteLine($"* {RowOfLongs(longs.Select(b => a * b))}");
            Console.WriteLine($"/ {RowOfLongs(longs.Where(b => b != 0L && !(b == -1L && a == long.MinValue)).Select(b => a / b))}");
            Console.WriteLine($"% {RowOfLongs(longs.Where(b => b != 0L && !(b == -1L && a == long.MinValue)).Select(b => a % b))}");
            Console.WriteLine($"& {RowOfLongs(longs.Select(b => a & b))}");
            Console.WriteLine($"| {RowOfLongs(longs.Select(b => a | b))}");
            Console.WriteLine($"^ {RowOfLongs(longs.Select(b => a ^ b))}");
            Console.WriteLine($"<< {RowOfLongs(amounts.Select(b => a << b))}");
            Console.WriteLine($">> {RowOfLongs(amounts.Select(b => a >> b))}");
            Console.WriteLine($">>> {RowOfLongs(amounts.Select(b => a >>> b))}");
            Console.WriteLine($"- ~ {-a} {~a}");
            Console.WriteLine($"? {longs.Select(b => $"{Bit(a < b)}{Bit(a <= b)}{Bit(a > b)}{Bit(a >= b)}{Bit(a == b)}{Bit(a != b)}").Join(" ")}");
        }
    }

    static void Floats()
    {
        foreach (var a in floats)
        {
            Console.WriteLine($"float {a}");
            Console.WriteLine($"+ {RowOfFloats(floats.Select(b => a + b))}");
            Console.WriteLine($"- {RowOfFloats(floats.Select(b => a - b))}");
            Console.WriteLine($"* {RowOfFloats(floats.Select(b => a * b))}");
            Console.WriteLine($"/ {RowOfFloats(floats.Select(b => a / b))}");
            Console.WriteLine($"% {RowOfFloats(floats.Select(b => a % b))}");
            Console.WriteLine($"*+ {RowOfFloats(floats.Select(b => a * b + a))}");
            Console.WriteLine($"- {-a}");
            Console.WriteLine($"? {floats.Select(b => $"{Bit(a < b)}{Bit(a <= b)}{Bit(a > b)}{Bit(a >= b)}{Bit(a == b)}{Bit(a != b)}").Join(" ")}");
            Console.WriteLine($"! {floats.Select(b => $"{Bit(!(a < b))}{Bit(!(a <= b))}{Bit(!(a > b))}{Bit(!(a >= b))}{Bit(!(a == b))}{Bit(!(a != b))}").Join(" ")}");
        }
    }

    static void Doubles()
    {
        foreach (var a in doubles)
        {
            Console.WriteLine($"double {a}");
            Console.WriteLine($"+ {RowOfDoubles(doubles.Select(b => a + b))}");
            Console.WriteLine($"- {RowOfDoubles(doubles.Select(b => a - b))}");
            Console.WriteLine($"* {RowOfDoubles(doubles.Select(b => a * b))}");
            Console.WriteLine($"/ {RowOfDoubles(doubles.Select(b => a / b))}");
            Console.WriteLine($"% {RowOfDoubles(doubles.Select(b => a % b))}");
            Console.WriteLine($"*+ {RowOfDoubles(doubles.Select(b => a * b + a))}");
            Console.WriteLine($"- {-a}");
            Console.WriteLine($"? {doubles.Select(b => $"{Bit(a < b)}{Bit(a <= b)}{Bit(a > b)}{Bit(a >= b)}{Bit(a == b)}{Bit(a != b)}").Join(" ")}");
        }
    }

    static void Bytes()
    {
        foreach (var a in bytes)
            foreach (var b in bytes)
            {
                Console.WriteLine($"byte {a} {b}: {a + b} {a - b} {a * b} {a & b} {a | b} {a ^ b} {a << 3} {a >> 3} {a >>> 3} {~a} {-a}");
                Console.WriteLine($"{Bit(a < b)}{Bit(a <= b)}{Bit(a > b)}{Bit(a >= b)}{Bit(a == b)}{Bit(a != b)} {(byte)(a + b)} {(byte)(a - b)} {(byte)(a * b)}");
                if (b != 0) Console.WriteLine($"{a / b} {a % b}");
            }
    }

    static void Conversions()
    {
        foreach (var x in bytes) Console.WriteLine($"byte {x}: {(int)x} {(long)x} {(float)x} {(double)x}");
        foreach (var x in ints) Console.WriteLine($"int {x}: {(byte)x} {(long)x} {(float)x} {(double)x}");
        foreach (var x in longs) Console.WriteLine($"long {x}: {(byte)x} {(int)x} {(float)x} {(double)x}");
        foreach (var x in floats) Console.WriteLine($"float {x}: {(byte)x} {(int)x} {(long)x} {(double)x}");
        foreach (var x in doubles) Console.WriteLine($"double {x}: {(byte)x} {(int)x} {(long)x} {(float)x}");
        foreach (var x in ints) Console.WriteLine($"through float {(int)(float)x} {(long)(float)x} through double {(int)(double)x}");
        foreach (var x in longs) Console.WriteLine($"through float {(long)(float)x} through double {(long)(double)x} {(int)(double)x}");
    }

    static void Mixed()
    {
        for (var i = 0; i < bytes.Count; i++)
        {
            var b = bytes[i];
            var n = ints[i + 12];
            var l = longs[i + 9];
            var f = floats[i + 4];
            var d = doubles[i + 4];
            Console.WriteLine($"{b + n} {b + l} {b + f} {b + d} {n + l} {n + f} {n + d} {l + f} {l + d} {f + d}");
            Console.WriteLine($"{b < n} {b < l} {b < f} {b < d} {n < l} {n < f} {n < d} {l < f} {l < d} {f < d} {f == d}");
            Console.WriteLine($"{l << n} {l >> b} {n << b} {b << n}");
        }
    }

    // What a compiler works out beforehand has to come out the same.
    static void Constants()
    {
        var most = int.MaxValue;
        var least = int.MinValue;
        var mostLong = long.MaxValue;
        var leastLong = long.MinValue;
        var nan = float.NaN;
        var big = 1e30f;
        var bigDouble = -1e300;
        Console.WriteLine($"{most + 1} {least - 1} {most * 2} {least * -1} {-least} {least / 2} {least % 2} {least >> 31} {least >>> 31}");
        Console.WriteLine($"{mostLong + 1L} {leastLong - 1L} {mostLong * 2L} {-leastLong} {leastLong >> 63} {leastLong >>> 63}");
        Console.WriteLine($"{(int)nan} {(long)nan} {(byte)nan} {(int)big} {(long)big} {(byte)big} {(int)bigDouble} {(long)bigDouble} {(byte)bigDouble}");
        Console.WriteLine($"{nan == nan} {nan != nan} {nan < nan} {!(nan >= nan)} {0f == -0f} {1f / 0f} {1f / -0f}");
        Console.WriteLine($"{most > most - 1} {most + 1 > most} {least - 1 < least}");
        Console.WriteLine($"{0.1f + 0.2f} {0.1 + 0.2} {(double)0.1f} {(float)0.1} {1f / 3f} {1.0 / 3.0} {100f} {1e20f} {1e21} {123456789f} {1e-7f}");
        Console.WriteLine($"{int.MinValue} {int.MaxValue} {long.MinValue} {long.MaxValue} {byte.MinValue} {byte.MaxValue}");
        Console.WriteLine($"{float.MinValue} {float.MaxValue} {double.MinValue} {double.MaxValue} {float.PositiveInfinity} {double.NegativeInfinity} {double.NaN}");
        Console.WriteLine($"{float.IsNaN(nan)} {float.IsNaN(big)} {float.IsFinite(nan)} {float.IsFinite(big)} {float.IsFinite(1f / 0f)} {double.IsNaN(bigDouble)}");
    }

    static void Assignments()
    {
        var i = 100;
        i += 5;
        i -= 3;
        i *= 7;
        i /= 2;
        i %= 100;
        i &= 0x5F;
        i |= 0x100;
        i ^= 0xFF;
        i <<= 5;
        i >>= 2;
        i >>>= 1;
        i++;
        i--;
        i++;
        Console.WriteLine($"{i}");
        byte b = 250;
        b += 10;
        Console.WriteLine($"{b}");
        b -= 20;
        Console.WriteLine($"{b}");
        b *= 3;
        b <<= 1;
        b++;
        Console.WriteLine($"{b}");
        var l = 1L;
        l <<= 40;
        l += 5;
        l |= 0xFFL;
        l >>>= 3;
        Console.WriteLine($"{l}");
        var f = 1.5f;
        f *= 3f;
        f -= 0.25f;
        f /= 2f;
        f %= 1f;
        f++;
        Console.WriteLine($"{f}");
        var d = 1.0;
        d += 1f;
        d *= 3;
        d /= 7;
        Console.WriteLine($"{d}");
        var yes = true;
        yes &= false;
        yes |= true;
        yes ^= true;
        Console.WriteLine($"{yes} {true ^ yes} {yes | true} {yes & true}");
    }
}
