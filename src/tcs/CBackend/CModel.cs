using System.Collections.Generic;
using Tcs;
using TinySystem.Text;

namespace TcsC;

// Types and names of the tcs C backend (IL → C, a port of the C# version in the old tcs2c/).
// The subset has no exceptions, so a CFail records the first error of one conversion, and the caller continues with a default value.
// Output is used only when there is no error. A conversion makes its own CFail, so two conversions in a process do not see each other's error

public sealed class CFail
{
    public string Error = "";

    // What an emitter cannot write for a program the compiler accepts: a limit of the output (the number of types, of functions, of registers, the reach of a jump,
    // the depth of a struct), or an entry or an export the command names that the program does not have. It is about this output, not about the IL:
    // every IL that passes the checks has C and VM code
    public void Limit(string message)
    {
        if (Error == "") Error = message;
    }

    // An IL that the checks of the IL (IlTypeCheck, IlOrderCheck, the rules of the built-in calls) do not let through, or an entry the export does not have:
    // a bug of the compiler, not something about the program
    public void Internal(string message)
    {
        if (Error == "") Error = "internal: " + message;
    }

    public bool Failed => Error != "";

    // The text a type or a name that C does not have is written as. It is not C, and the emitter stops when its output has it:
    // the parts that make names are shared by every conversion and hold no record of their own
    public const string Unsupported = "@@unsupported@@";
}

public enum CTypeKind
{
    Void,
    I32,
    F32,
    Bool,
    String,
    Ref,
    Array,
    List,
    Queue,
    HashSet,
    Null,
    Dict,
    Kvp,
    Closure,
    StructVal,
    Nullable,
    Random,
    Object,
}

// Type of a C value. Structural equality compares Key (the canonical string of the type) (Same)
public sealed class CType
{
    public CTypeKind Kind;
    public string? Name;
    public CType? Element;
    public CType? KeyType;
    public List<CType>? Parameters;
    public string Key;

    public CType(CTypeKind kind, string? name, CType? element, CType? keyType, List<CType>? parameters)
    {
        Kind = kind;
        Name = name;
        Element = element;
        KeyType = keyType;
        Parameters = parameters;
        var parts = new List<string>();
        parts.Add(KindName(kind));
        if (name != null) parts.Add(":" + name);
        if (element != null) parts.Add("<" + element.Key + ">");
        if (keyType != null) parts.Add("{" + keyType.Key + "}");
        if (parameters != null)
        {
            parts.Add("(");
            foreach (var p in parameters) parts.Add(p.Key + ";");
            parts.Add(")");
        }
        Key = string.Join("", parts);
    }

    public static readonly CType Void = new CType(CTypeKind.Void, null, null, null, null);
    public static readonly CType I32 = new CType(CTypeKind.I32, null, null, null, null);
    public static readonly CType F32 = new CType(CTypeKind.F32, null, null, null, null);
    public static readonly CType Bool = new CType(CTypeKind.Bool, null, null, null, null);
    public static readonly CType String = new CType(CTypeKind.String, null, null, null, null);
    public static readonly CType Null = new CType(CTypeKind.Null, null, null, null, null);
    // Instance of TinySystem.Random (the runtime TcsRandom, a GC object)
    public static readonly CType Random = new CType(CTypeKind.Random, null, null, null, null);
    // TinySystem.Text.Utf8Bytes. A value of the struct CEmitter adds (string, start position, length)
    public const string Utf8BytesStruct = "TinySystem.Text.Utf8Bytes";
    public static readonly CType Utf8Bytes = new CType(CTypeKind.StructVal, Utf8BytesStruct, null, null, null);
    // `object`: reference types as is, int / float / bool are boxed (TcsBox). Casts are checked with the runtime type tag (type_id in the GC header)
    public static readonly CType Object = new CType(CTypeKind.Object, null, null, null, null);

    public static CType Ref(string name) => new CType(CTypeKind.Ref, name, null, null, null);
    // Data struct. A plain value type in C (no pointer)
    public static CType Struct(string name) => new CType(CTypeKind.StructVal, name, null, null, null);
    public static CType Array(CType element) => new CType(CTypeKind.Array, null, element, null, null);
    public static CType List(CType? element) => new CType(CTypeKind.List, null, element, null, null);
    public static CType Queue(CType element) => new CType(CTypeKind.Queue, null, element, null, null);
    public static CType HashSet(CType element) => new CType(CTypeKind.HashSet, null, element, null, null);
    public static CType Dict(CType key, CType value) => new CType(CTypeKind.Dict, null, value, key, null);
    public static CType Kvp(CType key, CType value) => new CType(CTypeKind.Kvp, null, value, key, null);
    // Function value. Element = return type (may be void), Parameters = parameter types
    public static CType Closure(CType ret, List<CType> parameters) => new CType(CTypeKind.Closure, null, ret, null, parameters);
    // Nullable<T> (value types only). In C, { bool has; T v; }
    public static CType Nullable(CType element) => new CType(CTypeKind.Nullable, null, element, null, null);

    public static bool Same(CType? a, CType? b)
    {
        if (a == null || b == null) return a == null && b == null;
        return a.Key == b.Key;
    }

    public bool IsNullableValue => Kind == CTypeKind.Nullable;

