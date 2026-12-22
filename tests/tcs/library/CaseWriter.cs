using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LibraryTest;

// What .NET cannot tell from a string by its type.
readonly record struct MaybeText(string? Text);

// Writes calls and their results in the form that tests/tcs/c/library_test.c reads.
sealed class CaseWriter(System.IO.Stream to)
{
    const int CallsInBlock = 4096;
    readonly System.IO.MemoryStream block = new();
    int calls = 0;
    readonly System.Collections.Generic.Dictionary<string, long> written = [];

    public long Written(string function) => written.GetValueOrDefault(function);
    public long All => written.Values.Sum();

    public void Each<A, R>(string function, System.Collections.Generic.IEnumerable<A> inputs, System.Func<A, R> call)
    {
        foreach (var a in inputs)
        {
            Put(a);
            End(function, call(a));
        }
        Flush(function);
    }

    public void Each<A, B, R>(string function, System.Collections.Generic.IEnumerable<(A, B)> inputs, System.Func<A, B, R> call)
    {
        foreach (var (a, b) in inputs)
        {
            Put(a);
            Put(b);
            End(function, call(a, b));
        }
        Flush(function);
    }

    public void Each<A, B, C, R>(string function, System.Collections.Generic.IEnumerable<(A, B, C)> inputs, System.Func<A, B, C, R> call)
    {
        foreach (var (a, b, c) in inputs)
        {
            Put(a);
            Put(b);
            Put(c);
            End(function, call(a, b, c));
        }
        Flush(function);
    }

    void End<R>(string function, R result)
    {
        Put(result);
        calls++;
        if (calls == CallsInBlock || block.Length > 1 << 22) Flush(function);
    }

    void Flush(string function)
    {
        if (calls == 0) return;
        System.Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(number, function.Length);
        to.Write(number);
        to.Write(Encoding.UTF8.GetBytes(function));
        BinaryPrimitives.WriteInt32LittleEndian(number, calls);
        to.Write(number);
        block.WriteTo(to);
        block.SetLength(0);
        written[function] = Written(function) + calls;
        calls = 0;
    }

    void Put<T>(T value)
    {
        if (Is<T>.Nullable) Put(value is not null);
        System.Span<byte> number = stackalloc byte[8];
        switch (value)
        {
            case bool x: block.WriteByte(x ? (byte)1 : (byte)0); break;
            case byte x: block.WriteByte(x); break;
            case int x: BinaryPrimitives.WriteInt32LittleEndian(number, x); block.Write(number[..4]); break;
            case float x: BinaryPrimitives.WriteSingleLittleEndian(number, x); block.Write(number[..4]); break;
            case long x: BinaryPrimitives.WriteInt64LittleEndian(number, x); block.Write(number); break;
            case double x: BinaryPrimitives.WriteDoubleLittleEndian(number, x); block.Write(number); break;
            case string x: Bytes(Encoding.UTF8.GetBytes(x)); break;
            case byte[] x: Bytes(x); break;
            case TinySystem.List<byte> x: Bytes(TinySystem.List<byte>.Storage(x)); break;
            case TinySystem.List<string> x:
                Put(x.Count);
                foreach (var one in x) Put(one);
                break;
            case System.ValueTuple<string, string> x: Put(x.Item1); Put(x.Item2); break;
            case MaybeText x:
                Put(x.Text != null);
                if (x.Text != null) Put(x.Text);
                break;
            case null when Is<T>.Nullable: break;
            default: throw new System.Exception($"no way to write a {typeof(T)}");
        }
    }

    static class Is<T>
    {
        public static readonly bool Nullable = System.Nullable.GetUnderlyingType(typeof(T)) != null;
    }

    void Bytes(System.ReadOnlySpan<byte> bytes)
    {
        Put(bytes.Length);
        block.Write(bytes);
    }
}
