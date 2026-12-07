using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public enum IlTypeKind
{
    // A name the backend looks up (a built-in type, a user type, an enum, a tuple)
    Named,
    // A name with type arguments that is none of the kinds below. The backend looks it up by Text
    Generic,
    Array,
    // `T?` and Nullable<T>. On a reference type it is only an annotation
    Nullable,
    List,
    Dict,
    HashSet,
    Queue,
    KeyValuePair,
    // Dictionary<K, V>.KeyCollection and .ValueCollection. Args[0] is the type before the dot
    DictKeys,
    DictValues,
    // Func and Action. Args are the parameters, and Ret is null for Action
    Func,
    // Predicate<T> is T -> bool, Comparison<T> is (T, T) -> int
    Predicate,
    Comparison,
}

// The shape of an IL type. Both backends map this to their own types, so the display name is read in one place
public sealed class IlType
{
    public IlTypeKind Kind;
    // The display name this was read from, trimmed and without `global::`
    public string Text;
    public List<IlType> Args = new List<IlType>();
    public IlType? Ret;
    // The name before `<` was written without its namespace (`List<int>`)
    public bool Short;

    public IlType(IlTypeKind kind, string text)
    {
        Kind = kind;
        Text = text;
    }

    public IlType Elem => Args[0];

    public static readonly IlType Void = new IlType(IlTypeKind.Named, "void");
    public static readonly IlType Int = new IlType(IlTypeKind.Named, "int");
    public static readonly IlType Float = new IlType(IlTypeKind.Named, "float");
    public static readonly IlType Bool = new IlType(IlTypeKind.Named, "bool");
    public static readonly IlType String = new IlType(IlTypeKind.Named, "string");
    // The type of a declaration whose symbol is missing (the program has diagnostics)
    public static readonly IlType Unknown = new IlType(IlTypeKind.Named, "?");

    // A type the backend looks up by the name of its declaration
    public static IlType Named(string name)
    {
        return new IlType(IlTypeKind.Named, name);
    }

    private static IlType Of1(IlTypeKind kind, string text, IlType arg)
    {
        var t = new IlType(kind, text);
        t.Args.Add(arg);
        return t;
    }

    // Reads a display name (IlTypes.Display). It never fails: what it does not recognize is Named or Generic
    public static IlType Read(string displayName)
    {
        string text = displayName.Trim();
        if (text.StartsWith("global::")) text = Strings.From(text, 8);
        int n = Strings.ByteLength(text);
        if (text.EndsWith("[]")) return Of1(IlTypeKind.Array, text, Read(Strings.Prefix(text, n - 2)));
        if (text.EndsWith("?")) return Of1(IlTypeKind.Nullable, text, Read(Strings.Prefix(text, n - 1)));
        if (text == "System.Action" || text == "Action") return new IlType(IlTypeKind.Func, text);
        if (text.EndsWith(">.KeyCollection")) return Of1(IlTypeKind.DictKeys, text, Read(Strings.Prefix(text, n - Strings.ByteLength(".KeyCollection"))));
        if (text.EndsWith(">.ValueCollection")) return Of1(IlTypeKind.DictValues, text, Read(Strings.Prefix(text, n - Strings.ByteLength(".ValueCollection"))));
        int lt = IndexOfByte(text, '<');
        if (lt <= 0 || !text.EndsWith(">")) return new IlType(IlTypeKind.Named, text);

        string head = Strings.Prefix(text, lt);
        var args = new List<IlType>();
        foreach (var a in SplitArgs(Sub(text, lt + 1, n - 1))) args.Add(Read(a));
        string name = head;
        bool isShort = true;
        foreach (var ns in "System.Collections.Generic. System.".Split(' '))
        {
            if (!head.StartsWith(ns)) continue;
            string rest = Strings.From(head, Strings.ByteLength(ns));
            if (NamespaceOf(rest) != ns) continue;
            name = rest;
            isShort = false;
            break;
        }
        var t = new IlType(GenericKind(name, args.Count), text);
        t.Short = isShort;
        if (t.Kind == IlTypeKind.Func && name == "Func")
        {
            t.Ret = args[args.Count - 1];
            args.RemoveAt(args.Count - 1);
        }
        t.Args = args;
        return t;
    }

    // The namespace a built-in generic type is written with
    private static string NamespaceOf(string name)
    {
        switch (name)
        {
            case "List":
            case "Dictionary":
            case "HashSet":
            case "Queue":
            case "KeyValuePair":
                return "System.Collections.Generic.";
            case "Func":
            case "Action":
            case "Predicate":
            case "Comparison":
            case "Nullable":
                return "System.";
        }
        return "";
    }

    private static IlTypeKind GenericKind(string name, int count)
    {
        switch (name)
        {
            case "List": return count == 1 ? IlTypeKind.List : IlTypeKind.Generic;
            case "Dictionary": return count == 2 ? IlTypeKind.Dict : IlTypeKind.Generic;
            case "HashSet": return count == 1 ? IlTypeKind.HashSet : IlTypeKind.Generic;
            case "Queue": return count == 1 ? IlTypeKind.Queue : IlTypeKind.Generic;
            case "KeyValuePair": return count == 2 ? IlTypeKind.KeyValuePair : IlTypeKind.Generic;
            case "Func":
            case "Action":
                return IlTypeKind.Func;
            case "Predicate": return count == 1 ? IlTypeKind.Predicate : IlTypeKind.Generic;
            case "Comparison": return count == 1 ? IlTypeKind.Comparison : IlTypeKind.Generic;
            case "Nullable": return count == 1 ? IlTypeKind.Nullable : IlTypeKind.Generic;
        }
        return IlTypeKind.Generic;
    }

    private static int IndexOfByte(string text, int c)
    {
        var u = new Utf8Bytes(text);
        for (int i = 0; i < u.Length; i++)
        {
            if (u[i] == c) return i;
        }
        return -1;
    }

    // UTF-8 byte positions [start, end)
    private static string Sub(string text, int start, int end)
    {
        return new Utf8Bytes(text).Slice(start, end - start).ToString();
    }

    // Splits "A, B<C, D>, (E, F)" at the commas outside any bracket
    private static List<string> SplitArgs(string text)
    {
        var parts = new List<string>();
        var u = new Utf8Bytes(text);
        int depth = 0;
        int start = 0;
        for (int i = 0; i < u.Length; i++)
        {
            int c = u[i];
            if (c == '<' || c == '(' || c == '[') depth++;
            else if (c == '>' || c == ')' || c == ']') depth--;
            else if (c == ',' && depth == 0)
            {
                parts.Add(Sub(text, start, i));
                start = i + 1;
            }
        }
        parts.Add(Sub(text, start, u.Length));
        return parts;
    }
}