    public string CName
    {
        get
        {
            switch (Kind)
            {
                case CTypeKind.Void: return "void";
                case CTypeKind.I32: return "int32_t";
                case CTypeKind.F32: return "float";
                case CTypeKind.Bool: return "bool";
                case CTypeKind.String: return "TcsString *";
                case CTypeKind.Ref: return Names.CType(Name!) + " *";
                case CTypeKind.StructVal: return Names.CType(Name!);
                case CTypeKind.Array: return "TcsArray *";
                case CTypeKind.List: return "TcsList *";
                case CTypeKind.Queue: return "TcsQueue *";
                case CTypeKind.HashSet: return "TcsHashSet *";
                case CTypeKind.Dict: return "TcsDict *";
                case CTypeKind.Closure: return "TcsClosure *";
                case CTypeKind.Random: return "TcsRandom *";
                case CTypeKind.Object: return "void *";
                case CTypeKind.Nullable:
                    switch (Element!.Kind)
                    {
                        case CTypeKind.I32: return "TcsOptI32";
                        case CTypeKind.F32: return "TcsOptF32";
                        case CTypeKind.Bool: return "TcsOptBool";
                        case CTypeKind.StructVal: return Names.COptional(Element.Name!);
                    }
                    return CFail.Unsupported;
            }
            return CFail.Unsupported;
        }
    }

    public string ElementCName
    {
        get
        {
            if ((Kind == CTypeKind.Array || Kind == CTypeKind.List || Kind == CTypeKind.Queue) && Element != null) return Element.CName;
            return CFail.Unsupported;
        }
    }

    public bool CanAssignFrom(CType source)
    {
        if (Same(this, source)) return true;
        if (Kind == CTypeKind.F32 && source.Kind == CTypeKind.I32) return true;
        if (Kind == CTypeKind.Object && (source.IsNullable || source.Kind == CTypeKind.I32 || source.Kind == CTypeKind.F32 || source.Kind == CTypeKind.Bool)) return true;
        if (Kind == CTypeKind.Nullable && (source.Kind == CTypeKind.Null || Element!.CanAssignFrom(source))) return true;
        if (IsNullable && source.Kind == CTypeKind.Null) return true;
        if (Kind == CTypeKind.List && source.Kind == CTypeKind.List && (Element == null || source.Element == null || Same(Element, source.Element))) return true;
        if (Kind == CTypeKind.Dict && source.Kind == CTypeKind.Dict && Same(Element, source.Element) && Same(KeyType, source.KeyType)) return true;
        if (Kind == CTypeKind.Closure && source.Kind == CTypeKind.Closure && Same(Element, source.Element) && Parameters!.Count == source.Parameters!.Count)
        {
            for (int i = 0; i < Parameters.Count; i++)
            {
                if (!Same(Parameters[i], source.Parameters[i])) return false;
            }
            return true;
        }
        return false;
    }

    public bool IsNullable => Kind == CTypeKind.String || Kind == CTypeKind.Ref || Kind == CTypeKind.Array || Kind == CTypeKind.List
        || Kind == CTypeKind.Queue || Kind == CTypeKind.HashSet || Kind == CTypeKind.Dict || Kind == CTypeKind.Closure
        || Kind == CTypeKind.Random || Kind == CTypeKind.Object;

    // Notation in error messages (CType.ToString in the C# version)
    public string Display()
    {
        switch (Kind)
        {
            case CTypeKind.Ref: return "ref " + Name;
            case CTypeKind.StructVal: return "struct " + Name;
            case CTypeKind.Nullable: return Element!.Display() + "?";
            case CTypeKind.Array: return Element!.Display() + "[]";
            case CTypeKind.List: return "list<" + (Element != null ? Element.Display() : "?") + ">";
            case CTypeKind.Queue: return "queue<" + Element!.Display() + ">";
            case CTypeKind.HashSet: return "hashset<" + Element!.Display() + ">";
            case CTypeKind.String: return "string";
            case CTypeKind.Null: return "null";
        }
        return KindName(Kind).ToLower();
    }

    public static string KindName(CTypeKind kind)
    {
        switch (kind)
        {
            case CTypeKind.Void: return "Void";
            case CTypeKind.I32: return "I32";
            case CTypeKind.F32: return "F32";
            case CTypeKind.Bool: return "Bool";
            case CTypeKind.String: return "String";
            case CTypeKind.Ref: return "Ref";
            case CTypeKind.Array: return "Array";
            case CTypeKind.List: return "List";
            case CTypeKind.Queue: return "Queue";
            case CTypeKind.HashSet: return "HashSet";
            case CTypeKind.Null: return "Null";
            case CTypeKind.Dict: return "Dict";
            case CTypeKind.Kvp: return "Kvp";
            case CTypeKind.Closure: return "Closure";
            case CTypeKind.StructVal: return "StructVal";
            case CTypeKind.Nullable: return "Nullable";
            case CTypeKind.Random: return "Random";
        }
        return "Object";
    }
}

public static class Constants
{
    public static string I32(int value)
    {
        if (value == int.MinValue) return "INT32_MIN";
        if (value < 0) return "-INT32_C(" + (-value) + ")";
        return "INT32_C(" + value + ")";
    }

    public static string F32(float value) => F32Bits(Tcs.Floats.Bits(value));

    // f32 constant from a binary32 bit pattern (in Floats.Bits form)
    public static string F32Bits(int bits) => "tcs_f32(UINT32_C(0x" + Hex8(bits) + "))";

    public static string Hex8(int bits)
    {
        string digits = "0123456789abcdef";
        var parts = new List<string>();
        for (int shift = 28; shift >= 0; shift -= 4)
        {
            int d = bits >> shift & 15;
            parts.Add(new Utf8Bytes(digits).Slice(d, 1).ToString());
        }
        return string.Join("", parts);
    }
}
