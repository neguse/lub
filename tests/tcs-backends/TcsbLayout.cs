using System.Text;

namespace TinyCs.Backends.Tests;

/// <summary>Where the parts of a tcs VM module are (the reader of docs/tcs/vm-design.md §9.2), for the tests that read a module or change bytes of it:
/// each function's identity, imports, register kinds and code, with the byte offsets they are at, and its path in the debug tables.</summary>
internal sealed class TcsbLayout
{
    public sealed record Import(int Kind, int At, ulong Key, int Leaf);

    // Registers: the parameter count, then the kind and type of each register, return value and capture, as text
    public sealed record Function(string Name, int KeyAt, ulong Key, List<Import> Imports, string Registers, int CodeAt, int CodeCount)
    {
        public string Path = "";
    }

    public readonly List<Function> Functions = [];

    public TcsbLayout(byte[] module)
    {
        var r = new Reader(module);
        Assert.Equal(0x42534354, r.I32());
        r.I32();
        r.I32();
        r.I32();
        var strings = new List<string>();
        for (int n = r.I32(), i = 0; i < n; i++) strings.Add(Encoding.UTF8.GetString(r.Bytes(r.I32())));
        for (int n = r.I32(), i = 0; i < n; i++)
        {
            r.Bytes(r.I32());
            r.U64();
        }
        var classFields = new List<int>();
        int types = r.I32();
        for (int i = 0; i < types; i++)
        {
            int kind = r.U8();
            r.I32();
            r.I32();
            r.U8();
            if (kind == 1 || kind == 2)
            {
                int fields = r.U16();
                for (int k = 0; k < fields; k++)
                {
                    r.I32();
                    r.U8();
                    r.U16();
                }
                if (kind == 1)
                {
                    classFields.Add(fields);
                    r.Bytes(2 * r.U16());
                    r.Bytes(4 * r.U16());
                }
            }
            else if (kind == 3 || kind == 5 || kind == 12 || kind == 13) r.Bytes(3);
            else if (kind == 6) r.Bytes(6);
            else if (kind == 7)
            {
                r.Bytes(3 * r.U16());
                r.Bytes(3 * r.U16());
            }
            else if (kind == 10) r.U8();
            else if (kind == 11) r.Bytes(8 * r.I32());
        }
        r.Bytes(8 * types);
        foreach (var n in classFields) r.Bytes(8 * n);
        r.Bytes(14 * r.I32());
        r.Bytes(13 * r.I32());
        r.Bytes(3 * r.I32());
        r.Bytes(19 * r.I32());
        for (int n = r.I32(), i = 0; i < n; i++)
        {
            var name = strings[r.I32()];
            r.I32();
            r.I32();
            int keyAt = r.At;
            var key = r.U64();
            int parameters = r.U16(), rets = r.U16(), regs = r.U16();
            var imports = new List<Import>();
            for (int k = r.I32(); k > 0; k--)
            {
                int kind = r.U8();
                int at = r.At;
                var importKey = r.U64();
                // An import of a field or a static names a leaf of it
                int leaf = kind == 2 || kind == 3 ? r.U16() : 0;
                imports.Add(new Import(kind, at, importKey, leaf));
            }
            var registers = new StringBuilder().Append(parameters).Append(';');
            for (int k = 0; k < regs + rets; k++) registers.Append(r.U8()).Append('/').Append(r.U16()).Append(' ');
            for (int k = r.U16(); k > 0; k--) registers.Append(r.U8()).Append('/').Append(r.U16()).Append(' ');
            int words = r.I32();
            int codeAt = r.At;
            r.Bytes(8 * words);
            r.Bytes(8 * r.I32());
            Functions.Add(new Function(name, keyAt, key, imports, registers.ToString(), codeAt, words));
        }
        // The entry, then the debug tables: the path of each function first
        r.I32();
        if (r.I32() != Functions.Count) return;
        foreach (var f in Functions) f.Path = strings[r.I32()];
    }

    public Function Named(string name) => Functions.Single(f => f.Name == name);

    private sealed class Reader(byte[] bytes)
    {
        public int At { get; private set; }

        public int U8() => bytes[At++];

        public int U16() => U8() | U8() << 8;

        public int I32() => U16() | U16() << 16;

        public ulong U64() => (uint)I32() | (ulong)(uint)I32() << 32;

        public byte[] Bytes(int n)
        {
            var b = bytes[At..(At + n)];
            At += n;
            return b;
        }
    }
}
