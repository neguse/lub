using System.Linq;
using System.Numerics;
using System.Text;
using MathF = System.MathF;

namespace LibraryTest;

// The arguments: every odd one, and many by chance, the same in every run.
sealed class Inputs(int count)
{
    readonly System.Random chance = new(20260101);

    // Around a number: the two next to it on each side, and the same below 0.
    static System.Collections.Generic.IEnumerable<float> Around(float x) =>
        new[] { x, MathF.BitIncrement(x), MathF.BitDecrement(x), MathF.BitIncrement(MathF.BitIncrement(x)), MathF.BitDecrement(MathF.BitDecrement(x)) }
            .SelectMany(y => new[] { y, -y });
    static System.Collections.Generic.IEnumerable<double> Around(double x) =>
        new[] { x, double.BitIncrement(x), double.BitDecrement(x) }.SelectMany(y => new[] { y, -y });

    public float[] OddFloats() =>
    [
        .. new[] { 0f, float.Epsilon, float.MaxValue, float.PositiveInfinity, 1.17549435e-38f, MathF.PI, MathF.E, 1e-4f, 1e8f, 1e9f }.SelectMany(Around),
        .. new uint[] { 0x7FC00000, 0xFFC00000, 0x7F800001, 0xFF800001, 0x7FFFFFFF, 0x7FA00000 }.Select(System.BitConverter.UInt32BitsToSingle),
        .. Enumerable.Range(-149, 277).SelectMany(e => Around(MathF.ScaleB(1, e))),
        .. Enumerable.Range(-45, 84).SelectMany(e => Around(float.Parse($"1E{e}"))),
        .. Enumerable.Range(0, 41).SelectMany(n => Around(n / 2f)),
        .. Enumerable.Range(1, 200).SelectMany(n => Around(n * (MathF.PI / 4))),
    ];

    public float[] FewFloats() =>
        [0f, -0f, float.Epsilon, -1e-40f, 1.17549435e-38f, 1e-20f, 0.25f, 0.5f, 0.99999994f, -1f, 1f, 1.0000001f, 1.5f, 2f, -2f, 3f, -3f, 0.33333334f, 4f,
         7f, 10f, 23f, 24f, 31.5f, 100f, 127f, 128f, -126f, -149f, -150f, 8388607.5f, 8388608f, 16777216f, 16777217f, -16777215f, 4294967296f, 1e20f, 1e38f,
         float.MaxValue, float.MinValue, float.PositiveInfinity, float.NegativeInfinity, float.NaN];

    // All bit patterns at even distances, then the sizes that games have.
    public System.Collections.Generic.IEnumerable<float> Floats()
    {
        foreach (var x in OddFloats()) yield return x;
        var step = (1L << 32) / count | 1;
        for (var bits = 0L; bits < 1L << 32; bits += step) yield return System.BitConverter.UInt32BitsToSingle((uint)bits);
        for (var i = 0; i < count / 2; i++) yield return (chance.NextSingle() - 0.5f) * 20;
        for (var i = 0; i < count / 4; i++) yield return chance.Next(-1000000, 1000000) / 100f;
    }

    // Every bit pattern there is, one of `parts` parts of them.
    public static System.Collections.Generic.IEnumerable<float> AllFloats(int part, int parts)
    {
        for (var bits = (long)part; bits < 1L << 32; bits += parts) yield return System.BitConverter.UInt32BitsToSingle((uint)bits);
    }

    public double[] OddDoubles() =>
    [
        .. new[] { 0.0, double.Epsilon, double.MaxValue, double.PositiveInfinity, 2.2250738585072014e-308, System.Math.PI, 1e-4, 1e-5, 9007199254740992.0,
            1e15, 1e16, 1e17, 9.5367431640625e-07, 2.98023223876953125e-08, 5e-324, 1.7976931348623157e308, 6.02214076e23, 9.999999999999999e22, 1e23 }.SelectMany(Around),
        .. new ulong[] { 0x7FF8000000000000, 0xFFF8000000000000, 0x7FF0000000000001, 0xFFF0000000000001, 0x7FFFFFFFFFFFFFFF }.Select(System.BitConverter.UInt64BitsToDouble),
        .. Enumerable.Range(-1074, 2098).SelectMany(e => Around(System.Math.ScaleB(1, e))),
        .. Enumerable.Range(-323, 632).SelectMany(e => Around(double.Parse($"1E{e}"))),
        .. Enumerable.Range(0, 41).SelectMany(n => Around(n / 2.0)),
    ];

