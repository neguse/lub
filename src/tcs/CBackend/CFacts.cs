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
    public IlExpr? Init;
    public ExField Metadata;

    public FieldFact(string className, string name, CType type, bool isStatic, IlExpr? init, ExField metadata)
    {
        ClassName = className;
        Name = name;
        Type = type;
        IsStatic = isStatic;
        Init = init;
        Metadata = metadata;
    }
}

// Maps IL export metadata to backend types. The only input is ExportResult
public sealed class ContractFacts
{
    public Dictionary<string, ExClass> Classes = new Dictionary<string, ExClass>();
    public Dictionary<string, ExStruct> Structs = new Dictionary<string, ExStruct>();
    private Dictionary<string, ExEnum> _enums = new Dictionary<string, ExEnum>();
    // C# display name (`A.Color`) → IL type name (`A_Color`). IL type strings are display names
    private Dictionary<string, string> _typeAliases = new Dictionary<string, string>();
    private Dictionary<string, MethodFact> _methods = new Dictionary<string, MethodFact>();
    private Dictionary<string, FieldFact> _fields = new Dictionary<string, FieldFact>();

    public ContractFacts(ExportResult program)
    {
        foreach (var cls in program.Classes)
        {
            if (Classes.ContainsKey(cls.Name)) CFail.Report("duplicate class: " + cls.Name);
            else Classes[cls.Name] = cls;
        }
        foreach (var st in program.Structs)
        {
            if (Structs.ContainsKey(st.Name)) CFail.Report("duplicate struct: " + st.Name);
            else Structs[st.Name] = st;
        }
        foreach (var e in program.EnumTypes)
        {
            if (_enums.ContainsKey(e.Name)) CFail.Report("duplicate enum: " + e.Name);
            else _enums[e.Name] = e;
        }
        foreach (var c in program.Classes) Alias(c.DisplayName, c.Name);
        foreach (var s in program.Structs) Alias(s.DisplayName, s.Name);
        foreach (var e in program.EnumTypes) Alias(e.DisplayName, e.Name);

        foreach (var cls in program.Classes)
        {
            foreach (var field in cls.Fields)
            {
                var fact = new FieldFact(cls.Name, field.Name, MapType(field.Type), field.IsStatic, field.Init, field);
                string key = Pair(cls.Name, field.Name);
                if (_fields.ContainsKey(key)) CFail.Report("duplicate field: " + cls.Name + "." + field.Name);
                else _fields[key] = fact;
            }
            RegisterMethods(cls.Name, cls.Methods);
        }
        // struct members go in the same table too (looked up by type name)
        foreach (var st in program.Structs)
        {
            RegisterMethods(st.Name, st.Methods);
            foreach (var field in st.StaticFields)
            {
                string key = Pair(st.Name, field.Name);
                if (_fields.ContainsKey(key)) CFail.Report("duplicate field: " + st.Name + "." + field.Name);
                else _fields[key] = new FieldFact(st.Name, field.Name, MapType(field.Type), true, field.Init, field);
            }
        }
    }

    private void Alias(string? display, string name)
    {
        if (display != null && display != name) _typeAliases[display] = name;
    }

    private static string Pair(string a, string b) => a + "\n" + b;

