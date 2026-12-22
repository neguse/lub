// Not TinyC#: on .NET this file stands for what the tcs runtime has in C, for what the compiler writes out itself, and for the names that the
// language knows.
global using TinySystem;

using System.Globalization;

namespace TinySystem;

// The only way to stop for a bug: throw new Exception(text). Nothing in TinyC# can catch it; the engine gets the text.
sealed class Exception(string message) : System.Exception(message);

static class Fault
{
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    public static void Index(int index, int count) => throw new Exception($"index {index} is outside a list of {count}");
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    public static void Because(string why) => throw new Exception(why);
}

// The types of functions that are handed to a function. They can stand only as the type of a parameter.
delegate R Func<out R>();
delegate R Func<in A, out R>(A a);
delegate R Func<in A, in B, out R>(A a, B b);
delegate R Func<in A, in B, in C, out R>(A a, B b, C c);
delegate R Func<in A, in B, in C, in D, out R>(A a, B b, C c, D d);

static class Enum
{
    // All the names of an enum, in the order they are declared.
    public static List<E> GetValues<E>() where E : struct, System.Enum
    {
        List<E> names = [];
        foreach (var field in typeof(E).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)) names.Add((E)field.GetValue(null)!);
        return names;
    }
}

internal static partial class Keys
{
    public static partial bool Same<T>(T a, T b) => System.Collections.Generic.EqualityComparer<T>.Default.Equals(a, b);
    public static partial int Hash<T>(T a) => a is null ? 0 : a.GetHashCode();
    public static partial int Order<T>(T a, T b) =>
        a is string x && b is string y ? Strings(x, y) : System.Collections.Generic.Comparer<T>.Default.Compare(a, b);

    // The order of UTF-16 differs from the order of characters where a surrogate meets U+E000 or above.
    static int Strings(string a, string b)
    {
        for (var i = 0; i < a.Length && i < b.Length; i++)
            if (a[i] != b[i])
                return char.IsSurrogate(a[i]) == char.IsSurrogate(b[i]) ? a[i] - b[i] : char.IsSurrogate(a[i]) ? 1 : -1;
        return a.Length - b.Length;
    }
}

static partial class Console
{
    public static partial void WriteLine(string text) => System.Console.WriteLine(text);
}

static partial class Math
{
    public static partial int Abs(int x) => x < 0 ? unchecked(-x) : x;
    public static partial long Abs(long x) => x < 0 ? unchecked(-x) : x;
    public static partial float Abs(float x) => System.MathF.Abs(x);
    public static partial double Abs(double x) => System.Math.Abs(x);
    public static partial int Sign(int x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static partial int Sign(long x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static partial int Sign(float x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static partial int Sign(double x) => x < 0 ? -1 : x > 0 ? 1 : 0;
    public static partial int Min(int a, int b) => System.Math.Min(a, b);
    public static partial long Min(long a, long b) => System.Math.Min(a, b);
    public static partial float Min(float a, float b) => System.MathF.Min(a, b);
    public static partial double Min(double a, double b) => System.Math.Min(a, b);
    public static partial int Max(int a, int b) => System.Math.Max(a, b);
    public static partial long Max(long a, long b) => System.Math.Max(a, b);
    public static partial float Max(float a, float b) => System.MathF.Max(a, b);
    public static partial double Max(double a, double b) => System.Math.Max(a, b);
    public static partial int Clamp(int x, int low, int high) => x < low || high < low ? low : x > high ? high : x;
    public static partial long Clamp(long x, long low, long high) => x < low || high < low ? low : x > high ? high : x;
    public static partial float Clamp(float x, float low, float high) => x < low || high < low ? low : x > high ? high : x;
    public static partial double Clamp(double x, double low, double high) => x < low || high < low ? low : x > high ? high : x;
    public static partial float Sqrt(float x) => System.MathF.Sqrt(x);
    public static partial double Sqrt(double x) => System.Math.Sqrt(x);
    public static partial float Floor(float x) => System.MathF.Floor(x);
    public static partial double Floor(double x) => System.Math.Floor(x);
    public static partial float Ceiling(float x) => System.MathF.Ceiling(x);
    public static partial double Ceiling(double x) => System.Math.Ceiling(x);
    public static partial float Round(float x) => System.MathF.Round(x);
    public static partial double Round(double x) => System.Math.Round(x);
    public static partial float Sin(float x) => TcsMath.Sin(x);
    public static partial float Cos(float x) => TcsMath.Cos(x);
    public static partial float Tan(float x) => TcsMath.Tan(x);
    public static partial float Atan2(float y, float x) => TcsMath.Atan2(y, x);
    public static partial float Pow(float x, float y) => y == 2.0f ? x * x : TcsMath.Pow(x, y);
    public static partial float Exp(float x) => TcsMath.Exp(x);
    public static partial float Log(float x) => TcsMath.Log(x);
}

static partial class Texts
{
    public static partial List<string> Chars(this string text)
    {
        List<string> chars = [];
        foreach (var rune in text.EnumerateRunes()) chars.Add(rune.ToString());
        return chars;
    }

    public static partial List<byte> Utf8(this string text) => List<byte>.Of(System.Text.Encoding.UTF8.GetBytes(text));

    public static partial string? ToTextOrNull(this List<byte> utf8)
    {
        try { return Strict.GetString(utf8.Storage()); }
        catch (System.Text.DecoderFallbackException) { return null; }
    }

    // `string` has these functions itself, and those win; the props make them compare without any culture.
    public static partial bool Contains(this string text, string part) => text.Contains(part, System.StringComparison.Ordinal);
    public static partial bool StartsWith(this string text, string part) => text.StartsWith(part, System.StringComparison.Ordinal);
    public static partial bool EndsWith(this string text, string part) => text.EndsWith(part, System.StringComparison.Ordinal);
    public static partial string Replace(this string text, string part, string other) => text.Replace(part, other, System.StringComparison.Ordinal);
    public static partial string Trim(this string text) => text.Trim();

    public static partial List<string> SplitBy(this string text, string mark) => List<string>.Of(text.Split(mark));

    public static partial (string Before, string After)? Cut(this string text, string mark)
    {
        var at = text.IndexOf(mark, System.StringComparison.Ordinal);
        return at < 0 ? null : (text[..at], text[(at + mark.Length)..]);
    }

    public static partial string Join(this List<string> parts, string between) => string.Join(between, parts);

    public static partial int? ToIntOrNull(this string text) => int.TryParse(text, Whole, Anywhere, out var n) ? n : null;
    public static partial long? ToLongOrNull(this string text) => long.TryParse(text, Whole, Anywhere, out var n) ? n : null;
    public static partial float? ToFloatOrNull(this string text) => float.TryParse(text, Real, Anywhere, out var n) ? n : null;
    public static partial double? ToDoubleOrNull(this string text) => double.TryParse(text, Real, Anywhere, out var n) ? n : null;

    static readonly System.Text.UTF8Encoding Strict = new(false, true);
    static readonly CultureInfo Anywhere = CultureInfo.InvariantCulture;
    const NumberStyles Whole = NumberStyles.AllowLeadingSign;
    const NumberStyles Real = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
}
