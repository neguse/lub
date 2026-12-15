using System.Collections.Generic;
using Tcs;
using TinySystem.Text;

namespace TcsC;

public sealed class ParameterFact
{
    public string Name;
    public CType Type;
    public IlExpr? Default;

    public ParameterFact(string name, CType type, IlExpr? dflt)
    {
        Name = name;
        Type = type;
        Default = dflt;
    }
}

public sealed class MethodFact
{
    public string ClassName;
    public string Name;
    public bool IsStatic;
    public CType ReturnType;
    public List<ParameterFact> Parameters;
    public ExMethod Metadata;
    // out parameters. In the C signature they follow Parameters as `T *`
    public List<ParameterFact> OutParameters = new List<ParameterFact>();

    public MethodFact(string className, string name, bool isStatic, CType returnType, List<ParameterFact> parameters, ExMethod metadata)
    {
        ClassName = className;
        Name = name;
        IsStatic = isStatic;
        ReturnType = returnType;
        Parameters = parameters;
        Metadata = metadata;
    }
}

public sealed class FieldFact
{
    public string ClassName;
    public string Name;
    public CType Type;
    public bool IsStatic;
    public IlBlock? Init;
    public ExField Metadata;

    public FieldFact(string className, string name, CType type, bool isStatic, IlBlock? init, ExField metadata)
    {
        ClassName = className;
        Name = name;
        Type = type;
        IsStatic = isStatic;
        Init = init;
        Metadata = metadata;
    }
}

// The identities of what the C backend makes itself and the export does not have: the struct of Utf8Bytes, the struct of each KeyValuePair, and what stands for a missing entry.
// They are made by the identities of the export's session, in a namespace no declaration can name, so none is the identity of an entity of the program.
// Each is labeled with the name the C writes for it, so the emitter reads it as it reads an entry of the export
public sealed class MadeIds
{
    private readonly Identity _ids;
    private readonly Labels _labels;
    private readonly EntityId _space;
    // What stands for an entry an internal error found missing. The conversion has failed by then, so its name ("") reaches no output
    public readonly EntityId Missing;

    public MadeIds(ExportResult program)
    {
        _ids = program.Ids;
        _labels = program.Labels;
        _space = _ids.Namespace(null, "<c>");
        Missing = Type("");
    }

    public EntityId Type(string name)
    {
        var id = _ids.Type(_space, name, 0);
        _labels.Type(id, name, name);
        return id;
    }

    public EntityId Member(EntityId owner, string name)
    {
        var id = _ids.Field(owner, name);
        _labels.Member(id, _labels.Name(owner), name);
        return id;
    }
}

// Maps IL export metadata to backend types. The only input is ExportResult
public sealed class ContractFacts
{
    public Dictionary<string, ExClass> Classes = new Dictionary<string, ExClass>();
    public Dictionary<string, ExStruct> Structs = new Dictionary<string, ExStruct>();
    // The structs of the KeyValuePairs (Pair), also in Structs
    public List<ExStruct> Pairs = new List<ExStruct>();
    private Dictionary<string, ExEnum> _enums = new Dictionary<string, ExEnum>();
    private Dictionary<string, MethodFact> _methods = new Dictionary<string, MethodFact>();
    private Dictionary<string, FieldFact> _fields = new Dictionary<string, FieldFact>();

    private readonly Labels _labels;
    private readonly MadeIds _made;
    private readonly CFail _fail;