    private void RegisterMethods(string owner, List<ExMethod> methods)
    {
        foreach (var method in methods)
        {
            if (method.Parameters.Count != method.ParameterTypes.Count)
            {
                CFail.Report("method parameter metadata mismatch: " + owner + "." + method.Name);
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
            var fact = new MethodFact(owner, method.Name, method.IsStatic, MapType(method.ReturnType), ins, method);
            fact.OutParameters = outs;
            string key = Pair(owner, method.Name);
            if (_methods.ContainsKey(key)) CFail.Report("method overloads are not supported: " + owner + "." + method.Name);
            else _methods[key] = fact;
        }
    }

    // Parameter name / type / default value when omitted (the caller fills omitted trailing arguments with default values)
    public List<ParameterFact> ParameterFacts(List<string> names, List<string> types, List<IlExpr?> defaults)
    {
        var list = new List<ParameterFact>();
        for (int i = 0; i < names.Count; i++)
            list.Add(new ParameterFact(names[i], MapType(types[i]), i < defaults.Count ? defaults[i] : null));
        return list;
    }

    public MethodFact Method(string cls, string name)
    {
        MethodFact? fact;
        if (_methods.TryGetValue(Pair(cls, name), out fact)) return fact;
        CFail.Report("unknown method: " + cls + "." + name);
        return new MethodFact(cls, name, true, CType.Void, new List<ParameterFact>(), new ExMethod());
    }

    public bool HasMethod(string cls, string name) => _methods.ContainsKey(Pair(cls, name));

    public FieldFact Field(string cls, string name)
    {
        FieldFact? fact;
        if (_fields.TryGetValue(Pair(cls, name), out fact)) return fact;
        CFail.Report("unknown field: " + cls + "." + name);
        return new FieldFact(cls, name, CType.Void, false, null, new ExField(name, "void", false, null, null));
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

    // MapType that leaves no error on failure
    public CType? TryMapType(string displayName)
    {
        string saved = CFail.Error;
        CFail.Error = "";
        var t = MapType(displayName);
        bool failed = CFail.Failed;
        CFail.Error = saved;
        return failed ? null : t;
    }

    public CType MapType(string displayName) => Map(IlType.Read(displayName));

    public CType Map(IlType t)
    {
        switch (t.Kind)
        {
            case IlTypeKind.Array: return CType.Array(Map(t.Elem));
            // Nullable<T>: T? for value types; for reference types such as `string?`, the reference itself
            case IlTypeKind.Nullable: return MakeNullable(Map(t.Elem));
            case IlTypeKind.Func:
                {
                    var ps = new List<CType>();
                    foreach (var a in t.Args) ps.Add(Map(a));
                    return CType.Closure(t.Ret != null ? Map(t.Ret) : CType.Void, ps);
                }
            // Predicate<T> / Comparison<T> are the same closures as Func<T, bool> / Func<T, T, int> (arguments to List.FindIndex / Sort etc.)
            case IlTypeKind.Predicate:
            case IlTypeKind.Comparison:
                {
                    var arg = Map(t.Elem);
                    var ps = new List<CType>();
                    ps.Add(arg);
                    if (t.Kind == IlTypeKind.Predicate) return CType.Closure(CType.Bool, ps);
                    ps.Add(arg);
                    return CType.Closure(CType.I32, ps);
                }
            // Dictionary Keys / Values are copies as key / value Lists in C as well (Dict.Keys / Values)
            case IlTypeKind.DictKeys:
            case IlTypeKind.DictValues:
                {
                    var dict = Map(t.Elem);
                    if (dict.Kind == CTypeKind.Dict) return CType.List(t.Kind == IlTypeKind.DictKeys ? dict.KeyType! : dict.Element!);
                    return MapNamed(t.Text);
                }
            case IlTypeKind.Dict:
                {
                    var key = Map(t.Args[0]);
                    if (!IsDictKey(key))
                    {
                        CFail.Report("Dictionary key type not supported: " + t.Text);
                        return CType.Void;
                    }
                    return CType.Dict(key, Map(t.Args[1]));
                }
            case IlTypeKind.HashSet:
                {
                    // Without the namespace it is a user type
                    if (t.Short) return MapNamed(t.Text);
                    var element = Map(t.Elem);
                    if (!IsDictKey(element))
                    {
                        CFail.Report("HashSet element type not supported: " + t.Text);
                        return CType.Void;
                    }
                    return CType.HashSet(element);
                }
            case IlTypeKind.Queue:
                if (t.Short) return MapNamed(t.Text);
                return CType.Queue(Map(t.Elem));
            case IlTypeKind.List: return CType.List(Map(t.Elem));
        }
        return MapNamed(t.Text);
    }

    // A type that is looked up by its name: built-in types, enums, and user types
    private CType MapNamed(string text)
    {
        // For user type display names (a class named `@float`), user classes and structs are looked up before the built-in type with the same spelling (float)
        string aliased = IlTypeName(text);
        if (aliased != text)
        {
            if (Classes.ContainsKey(aliased)) return CType.Ref(aliased);
            if (Structs.ContainsKey(aliased)) return CType.Struct(aliased);
        }
        text = aliased;
        switch (text)
        {
            case "void": return CType.Void;
            case "int":
            case "System.Int32":
                return CType.I32;
            case "float":
            case "System.Single":
                return CType.F32;
            case "bool":
            case "System.Boolean":
                return CType.Bool;
            case "string":
            case "System.String":
                return CType.String;
            case "object":
            case "System.Object":
                return CType.Object;
            // char is an integer code unit (il-spec §3)
            case "char":
            case "System.Char":
                return CType.I32;
            // Result of indexing Utf8Bytes. Expressions that would truncate are stopped by TCS1001 ByteNarrowing
            case "byte":
            case "System.Byte":
                return CType.I32;
        }
        // enums are integer constants (C type i32; stringification is IL String.FormatEnum)
        if (_enums.ContainsKey(text)) return CType.I32;
        // Instance of TinySystem.Random (a user class Random is a different thing)
        if (text == "TinySystem.Random") return CType.Random;
        if (text == "Random" && !Classes.ContainsKey("Random")) return CType.Random;
        if (text == "TinySystem.Text.Utf8Bytes") return CType.Utf8Bytes;
        if (text == "Utf8Bytes" && !Classes.ContainsKey("Utf8Bytes") && !Structs.ContainsKey("Utf8Bytes")) return CType.Utf8Bytes;
        if (Classes.ContainsKey(text)) return CType.Ref(text);
        if (Structs.ContainsKey(text)) return CType.Struct(text);
        CFail.Report("unsupported IL type: " + text);
        return CType.Void;
    }

    // Map a C# display name to an IL type name (types with the same name in another namespace use the qualified name)
    public string IlTypeName(string displayName)
    {
        string? name;
        if (_typeAliases.TryGetValue(displayName, out name)) return name;
        return displayName;
    }

    // Types usable as Dictionary keys and HashSet elements: int / string / class
    public bool IsDictKey(CType key)
    {
        return key.Kind == CTypeKind.I32 || key.Kind == CTypeKind.String || key.Kind == CTypeKind.Ref;
    }

    // Key kind for tcs_dict_new and tcs_hashset_new: 0 = i32, 1 = string (content), 2 = an external data class holding a host handle (host_value), 3 = a user class (reference identity)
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
            cur = Classes[cur].BaseName;
        }
        return false;
    }