    public double[] FewDoubles() =>
        [0.0, -0.0, double.Epsilon, 1e-310, 2.2250738585072014e-308, 0.25, 0.5, 0.9999999999999999, 1, -1, 1.5, 2.5, 3, 0.1, 1e10, 4503599627370495.5, 9007199254740992,
         1e300, double.MaxValue, double.MinValue, double.PositiveInfinity, double.NegativeInfinity, double.NaN];

    public System.Collections.Generic.IEnumerable<double> Doubles(int count)
    {
        foreach (var x in OddDoubles()) yield return x;
        for (var i = 0; i < count; i++) yield return System.BitConverter.Int64BitsToDouble(chance.NextInt64(long.MinValue, long.MaxValue));
        for (var i = 0; i < count / 4; i++) yield return (chance.NextDouble() - 0.5) * 2000;
        for (var i = 0; i < count / 4; i++) yield return chance.Next(-100000000, 100000000) / System.Math.Pow(10, chance.Next(0, 9));
        for (var i = 0; i < count / 4; i++) yield return chance.NextInt64(long.MinValue, long.MaxValue) >> chance.Next(0, 63);
        // Two digits behind the point, a half away from the next: where rounding to F2 has to decide.
        for (var i = 0; i < count / 8; i++) yield return chance.Next(-1000000, 1000000) / 8.0 / System.Math.Pow(2, chance.Next(0, 20));
    }

    public long[] OddLongs() =>
    [
        .. Enumerable.Range(0, 64).Select(i => 1L << i).Concat(Enumerable.Range(0, 19).Select(i => (long)BigInteger.Pow(10, i)))
            .SelectMany(x => new[] { x, x - 1, x + 1, -x, -x - 1, -x + 1 }),
        0, long.MinValue, long.MaxValue,
    ];

    public System.Collections.Generic.IEnumerable<long> Longs(int count)
    {
        foreach (var x in OddLongs()) yield return x;
        for (var i = 0; i < count; i++) yield return chance.NextInt64(long.MinValue, long.MaxValue) >> chance.Next(0, 64);
    }

    public int[] OddInts() => [.. OddLongs().Where(x => x is >= int.MinValue and <= int.MaxValue).Select(x => (int)x)];

    public System.Collections.Generic.IEnumerable<int> Ints(int count)
    {
        foreach (var x in OddInts()) yield return x;
        for (var i = 0; i < count; i++) yield return (int)chance.NextInt64(int.MinValue, int.MaxValue + 1L) >> chance.Next(0, 32);
    }

    // Every pair of the few, then pairs by chance.
    public System.Collections.Generic.IEnumerable<(T, T)> Pairs<T>(T[] few, System.Collections.Generic.IEnumerable<T> many)
    {
        foreach (var a in few)
            foreach (var b in few) yield return (a, b);
        var last = few[0];
        foreach (var x in many)
        {
            yield return (last, x);
            yield return (x, x);
            yield return (x, few[chance.Next(few.Length)]);
            last = x;
        }
    }

    // ---- Strings

    public static readonly string[] OddChars =
        ["\0", "a", "b", "Z", "~", "\u007F", "\u0080", "é", "\u07FF", "\u0800", "あ", "\uD7FF", "\uE000", "\uFFFD", "\uFFFF", "\U00010000", "😀", "\U0010FFFF"];
    // White space of Unicode, and what looks like it
    static readonly string[] Spaces =
        [" ", "\t", "\n", "\v", "\f", "\r", "\u001C", "\u001F", "\u0085", "\u00A0", "\u1680", "\u180E", "\u2000", "\u200A", "\u200B", "\u2028", "\u2029", "\u202F",
         "\u205F", "\u3000", "\uFEFF"];

    public static System.Collections.Generic.IEnumerable<string> AllChars() =>
        Enumerable.Range(0, 0x110000).Where(Rune.IsValid).Select(code => new Rune(code).ToString());

