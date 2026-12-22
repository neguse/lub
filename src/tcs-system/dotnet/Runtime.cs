// Not TinyC#: on .NET this file stands for what the compiler writes out itself, and for the names that the language knows.
global using TinySystem;

namespace TinySystem;

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// The only way to stop for a bug: throw new Exception(text). Nothing in TinyC# can catch it; the engine gets the text.
sealed class Exception(string message) : System.Exception(message);

// The types of functions that are handed to a function. They can stand only as the type of a parameter.
delegate R Func<out R>();
delegate R Func<in A, out R>(A a);
delegate R Func<in A, in B, out R>(A a, B b);
delegate R Func<in A, in B, in C, out R>(A a, B b, C c);
delegate R Func<in A, in B, in C, in D, out R>(A a, B b, C c, D d);

static class Enum
{
    // All the names of an enum, in the order they are declared. The list is the caller's own.
    public static List<E> GetValues<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] E>() where E : struct, System.Enum =>
        ListBuilder.Create(new System.ReadOnlySpan<E>(Names<E>.All));

    static class Names<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] E> where E : struct, System.Enum
    {
        // Not System.Enum.GetValues, which sorts by number.
        public static readonly E[] All = System.Array.ConvertAll(
            typeof(E).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static),
            field => (E)field.GetValue(null)!);
    }
}

internal static partial class Keys
{
    // A T that is not a value is a string, which goes by what it says, or an object, which is equal only to itself.
    // A union is a struct with one object in it and no equality of its own; what .NET would do instead goes through reflection.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static partial bool Same<T>(T a, T b)
    {
        if (!typeof(T).IsValueType) return ReferenceEquals(a, b) || a is string x && b is string y && string.Equals(x, y);
        // The cast is written out because only this way .NET does not put the union on the heap first.
        if (a is IUnion) return Equals(((IUnion)a!).Value, ((IUnion)b!).Value);
        return System.Collections.Generic.EqualityComparer<T>.Default.Equals(a, b);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static partial int Hash<T>(T a)
    {
        if (a is null) return 0;
        if (a is string text) return Hash(System.MemoryExtensions.AsSpan(text));
        // The hash of a whole number on .NET is the number, and that of a value is a sum of products. Neither mixes the upper bits into the lower ones.
        var hash = a is IUnion ? ((IUnion)a).Value!.GetHashCode() : a.GetHashCode();
        return (int)((ulong)(uint)hash * Odd >> 32);
    }

    const ulong Odd = 0x9E3779B97F4A7C15;

    // The hash that string has itself is made for servers, which have to keep strangers from guessing it. That makes it slow.
    static int Hash(System.ReadOnlySpan<char> text)
    {
        var hash = (ulong)text.Length;
        for (; text.Length >= 4; text = text[4..])
        {
            hash = (hash ^ MemoryMarshal.Read<ulong>(MemoryMarshal.AsBytes(text))) * Odd;
            hash ^= hash >> 32;
        }
        foreach (var unit in text) hash = (hash ^ unit) * Odd;
        // A product mixes upwards only, and a dictionary looks at the lowest bits.
        return (int)(hash * Odd >> 32);
    }

    public static partial int Order<T>(T a, T b)
    {
        if (typeof(T).IsValueType) return System.Collections.Generic.Comparer<T>.Default.Compare(a, b);
        return a is string x && b is string y ? Strings(x, y) : 0;
    }

    // The order of UTF-16 differs from the order of characters where half a character meets U+E000 or above.
    static int Strings(string a, string b)
    {
        var same = System.MemoryExtensions.CommonPrefixLength(System.MemoryExtensions.AsSpan(a), System.MemoryExtensions.AsSpan(b));
        if (same == a.Length || same == b.Length) return System.Math.Sign(a.Length - b.Length);
        char x = a[same], y = b[same];
        if (char.IsSurrogate(x) != char.IsSurrogate(y)) return char.IsSurrogate(x) ? 1 : -1;
        return x < y ? -1 : 1;
    }
}

static partial class Console
{
    // The same bytes on every system: UTF-8, and one byte for the end of the line.
    public static partial void WriteLine(string text)
    {
        System.Console.Out.Write(text);
        System.Console.Out.Write('\n');
    }

    static Console() => System.Console.OutputEncoding = new System.Text.UTF8Encoding(false);
}

static partial class Bits
{
    public static partial int OfFloat(float value) => float.IsNaN(value) ? 0x7FC00000 : System.BitConverter.SingleToInt32Bits(value);
    public static partial float ToFloat(int bits) => System.BitConverter.Int32BitsToSingle(bits);
    public static partial long OfDouble(double value) => double.IsNaN(value) ? 0x7FF8000000000000L : System.BitConverter.DoubleToInt64Bits(value);
    public static partial double ToDouble(long bits) => System.BitConverter.Int64BitsToDouble(bits);
}
