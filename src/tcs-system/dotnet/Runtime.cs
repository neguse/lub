// Not TinyC#: on .NET this file stands for what the compiler writes out itself, and for the names that the language knows.
global using TinySystem;

namespace TinySystem;

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TinyInside;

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