    string Text(string[] chars, int most)
    {
        var text = new StringBuilder();
        for (var n = chance.Next(most + 1); n > 0; n--) _ = text.Append(chars[chance.Next(chars.Length)]);
        return text.ToString();
    }

    public string[] Texts(int count) =>
    [
        "", .. OddChars, .. Spaces,
        .. Enumerable.Range(0, count).Select(i => (i % 5) switch
        {
            0 => Text(["a", "b"], 12),
            1 => Text(OddChars, 40),
            2 => Text(["a", " ", "\u3000", "\t", "あ"], 8),
            3 => Text(["あ", "い", "😀"], 20),
            _ => Text(Spaces, 6) + Text(OddChars, 6) + Text(Spaces, 6),
        }),
        string.Concat(Enumerable.Repeat("aあ😀,", 20000)),
        new string('a', 100000) + "b",
    ];

    // A text and a part that often is in it.
    public System.Collections.Generic.IEnumerable<(string Text, string Part)> Parts(string[] texts)
    {
        foreach (var text in texts)
        {
            yield return (text, "");
            yield return ("", text);
            yield return (text, text);
            yield return (text, "a");
            yield return (text, chance.Next(2) == 0 ? "ab" : "aa");
            yield return (text, OddChars[chance.Next(OddChars.Length)]);
            yield return (text, texts[chance.Next(texts.Length)]);
            var runes = text.EnumerateRunes().Select(rune => rune.ToString()).ToArray();
            if (runes.Length == 0) continue;
            var from = chance.Next(runes.Length);
            yield return (text, string.Concat(runes.Skip(from).Take(chance.Next(1, 4))));
            yield return (text, string.Concat(runes.Take(from)));
            yield return (text, string.Concat(runes.Skip(from)));
        }
    }

    // Bytes that are UTF-8 or nearly so.
    public System.Collections.Generic.IEnumerable<byte[]> Bytes(int count)
    {
        yield return [];
        for (var a = 0; a < 256; a++)
        {
            yield return [(byte)a];
            for (var b = 0; b < 256; b++) yield return [(byte)a, (byte)b];
        }
        byte[] edges = [0x00, 0x41, 0x7F, 0x80, 0x8F, 0x90, 0x9F, 0xA0, 0xBF, 0xC0, 0xC1, 0xC2, 0xDF, 0xE0, 0xE1, 0xEC, 0xED, 0xEE, 0xEF, 0xF0, 0xF1, 0xF3, 0xF4, 0xF5, 0xFF];
        foreach (var a in edges)
            foreach (var b in edges)
                foreach (var c in edges)
                {
                    yield return [a, b, c];
                    foreach (var d in edges) yield return [a, b, c, d];
                }
        for (var i = 0; i < count; i++)
        {
            var bytes = Encoding.UTF8.GetBytes(Text(OddChars, 12));
            if (bytes.Length > 0 && i % 4 != 0) bytes[chance.Next(bytes.Length)] = edges[chance.Next(edges.Length)];
            yield return i % 3 == 0 && bytes.Length > 0 ? bytes[..chance.Next(bytes.Length)] : bytes;
        }
    }

    // ---- Texts that are numbers, or nearly so

    static readonly string[] OddNumbers =
        ["", "+", "-", ".", "+.", "-.5", ".5", "5.", "+5.", "1e", "1e+", "1e-", "e5", ".e5", "1e5", "1E5", "1e+5", "1E-5", "1.5e3", "1..5", "1.5.", "--5", "+-5", " 5", "5 ", "\t5", "5\n",
         "\u30005", "5\0", "5.\0", "\05", "1,000", "0x10", "1_000", "５", "٣", "NaN", "nan", "NAN", "-NaN", "+NaN", " NaN", "NaN ", "Infinity", "infinity", "-Infinity", "+Infinity", "-infinity",
         "INFINITY", "Infinity ", "inf", "∞", "-∞", "1e400", "-1e400", "1e-400", "-1e-400", "0e999999999999", "1e999999999999999999999", "1e-999999999999999999999", "1e2147483648", "1e-2147483649",
         "00000000000000000000000000000000001", "0.0000000000000000000000000000000000000000000000000000000001", "-0", "-0.0", "+0", "0", "000", "1f", "1d", "1m", "(5)", "$5", "5-", "1 000", "٠", "1e5.5", "1ee5", "+ 5", "- 5"];

