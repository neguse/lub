// What the functions in Lub.g.cs need: the shared library, the memory of one call, and the way back of texts and lists.

namespace Lub;

using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using TinySystem;

static unsafe partial class LubNative
{
    internal struct LubStr
    {
        public byte* ptr;
        public int len;
    }

    // A list as a case of a union.
    internal struct LubItems<T> where T : unmanaged
    {
        public T* items;
        public int count;
    }

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte* lub_last_error(void* ctx);
}

// Whether a value lies in memory as the same numbers in every way to run a game.
static class LubNumbers<T>
{
    internal static readonly bool Are = Of(typeof(T));

    static bool Of(System.Type type)
    {
        if (type.IsPrimitive) return type != typeof(bool);
        if (type.IsEnum) return true;
        // .NET puts the parts of a tuple in an order of its own. A T? has a bool among its fields, and a union an object.
        if (!type.IsValueType || typeof(System.Runtime.CompilerServices.ITuple).IsAssignableFrom(type)) return false;
        return System.Array.TrueForAll(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), field => Of(field.FieldType));
    }
}

static class LubLibrary
{
    internal const string Name = "lub";

    // The library stands where the project says (Lub.props), or where LUB_NATIVE_LIB says for a test.
    internal static void Find()
    {
        NativeLibrary.SetDllImportResolver(typeof(LubLibrary).Assembly, (name, assembly, path) =>
        {
            if (name != Name) return 0;
            if (System.Environment.GetEnvironmentVariable("LUB_NATIVE_LIB") is { Length: > 0 } given) return NativeLibrary.Load(Path.GetFullPath(given));
            var file = System.OperatingSystem.IsWindows() ? "lub.dll" : System.OperatingSystem.IsMacOS() ? "liblub.dylib" : "liblub.so";
            return System.AppContext.GetData("Lub.NativeDir") is string { Length: > 0 } directory ? NativeLibrary.Load(Path.Combine(directory, file)) : 0;
        });
    }
}

// A function of the game that C may call until the call that got it is over.
sealed unsafe class LubCallback(System.Delegate func)
{
    internal readonly System.Delegate Func = func;
    // An exception can not pass through C. It is kept, and thrown again when the call is over.
    internal System.Exception? Stop;

    internal static LubCallback Of(void* user) => (LubCallback)GCHandle.FromIntPtr((nint)user).Target!;
}

// The memory of one call. What it hands out is good until Dispose; a call inside of a call goes on behind it.
sealed unsafe class LubCall : System.IDisposable
{
    internal static void* Host; // the LubContext of the game that runs

    static readonly LubCall call = new();

    readonly System.Collections.Generic.List<(nint Memory, int Size)> blocks = [];
    readonly System.Collections.Generic.List<GCHandle> pins = [];
    readonly System.Collections.Generic.Stack<(int Block, int Used, int Pins)> begun = new();
    int block = -1, used = 0;

    internal static LubCall Begin()
    {
        call.begun.Push((call.block, call.used, call.pins.Count));
        return call;
    }

    public void Dispose()
    {
        var (wasBlock, wasUsed, wasPins) = begun.Pop();
        (block, used) = (wasBlock, wasUsed);
        for (var i = pins.Count - 1; i >= wasPins; i--) pins[i].Free();
        pins.RemoveRange(wasPins, pins.Count - wasPins);
    }

    internal void* Context => Host == null ? throw new TinySystem.Exception("the engine runs only inside of Init and Frame") : Host;

    // Room for items that the caller fills in, every one of them.
    internal T* Room<T>(int count) where T : unmanaged
    {
        var size = checked(sizeof(T) * count + 15) & ~15;
        if (block < 0 || used + size > blocks[block].Size)
        {
            block++;
            used = 0;
            if (block == blocks.Count) blocks.Add(default);
            if (blocks[block].Size < size)
            {
                Marshal.FreeHGlobal(blocks[block].Memory);
                var room = System.Math.Max(size, 1 << 16);
                blocks[block] = (Marshal.AllocHGlobal(room), room);
            }
        }
        var at = (byte*)blocks[block].Memory + used;
        used += size;
        return (T*)at;
    }

    internal LubNative.LubStr Text(string text)
    {
        var room = Encoding.UTF8.GetMaxByteCount(text.Length);
        var to = Room<byte>(room);
        return new LubNative.LubStr { ptr = to, len = Encoding.UTF8.GetBytes(text, new System.Span<byte>(to, room)) };
    }

    // The items of a list where they lie, held in place until the call is over.
    internal T* Pin<T>(TinySystem.List<T> list) where T : unmanaged => (T*)PinAny(list);

    internal void* PinAny<T>(TinySystem.List<T> list)
    {
        if (list.Count == 0) return null;
        var pin = GCHandle.Alloc(list.Items, GCHandleType.Pinned);
        pins.Add(pin);
        return (void*)pin.AddrOfPinnedObject();
    }

    internal void* Callback(System.Delegate? func)
    {
        if (func is null) return null;
        var pin = GCHandle.Alloc(new LubCallback(func));
        pins.Add(pin);
        return (void*)GCHandle.ToIntPtr(pin);
    }

    // False: the result is null.
    internal bool Done(int status)
    {
        for (var i = begun.Peek().Pins; i < pins.Count; i++)
            if (pins[i].Target is LubCallback { Stop: { } stop }) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(stop);
        if (status == 1) throw new TinySystem.Exception(Marshal.PtrToStringUTF8((nint)LubNative.lub_last_error(Host)) ?? "");
        return status == 0;
    }

    internal static string String(LubNative.LubStr text) => text.len == 0 ? "" : Encoding.UTF8.GetString(text.ptr, text.len);

    internal static TinySystem.List<T> List<T>(T* items, int count) where T : unmanaged => TinySystem.List<T>.Of(new System.Span<T>(items, count).ToArray());

    internal static TinySystem.List<T> List<N, T>(N* items, int count, delegate*<N, T> of) where N : unmanaged
    {
        var all = new T[count];
        for (var i = 0; i < count; i++) all[i] = of(items[i]);
        return TinySystem.List<T>.Of(all);
    }
}
