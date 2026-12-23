// The forms that only the files of a library have.
namespace Library;

using TinySystem;

/// The keys of the keyboard.
enum Key
{
    /// Nothing is held.
    None = 0,
    Space = 32,
    A = 0x41, B, // 66
    Last = -1,
}

[Initial]
static partial class Window
{
    public const int Most = 3;

    /// Opens it.
    /// Twice is a bug.
    [Initial]
    public static partial void Open(string title, int width, int height = 240);
    public static partial bool IsOpen();
    internal static partial int Handle();
    internal static partial long Bits(int a);
    internal static partial void Close();
    public static partial List<Key> Keys(this string text);
    internal static int Twice() => Handle() * 2;
    [Initial] internal static int Zero() => 0;
    internal const int Hidden = 1;
    internal static readonly List<int> Sizes = [1, 2];
}

internal static class Inner
{
    public static int Max(int a, int b) => a > b ? a : b;
    public static float Max(float a, float b) => a > b ? a : b;
}

internal record struct Handle(int Number)
{
    [Initial] public static Handle operator +(Handle a, Handle b) => new Handle(a.Number + b.Number);
}
[Initial] internal record struct Size(int Width, int Height);
internal union Either(Handle, Key);
internal interface IHidden
{
    void Step();
}
internal class Plain : IHidden
{
    internal int Count = 0;
    public void Step() => Add(this, 1);
    internal static void Add(Plain to, int by)
    {
        to.Count += by;
    }
}

partial class Pool<T>
{
    List<T> items = [];

    public partial void Add(T item);
    public partial int Count();
    public T First() => items[0];
}

static class Finds
{
    public static T? Find<T>(this List<T> list, Func<T, bool>? test) where T : struct => null;
    public static R? Turn<T, R>(this List<T> list, Func<T, R> make) where T : struct where R : class
    {
        return null;
    }
}
static class Things
{
    public static T? Find<T>(this List<T> list, Func<T, bool>? test) where T : class => null;
}