    public System.Collections.Generic.IEnumerable<string> Wholes(int count)
    {
        foreach (var one in OddNumbers) yield return one;
        foreach (var x in OddLongs().SelectMany(x => new BigInteger[] { x, x * new BigInteger(10), (BigInteger)x + 1, (BigInteger)x - 1 }).Concat([(BigInteger)int.MaxValue + 1, (BigInteger)int.MinValue - 1]))
        {
            yield return x.ToString();
            yield return x.Sign >= 0 ? "+" + x : "-000" + -x;
        }
        for (var i = 0; i < count; i++) yield return (chance.NextInt64(long.MinValue, long.MaxValue) >> chance.Next(0, 63)).ToString();
        for (var i = 0; i < count; i++) yield return Text(["0", "1", "9", "2", "5", "-", "+", " ", "."], 8);
    }

    public System.Collections.Generic.IEnumerable<string> Reals(int count)
    {
        foreach (var one in OddNumbers) yield return one;
        foreach (var x in OddFloats()) yield return $"{x}";
        foreach (var x in OddDoubles()) yield return $"{x}";
        for (var i = 0; i < count; i++) yield return $"{System.BitConverter.Int64BitsToDouble(chance.NextInt64(long.MinValue, long.MaxValue))}";
        for (var i = 0; i < count; i++) yield return $"{System.BitConverter.Int32BitsToSingle(chance.Next(int.MinValue, int.MaxValue))}";
        for (var i = 0; i < count; i++) yield return Text(["0", "1", "9", "5", ".", "e", "E", "-", "+", "3", "00", "99"], 10);
        for (var i = 0; i < count; i++)
        {
            var digits = string.Concat(Enumerable.Range(0, chance.Next(1, 40)).Select(_ => chance.Next(10)));
            var point = chance.Next(digits.Length + 1);
            yield return $"{digits[..point]}.{digits[point..]}e{chance.Next(-60, 60)}";
            yield return $"{digits}e{chance.Next(-345, 310)}";
        }
        // The middle between two numbers next to each other, all of its digits, and a hair above and below it.
        for (var i = 0; i < count / 8; i++)
        {
            foreach (var middle in new[] { Middle((uint)chance.NextInt64(0x7F800000)), Middle((ulong)chance.NextInt64(0x7FF0000000000000)) })
            {
                yield return middle;
                yield return middle + "1";
                yield return middle + "0000000000000000000000000000000000000001";
                yield return $"{middle[..^1]}{(char)(middle[^1] - 1)}9";
            }
        }
        foreach (var bits in new ulong[] { 0, 1, 2, 0xFFFFFFFFFFFFF, 0x10000000000000, 0x7FEFFFFFFFFFFFFF, 0x7FEFFFFFFFFFFFFE }) yield return Middle(bits);
        foreach (var bits in new uint[] { 0, 1, 2, 0x7FFFFF, 0x800000, 0x7F7FFFFF, 0x7F7FFFFE }) yield return Middle(bits);
    }

    static string Middle(uint bits)
    {
        var e = (int)(bits >> 23);
        return Exact(((e == 0 ? 0 : 1u << 23) | bits & 0x7FFFFF) * 2 + 1, (e == 0 ? 1 : e) - 151);
    }
    static string Middle(ulong bits)
    {
        var e = (int)(bits >> 52);
        return Exact(((e == 0 ? 0 : 1ul << 52) | bits & 0xFFFFFFFFFFFFF) * 2 + 1, (e == 0 ? 1 : e) - 1076);
    }

    // number * 2^power, with a point in front of the last digit at least.
    static string Exact(BigInteger number, int power)
    {
        if (power >= 0) return (number << power) + ".0";
        var digits = (number * BigInteger.Pow(5, -power)).ToString().PadLeft(-power + 1, '0');
        return digits[..^-power] + "." + digits[^-power..];
    }
}