    public ContractFacts(ExportResult program, MadeIds made, CFail fail)
    {
        _labels = program.Labels;
        _made = made;
        _fail = fail;
        foreach (var cls in program.Classes)
        {
            if (Classes.ContainsKey(_labels.Name(cls.Id))) _fail.Internal("duplicate class: " + _labels.Name(cls.Id));
            else Classes[_labels.Name(cls.Id)] = cls;
        }
        foreach (var st in program.Structs)
        {
            if (Structs.ContainsKey(_labels.Name(st.Id))) _fail.Internal("duplicate struct: " + _labels.Name(st.Id));
            else Structs[_labels.Name(st.Id)] = st;
        }
        foreach (var e in program.EnumTypes)
        {
            if (_enums.ContainsKey(_labels.Name(e.Id))) _fail.Internal("duplicate enum: " + _labels.Name(e.Id));
            else _enums[_labels.Name(e.Id)] = e;
        }

        foreach (var cls in program.Classes)
        {
            foreach (var field in cls.Fields)
            {
                var fact = new FieldFact(_labels.Name(cls.Id), _labels.Name(field.Id), Map(field.Type), field.IsStatic, field.Init, field);
                string key = Pair(_labels.Name(cls.Id), _labels.Name(field.Id));
                if (_fields.ContainsKey(key)) _fail.Internal("duplicate field: " + _labels.Name(cls.Id) + "." + _labels.Name(field.Id));
                else _fields[key] = fact;
            }
            RegisterMethods(_labels.Name(cls.Id), cls.Methods);
        }
        // struct members go in the same table too (looked up by type name)
        foreach (var st in program.Structs)
        {
            RegisterMethods(_labels.Name(st.Id), st.Methods);
            foreach (var field in st.StaticFields)
            {
                string key = Pair(_labels.Name(st.Id), _labels.Name(field.Id));
                if (_fields.ContainsKey(key)) _fail.Internal("duplicate field: " + _labels.Name(st.Id) + "." + _labels.Name(field.Id));
                else _fields[key] = new FieldFact(_labels.Name(st.Id), _labels.Name(field.Id), Map(field.Type), true, field.Init, field);
            }
        }
    }

    private static string Pair(string a, string b) => a + "\n" + b;

    private void RegisterMethods(string owner, List<ExMethod> methods)
    {
        foreach (var method in methods)
        {
            if (method.Parameters.Count != method.ParameterTypes.Count)
            {
                _fail.Internal("method parameter metadata mismatch: " + owner + "." + _labels.Name(method.Id));
                continue;
            }
            var parameters = ParameterFacts(method.Parameters, method.ParameterTypes, method.ParameterDefaults);
            var ins = new List<ParameterFact>();
            var outs = new List<ParameterFact>();
            foreach (var p in parameters)
            {
                if (method.OutParameters.Contains(p.Name)) outs.Add(p);
                else ins.Add(p);
            }
            var fact = new MethodFact(owner, _labels.Name(method.Id), method.IsStatic, Map(method.ReturnType), ins, method);
            fact.OutParameters = outs;
            string key = Pair(owner, _labels.Name(method.Id));
            if (_methods.ContainsKey(key)) _fail.Internal("method overloads are not supported: " + owner + "." + _labels.Name(method.Id));
            else _methods[key] = fact;
        }
    }

    // Parameter name / type / default value when omitted (the caller fills omitted trailing arguments with default values)
    public List<ParameterFact> ParameterFacts(List<string> names, List<IlType> types, List<IlExpr?> defaults)
    {
        var list = new List<ParameterFact>();
        for (int i = 0; i < names.Count; i++)
            list.Add(new ParameterFact(names[i], Map(types[i]), i < defaults.Count ? defaults[i] : null));
        return list;
    }

    public MethodFact Method(string cls, string name)
    {
        MethodFact? fact;
        if (_methods.TryGetValue(Pair(cls, name), out fact)) return fact;
        _fail.Internal("unknown method: " + cls + "." + name);
        return new MethodFact(cls, name, true, CType.Void, new List<ParameterFact>(), new ExMethod(_made.Missing));
    }

    public bool HasMethod(string cls, string name) => _methods.ContainsKey(Pair(cls, name));

    public FieldFact Field(string cls, string name)
    {
        FieldFact? fact;
        if (_fields.TryGetValue(Pair(cls, name), out fact)) return fact;
        _fail.Internal("unknown field: " + cls + "." + name);
        return new FieldFact(cls, name, CType.Void, false, null, new ExField(_made.Missing, IlType.Void, false, null, null));
    }