    private static CType MakeNullable(CType element)
    {
        if (element.Kind == CTypeKind.I32 || element.Kind == CTypeKind.F32 || element.Kind == CTypeKind.Bool || element.Kind == CTypeKind.StructVal)
            return CType.Nullable(element);
        // ? on a reference type is only an annotation
        return element;
    }

    public bool IsEnum(string name) => _enums.ContainsKey(name);

    /// <summary>The enum metadata for a name String.FormatEnum gives (the name of its entry). null if there is none.</summary>
    public ExEnum? EnumInfo(string name)
    {
        ExEnum? info;
        return _enums.TryGetValue(name, out info) ? info : null;
    }

    public bool TryEnumConstant(string enumName, string member, out int value)
    {
        value = 0;
        ExEnum? info;
        if (!_enums.TryGetValue(enumName, out info)) return false;
        for (int i = 0; i < info.MemberNames.Count; i++)
        {
            if (info.MemberNames[i] == member)
            {
                value = info.MemberValues[i];
                return true;
            }
        }
        CFail.Report("unknown enum member: " + enumName + "." + member);
        return false;
    }

    public CType StructField(string structName, string fieldName)
    {
        ExStruct? st;
        if (!Structs.TryGetValue(structName, out st))
        {
            CFail.Report("unknown struct: " + structName);
            return CType.Void;
        }
        foreach (var f in st.Fields)
        {
            if (f.Name == fieldName) return MapType(f.Type);
        }
        CFail.Report("unknown struct field: " + structName + "." + fieldName);
        return CType.Void;
    }
}
