namespace TinyInside;

using TinySystem;

// What tcs writes calls to where the source has none: $"{x}", and the questions of Keys about values that have no parts. The C# compiler has
// all of this built in, so .NET does not read this folder.

internal static partial class Show
{
    // The shortest text that reads back as the same number.
    public static partial string Int(int value);
    public static partial string Long(long value);
    public static partial string Float(float value);
    public static partial string Double(double value);
    // {x:F2}
    public static partial string FloatFixed(float value, int digits);
    public static partial string DoubleFixed(double value, int digits);
    // {n:D3}
    public static partial string LongDecimal(long value, int digits);
    // {n:X2}
    public static partial string IntHex(int value, int digits);
    public static partial string LongHex(long value, int digits);
    public static string Bool(bool value) => value ? "True" : "False";
}

internal static partial class Primitives
{
    // Numbers that are equal have one hash: 0 and -0, and everything that is not a number.
    public static int HashFloat(float value) => HashInt(value == 0f ? 0 : Bits.OfFloat(value));
    public static int HashDouble(double value) => HashLong(value == 0.0 ? 0L : Bits.OfDouble(value));
    // The same on every machine and in every run, because a saved state holds them.
    public static partial int HashString(string value);
    // Of an object of any class. The same as long as the object lives, also through a reload and a saved state.
    public static partial int HashObject<T>(T value);
    public static int HashBool(bool value) => value ? 1 : 0;
    // The low bits decide where a dictionary looks, so they have to depend on all others.
    public static int HashInt(int value)
    {
        var mixed = (value ^ (value >>> 16)) * 0x45D9F3B;
        return mixed ^ (mixed >>> 16);
    }
    public static int HashLong(long value) => HashInt((int)value ^ HashInt((int)(value >>> 32)));
    // The hash of a value with parts begins with 0 and takes in the hash of each part, in their order.
    public static int HashWith(int before, int part) => (before * 31 + part) * 0x2545F491;

    // Two that are not a number are the same here, though == says they are not.
    public static bool SameFloat(float a, float b) => a == b || a != a && b != b;
    public static bool SameDouble(double a, double b) => a == b || a != a && b != b;

    // -1, 0 or 1, as Keys.Order. What is not a number comes before all numbers.
    public static int OrderBool(bool a, bool b) => (a ? 1 : 0) - (b ? 1 : 0);
    public static int OrderInt(int a, int b) => a < b ? -1 : a > b ? 1 : 0;
    public static int OrderLong(long a, long b) => a < b ? -1 : a > b ? 1 : 0;
    public static int OrderFloat(float a, float b) => a < b ? -1 : a > b ? 1 : a == b ? 0 : (a == a ? 1 : 0) - (b == b ? 1 : 0);
    public static int OrderDouble(double a, double b) => a < b ? -1 : a > b ? 1 : a == b ? 0 : (a == a ? 1 : 0) - (b == b ? 1 : 0);
    // By the numbers of the characters, which is the order of the bytes in UTF-8.
    public static partial int OrderString(string a, string b);
}