    // UTF-8 byte positions [start, end)
    public static string Sub(string text, int start, int end) => new Utf8Bytes(text).Slice(start, end - start).ToString();

    public static int Len(string text) => new Utf8Bytes(text).Length;

    public static int IndexOfByte(string text, int c)
    {
        var u = new Utf8Bytes(text);
        for (int i = 0; i < u.Length; i++)
        {
            if (u[i] == c) return i;
        }
        return -1;
    }

    // Map that leaves no error on failure
    public CType? TryMap(IlType type)
    {
        string saved = _fail.Error;
        _fail.Error = "";
        var t = Map(type);
        bool failed = _fail.Failed;
        _fail.Error = saved;
        return failed ? null : t;
    }

    public CType Map(IlType t)
    {
        switch (t.Kind)
        {
            case IlTypeKind.Void: return CType.Void;
            // char is an integer code unit (il-spec §3), and byte is the result of indexing Utf8Bytes
            // Every integer type runs as one 32 bit integer (the checks keep the values each type can hold in it)
            case IlTypeKind.Int:
            case IlTypeKind.Char:
            case IlTypeKind.Byte:
            case IlTypeKind.UInt:
            case IlTypeKind.Short:
            case IlTypeKind.UShort:
            case IlTypeKind.SByte:
                return CType.I32;
            case IlTypeKind.Float: return CType.F32;
            case IlTypeKind.Bool: return CType.Bool;
            case IlTypeKind.String: return CType.String;
            case IlTypeKind.Object: return CType.Object;
            case IlTypeKind.Random: return CType.Random;
            case IlTypeKind.Utf8Bytes: return CType.Utf8Bytes;
            case IlTypeKind.Class:
            case IlTypeKind.Interface:
                if (Classes.ContainsKey(_labels.Name(t.Def!))) return CType.Ref(_labels.Name(t.Def!));
                _fail.Internal("no entry for the type " + _labels.Name(t.Def!));
                return CType.Void;
            case IlTypeKind.Struct:
                if (Structs.ContainsKey(_labels.Name(t.Def!))) return CType.Struct(_labels.Name(t.Def!));
                _fail.Internal("no entry for the type " + _labels.Name(t.Def!));
                return CType.Void;
            // enums are integer constants (C type i32; stringification is IL String.FormatEnum)
            case IlTypeKind.Enum:
                if (_enums.ContainsKey(_labels.Name(t.Def!))) return CType.I32;
                _fail.Internal("no entry for the type " + _labels.Name(t.Def!));
                return CType.Void;
            case IlTypeKind.Array: return CType.Array(Map(t.Elem));
            // Nullable<T>: T? for value types; for reference types such as `string?`, the reference itself
            case IlTypeKind.Nullable: return MakeNullable(Map(t.Elem));
            case IlTypeKind.Func:
                {
                    var ps = new List<CType>();
                    foreach (var a in t.Args) ps.Add(Map(a));
                    return CType.Closure(t.Ret != null ? Map(t.Ret) : CType.Void, ps);
                }
            // Dictionary Keys / Values are copies as key / value Lists in C as well (Dict.Keys / Values)
            case IlTypeKind.DictKeys:
            case IlTypeKind.DictValues:
                {
                    var dict = Map(t.Elem);
                    if (dict.Kind == CTypeKind.Dict) return CType.List(t.Kind == IlTypeKind.DictKeys ? dict.KeyType! : dict.Element!);
                    break;
                }
            case IlTypeKind.Dict:
                {
                    var key = Map(t.Args[0]);
                    if (!IsDictKey(key))
                    {
                        _fail.Internal("Dictionary key type not supported: " + IlType.Text(t, _labels));
                        return CType.Void;
                    }
                    return CType.Dict(key, Map(t.Args[1]));
                }
            case IlTypeKind.HashSet:
                {
                    var element = Map(t.Elem);
                    if (!IsDictKey(element))
                    {
                        _fail.Internal("HashSet element type not supported: " + IlType.Text(t, _labels));
                        return CType.Void;
                    }
                    return CType.HashSet(element);
                }
            case IlTypeKind.Queue:
                return CType.Queue(Map(t.Elem));
            case IlTypeKind.List: return CType.List(Map(t.Elem));
            case IlTypeKind.KeyValuePair: return Pair(t);
        }
        // What C does not have: an interface of the host, and what is outside the subset
        _fail.Internal("unsupported IL type: " + IlType.Text(t, _labels));
        return CType.Void;
    }

