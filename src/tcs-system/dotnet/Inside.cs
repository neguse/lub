// Not TinyC#: on .NET this file stands for the questions that tcs writes out for each type, and for what the other files here share.
namespace TinyInside;

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TinySystem;

internal static partial class Keys
{
    // A T that is not a value is a string, which goes by what it says, or an object, which is equal only to itself.
    // A union is a struct with one object in it and no equality of its own; what .NET would do instead goes through reflection.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static partial bool Same<T>(T a, T b)
    {
        if (!typeof(T).IsValueType) return ReferenceEquals(a, b) || a is string x && b is string y && string.Equals(x, y);
        // A `union?` without a value is none. The cast is written out because only this way .NET does not put the union on the heap first.
        if (a is IUnion) return b is IUnion && Equals(((IUnion)a!).Value, ((IUnion)b!).Value);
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

static class ListBuilder
{
    public static List<T> Create<T>(System.ReadOnlySpan<T> items) => List<T>.Of(items.ToArray());
}

static class Statics
{
    // Gives all static fields of these types their initial values, as a program has them in C and on the VM before it begins. .NET would do it when
    // a type is used for the first time, and hide why an initial value stopped.
    [UnconditionalSuppressMessage("Trimming", "IL2059", Justification = "A type that is left out has no static field that anybody reads")]
    public static void Make(System.Collections.Generic.IEnumerable<System.Type> types)
    {
        try
        {
            foreach (var type in types)
                if (!type.ContainsGenericParameters) RuntimeHelpers.RunClassConstructor(type.TypeHandle);
        }
        catch (System.TypeInitializationException stop)
        {
            System.Exception why = stop;
            while (why is System.TypeInitializationException && why.InnerException is { } inside) why = inside;
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(why);
        }
    }
}

static class Fault
{
    [DoesNotReturn]
    public static void Index(int index, int count) => throw new Exception($"index {index} is outside a list of {count}");
    [DoesNotReturn]
    public static void Because(string why) => throw new Exception(why);
}