    // Types usable as Dictionary keys and HashSet elements: int / string / class
    public bool IsDictKey(CType key)
    {
        return key.Kind == CTypeKind.I32 || key.Kind == CTypeKind.Bool || key.Kind == CTypeKind.String || key.Kind == CTypeKind.Ref;
    }

    // Key kind for tcs_dict_new and tcs_hashset_new (TCS_KEY_* of runtime/containers): 0 = i32, 1 = string (content), 2 = an external data class holding a host handle (host_value), 3 = a user class (reference identity)
    public string KeyKind(CType key)
    {
        if (key.Kind == CTypeKind.String) return "1";
        if (key.Kind == CTypeKind.Ref) return IsExternalClass(key.Name!) ? "2" : "3";
        return "0";
    }

    // Whether it is itself an external data class declared by a --ref stub (ancestors are not checked)
    public bool IsDeclaredExternal(string name) => Classes[name].IsExternal;

    private bool IsExternalClass(string name)
    {
        string? cur = name;
        while (cur != null)
        {
            if (Classes[cur].IsExternal) return true;
            cur = BaseName(Classes[cur]);
        }
        return false;
    }

    // The name of the entry of the base class of cls (null when it has none)
    public string? BaseName(ExClass cls) => cls.Base != null ? _labels.Name(cls.Base) : null;

    // A KeyValuePair is a C struct of its key and its value: the same kind of C value as a struct of the program (GC layout, T?, cells, List elements, parameters).
    // There is one struct for each pair of C types (two IL types that differ only in the `?` of a reference are one C type), made where the type is first mapped.
    // The name holds the keys of the C types, whose `:` no type of the program has in its name. Pairs keeps the order they were made in: the struct of a pair
    // comes after the structs of its key and its value
    private CType Pair(IlType t)
    {
        var key = Map(t.Args[0]);
        var value = Map(t.Args[1]);
        var name = "System.Collections.Generic.KeyValuePair<" + key.Key + ", " + value.Key + ">";
        if (!Structs.ContainsKey(name))
        {
            var st = new ExStruct(_made.Type(name));
            st.Fields.Add(new ExField(_made.Member(st.Id, "Key"), t.Args[0], false, null, null));
            st.Fields.Add(new ExField(_made.Member(st.Id, "Value"), t.Args[1], false, null, null));
            st.LayoutHash = "0";
            Structs[name] = st;
            Pairs.Add(st);
        }
        return CType.Struct(name);
    }

    private static CType MakeNullable(CType element)
    {
        if (element.Kind == CTypeKind.I32 || element.Kind == CTypeKind.F32 || element.Kind == CTypeKind.Bool || element.Kind == CTypeKind.StructVal)
            return CType.Nullable(element);
        // ? on a reference type is only an annotation
        return element;
    }


    /// <summary>The enum metadata for a name String.FormatEnum gives (the name of its entry). null if there is none.</summary>
    public ExEnum? EnumInfo(string name)
    {
        ExEnum? info;
        return _enums.TryGetValue(name, out info) ? info : null;
    }

    public CType StructField(string structName, string fieldName)
    {
        ExStruct? st;
        if (!Structs.TryGetValue(structName, out st))
        {
            _fail.Internal("unknown struct: " + structName);
            return CType.Void;
        }
        foreach (var f in st.Fields)
        {
            if (_labels.Name(f.Id) == fieldName) return Map(f.Type);
        }
        _fail.Internal("unknown struct field: " + structName + "." + fieldName);
        return CType.Void;
    }
}
