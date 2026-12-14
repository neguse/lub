using System.Collections.Generic;
using Tcs;

namespace LubGen;

// API surface read from cs-lib/lub_stub.cs.
// Names hold both the C# name (neutral notation) and the snake_case name derived by the tcs naming rules (HostName; used for the C name, the tcs VM host name, and the API docs).
// CHeader derives the C names and types by rule.

public enum LubTypeKind
{
    Void,
    Int,
    Double,
    Bool,
    String,
    Enum,
    Handle,
    Keyed,
    View,
    Record,
    List,
    Array,
    Func,
    Native,
    // struct record (passed by value in the C layout)
    Struct,
}

/// <summary>Type in the stub.
/// Name is "Gfx.LoadAction" for an enum, and the class name for a class.
/// List / Array use Elem, Func uses FuncParams and FuncReturn.
/// </summary>
public sealed class TypeRef
{
    public LubTypeKind Kind;
    public string Name;
    public bool Nullable;
    public TypeRef? Elem;
    public List<TypeRef>? FuncParams;
    public TypeRef? FuncReturn;

    public TypeRef(LubTypeKind kind, string name, bool nullable, TypeRef? elem, List<TypeRef>? funcParams, TypeRef? funcReturn)
    {
        Kind = kind;
        Name = name;
        Nullable = nullable;
        Elem = elem;
        FuncParams = funcParams;
        FuncReturn = funcReturn;
    }

    public static TypeRef VoidType = new TypeRef(LubTypeKind.Void, "void", false, null, null, null);

    public static TypeRef Of(LubTypeKind kind, string name) => new TypeRef(kind, name, false, null, null, null);

    public TypeRef AsNullable() => new TypeRef(Kind, Name, true, Elem, FuncParams, FuncReturn);

    public bool IsScalar => Kind == LubTypeKind.Int || Kind == LubTypeKind.Double || Kind == LubTypeKind.Bool || Kind == LubTypeKind.Enum;

    // Types that can be placed in fields of a struct record (int / float / bool / enum, and struct records made only of those)
    public bool IsBlittable => !Nullable && (IsScalar || Kind == LubTypeKind.Struct);

    public override string ToString()
    {
        string q = Nullable ? "?" : "";
        if (Kind == LubTypeKind.List) return "List<" + Elem!.ToString() + ">" + q;
        if (Kind == LubTypeKind.Array) return Elem!.ToString() + "[]" + q;
        if (Kind == LubTypeKind.Func)
        {
            var parts = new List<string>();
            foreach (var p in FuncParams!) parts.Add(p.ToString());
            return "Func<" + string.Join(", ", parts) + ", " + FuncReturn!.ToString() + ">" + q;
        }
        return Name + q;
    }
}

/// <summary>Constant value (object in the C# version: int / float / bool / string).</summary>
public enum ValueKind
{
    None,
    Int,
    Float,
    Bool,
    String,
}

public sealed class ConstVal
{
    public ValueKind Kind;
    public int I;
    public float F;
    public bool B;
    public string S = "";

    public ConstVal(ValueKind kind)
    {
        Kind = kind;
    }

    public static ConstVal FromConst(ConstValue? c)
    {
        if (c == null) return new ConstVal(ValueKind.None);
        if (c.Kind == ConstKind.Int)
        {
            var v = new ConstVal(ValueKind.Int);
            v.I = c.I;
            return v;
        }
        if (c.Kind == ConstKind.Float)
        {
            var v = new ConstVal(ValueKind.Float);
            v.F = c.F;
            return v;
        }
        if (c.Kind == ConstKind.Bool)
        {
            var v = new ConstVal(ValueKind.Bool);
            v.B = c.B;
            return v;
        }
        if (c.Kind == ConstKind.String)
        {
            var v = new ConstVal(ValueKind.String);
            v.S = c.S;
            return v;
        }
        return new ConstVal(ValueKind.None);
    }

    /// <summary>The string of the C# value (same as Convert.ToString(v, InvariantCulture); float uses "R").</summary>
    public string Text()
    {
        if (Kind == ValueKind.Int) return I.ToString();
        if (Kind == ValueKind.Float) return F.ToString("R");
        if (Kind == ValueKind.Bool) return B ? "True" : "False";
        return S;
    }

    public bool Same(ConstVal o)
    {
        if (Kind != o.Kind) return false;
        if (Kind == ValueKind.Int) return I == o.I;
        if (Kind == ValueKind.Float) return F == o.F;
        if (Kind == ValueKind.Bool) return B == o.B;
        return S == o.S;
    }
}

/// <summary>Optional is an argument that can be omitted.
/// Default is a non-null default value (the 0 of `int code = 0`), and None for an argument whose default is null (`int? id = null`).
/// </summary>
public sealed class ApiParam
{
    public string Name;
    public string HostName;
    public TypeRef Type;
    public bool Optional;
    public bool IsOut;
    // The n of [LubArray(n)] (-1 if missing)
    public int ArrayLen;
    public ConstVal Default;
    // [LubCount]: number of elements used from the preceding array argument (C and .NET pass it together with the array; tcs VM and tcs2c host functions receive it as a separate argument)
    public bool IsCount;

    public ApiParam(string name, string hostName, TypeRef type, bool optional, bool isOut, int arrayLen, ConstVal dflt)
    {
        Name = name;
        HostName = hostName;
        Type = type;
        Optional = optional;
        IsOut = isOut;
        ArrayLen = arrayLen;
        Default = dflt;
    }

    public bool HasDefault => Default.Kind != ValueKind.None;

    /// <summary>The C# / C literal of the default value (int / float / bool only; lub-gen check stops on others). null if there is none.
    /// </summary>
    public string? DefaultLiteral
    {
        get
        {
            if (Default.Kind == ValueKind.Bool) return Default.B ? "true" : "false";
            if (Default.Kind == ValueKind.Int) return Default.I.ToString();
            if (Default.Kind == ValueKind.Float) return Default.F.ToString("R") + "f";
            return null;
        }
    }
}

public sealed class ApiFunction
{
    public string Name;
    public string HostName;
    public TypeRef Return;
    public List<ApiParam> Params;
    public string Doc;
    public bool NoFail;
    public bool Maybe;
    public bool NoC;

    public ApiFunction(string name, string hostName, TypeRef ret, List<ApiParam> ps, string doc, bool noFail, bool maybe, bool noC)
    {
        Name = name;
        HostName = hostName;
        Return = ret;
        Params = ps;
        Doc = doc;
        NoFail = noFail;
        Maybe = maybe;
        NoC = noC;
    }
}

public sealed class ApiEnumMember
{
    public string Name;
    public string HostName;
    public int Value;
    public string Doc;

    public ApiEnumMember(string name, string hostName, int value, string doc)
    {
        Name = name;
        HostName = hostName;
        Value = value;
        Doc = doc;
    }
}

public sealed class ApiEnum
{
    public string Name;
    public string Namespace;
    public string HostPath;
    public List<ApiEnumMember> Members;
    public string Doc;
    public int Line;

    public ApiEnum(string name, string ns, string hostPath, List<ApiEnumMember> members, string doc, int line)
    {
        Name = name;
        Namespace = ns;
        HostPath = hostPath;
        Members = members;
        Doc = doc;
        Line = line;
    }
}

public sealed class ApiField
{
    public string Name;
    public string HostName;
    public TypeRef Type;
    public bool Optional;
    public string Doc;
    // The n of [LubArray(n)] (-1 if missing)
    public int ArrayLen;
    public bool Bits;
    // How the property of a struct record is written ("init" / "set"). "" for a field
    public string Accessor = "";
    // readonly field of a struct record (field of a readonly struct)
    public bool Readonly;
    // The initializer expression written in the stub (the `-1` of `A = -1`). "" if missing
    public string Init = "";

    public ApiField(string name, string hostName, TypeRef type, bool optional, string doc, int arrayLen, bool bits)
    {
        Name = name;
        HostName = hostName;
        Type = type;
        Optional = optional;
        Doc = doc;
        ArrayLen = arrayLen;
        Bits = bits;
    }
}

public sealed class ApiConst
{
    public string Name;
    public string HostName;
    public ConstVal Value;
    public string Doc;

    public ApiConst(string name, string hostName, ConstVal value, string doc)
    {
        Name = name;
        HostName = hostName;
        Value = value;
        Doc = doc;
    }
}

/// <summary>Line is the declaration line in the stub (1-based).
/// Used for the source link in the API docs.
/// </summary>
public sealed class ApiNamespace
{
    public string Name;
    public string HostPath;
    public List<ApiFunction> Functions;
    public List<ApiEnum> Enums;
    public List<ApiField> StaticFields;
    public List<ApiConst> Consts;
    public string Doc;
    public int Line;

    public ApiNamespace(string name, string hostPath, List<ApiFunction> functions, List<ApiEnum> enums,
        List<ApiField> staticFields, List<ApiConst> consts, string doc, int line)
    {
        Name = name;
        HostPath = hostPath;
        Functions = functions;
        Enums = enums;
        StaticFields = staticFields;
        Consts = consts;
        Doc = doc;
        Line = line;
    }

    /// <summary>Root of the host name (lub / lubx).</summary>
    public string HostRoot => HostPath.Split('.')[0];
}

/// <summary>Kind: handle (runtime-owned opaque reference) / view (byte sequence valid for the frame) / keyed (resource referenced by key) / record (flat structure for option tables and return values) / struct (record passed by value).
/// </summary>
public sealed class ApiType
{
    public string Name;
    public string Kind;
    public List<ApiField> Fields;
    public List<ApiFunction> Methods;
    public string Doc;
    public int Line;
    // Declaration form of a struct record ("struct" / "record struct" / "readonly record struct" etc.; the facade writes it in the same form)
    public string Declaration = "";
    // Parameters of a positional record (lub-gen check rejects them for struct records)
    public List<string> PositionalParams = new List<string>();

    public ApiType(string name, string kind, List<ApiField> fields, List<ApiFunction> methods, string doc, int line)
    {
        Name = name;
        Kind = kind;
        Fields = fields;
        Methods = methods;
        Doc = doc;
        Line = line;
    }
}

public sealed class ApiModel
{
    public List<ApiNamespace> Namespaces;
    public List<ApiType> Types;

    public ApiModel(List<ApiNamespace> namespaces, List<ApiType> types)
    {
        Namespaces = namespaces;
        Types = types;
    }

    public ApiType? FindType(string name)
    {
        foreach (var t in Types)
        {
            if (t.Name == name) return t;
        }
        return null;
    }

    public ApiEnum? FindEnum(string qualified)
    {
        foreach (var n in Namespaces)
        {
            foreach (var e in n.Enums)
            {
                if (e.Namespace + "." + e.Name == qualified) return e;
            }
        }
        return null;
    }
}

/// <summary>Error (InvalidOperationException in the C# version). Records the first one, and the caller checks it and stops.</summary>
public static class GenError
{
    public static string Message = "";

    public static bool Failed => Message != "";

    public static void Report(string message)
    {
        if (Message == "") Message = message;
    }
}

public static class ApiModelLoader
{
    /// <summary>The C# namespace that contains all types of the stub.
    /// Enums directly under the namespace (EventKind) are placed at the root level of the path `lub`.
    /// </summary>
    public const string RootNamespace = "Lub";

    /// <summary>The C implementation surface used by lubx (not the core API).
    /// It has only static classes, and uses the types and enums of Lub.
    /// </summary>
    public const string LubxNamespace = "Lubx";

    private const string RootDoc = "lub の runtime API。ゲームは `using Lub;` で `Gfx.BeginPass(...)` と書く。";

    private static List<string> _lines = new List<string>();
    // The bound bodies of the stub: where the values of its constants and of its parameter defaults are
    private static Bodies? _bodies;
    private static ConstTable? _consts;

    /// <summary>Reads the stub with the tcs compiler up to declarations (--ref) and builds the API surface. C# errors go to errors.</summary>
    public static ApiModel Load(string stubPath, string text, List<string> errors)
    {
        _lines = Text.Lines(text);
        var session = new Session("");
        session.KeepDeclarations = true;
        session.Add(stubPath, text, 1);
        var result = session.Compile();
        foreach (var d in result.Diagnostics)
        {
            if (d.IsError) errors.Add(d.ToString());
        }
        var c = session.Declarations;
        var namespaces = new List<ApiNamespace>();
        var types = new List<ApiType>();
        if (c == null) return new ApiModel(namespaces, types);
        _bodies = c.Bodies;
        _consts = c.Consts;

        var members = TopLevel(c, RootNamespace);
        var rootEnums = new List<ApiEnum>();
        foreach (var t in members)
        {
            if (t.IsEnum) rootEnums.Add(LoadEnum(t, RootNamespace));
        }
        namespaces.Add(new ApiNamespace(RootNamespace, "lub", new List<ApiFunction>(), rootEnums,
            new List<ApiField>(), new List<ApiConst>(), RootDoc, 0));
        foreach (var t in members)
        {
            if (IsClass(t) && t.IsStatic) namespaces.Add(LoadNamespace(t));
        }
        foreach (var t in TopLevel(c, LubxNamespace))
        {
            bool known = false;
            foreach (var n in namespaces)
            {
                if (n.Name == t.Name) known = true;
            }
            if (!IsClass(t) || !t.IsStatic || t.Nested.Count > 0)
                errors.Add(t.Name + ": namespace " + LubxNamespace + " holds only static classes without nested types");
            else if (known)
                errors.Add(t.Name + ": the name is already used in namespace " + RootNamespace);
            else
                namespaces.Add(LoadNamespace(t));
        }
        foreach (var t in members)
        {
            if ((IsClass(t) && !t.IsStatic && !t.Name.EndsWith("Attribute")) || t.IsStruct) types.Add(LoadType(t));
        }
        return new ApiModel(namespaces, types);
    }

    // Types directly under the namespace (in declaration order)
    private static List<TypeDeclSym> TopLevel(Compilation c, string ns)
    {
        var r = new List<TypeDeclSym>();
        foreach (var t in c.Types)
        {
            if (t.Outer == null && t.Namespace == ns && t.IsRef) r.Add(t);
        }
        r.Sort((a, b) => a.Syntax.Pos(a.Decl) - b.Syntax.Pos(b.Decl));
        return r;
    }

    private static bool IsClass(TypeDeclSym t) => t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.RecordClass;

    private static bool IsPublic(Syntax? decl) => decl != null && (ModsOf(decl) & Mods.Public) != 0;

    // The modifiers written on a declaration
    private static int ModsOf(Syntax decl)
    {
        if (decl is MethodSyntax m) return m.Mods;
        if (decl is PropertySyntax p) return p.Mods;
        if (decl is FieldSyntax f) return f.Mods;
        if (decl is TypeDeclSyntax t) return t.Mods;
        if (decl is CtorSyntax c) return c.Mods;
        if (decl is OperatorSyntax o) return o.Mods;
        if (decl is ParamSyntax pa) return pa.Mods;
        return 0;
    }

    private static ApiNamespace LoadNamespace(TypeDeclSym cls)
    {
        var hostPath = Names.HostPath(cls);
        var functions = new List<ApiFunction>();
        var fields = new List<ApiField>();
        var consts = new List<ApiConst>();
        foreach (var m in cls.Members)
        {
            if (m.Kind == SymKind.Method && m.IsStatic && IsPublic(m.Decl) && !m.Name.StartsWith("op_")) functions.Add(LoadFunction(m));
        }
        var enums = new List<ApiEnum>();
        var nested = new List<TypeDeclSym>();
        foreach (var t in cls.Nested) nested.Add(t);
        nested.Sort((a, b) => a.Syntax.Pos(a.Decl) - b.Syntax.Pos(b.Decl));
        foreach (var t in nested)
        {
            if (t.IsEnum) enums.Add(LoadEnum(t, cls.Name));
        }
        foreach (var m in cls.Members)
        {
            if (m.Kind == SymKind.Field && m.IsStatic && !m.IsConst && IsPublic(FieldDecl(m))) fields.Add(LoadField(m));
        }
        foreach (var m in cls.Members)
        {
            if (m.Kind == SymKind.Field && m.IsConst && IsPublic(FieldDecl(m)))
            {
                var value = _consts != null ? _consts.Of(m) : null;
                var initial = _bodies != null ? _bodies.Initial(m) : null;
                if (value == null && initial != null) value = initial.Const;
                consts.Add(new ApiConst(m.Name, Names.HostConst(m.Name), ConstVal.FromConst(value), Doc(FieldDecl(m)!, m.DeclFile!)));
            }
        }
        return new ApiNamespace(cls.Name, hostPath, functions, enums, fields, consts, Doc(cls.Decl, cls.Syntax), Line(cls.Decl, cls.Syntax));
    }

    // Declaration of the field symbol (Symbol.Decl is the declarator, so this is the enclosing field declaration)
    private static FieldSyntax? FieldDecl(Symbol f)
    {
        var members = f.Owner!.Decl.Members;
        if (f.Decl is VarDeclaratorSyntax d && members != null)
        {
            foreach (var n in members)
            {
                if (n is FieldSyntax field)
                {
                    foreach (var v in field.Vars)
                    {
                        if (v.First == d.First) return field;
                    }
                }
            }
        }
        return null;
    }

    private static ApiEnum LoadEnum(TypeDeclSym e, string ns)
    {
        var members = new List<ApiEnumMember>();
        foreach (var m in e.Members)
        {
            if (m.Kind != SymKind.EnumMember) continue;
            var value = _consts != null ? _consts.Of(m) : null;
            int v = value == null ? 0 : value.I;
            members.Add(new ApiEnumMember(m.Name, Names.HostConst(m.Name), v, Doc(m.Decl!, m.DeclFile!)));
        }
        return new ApiEnum(e.Name, ns, Names.HostPath(e), members, Doc(e.Decl, e.Syntax), Line(e.Decl, e.Syntax));
    }

    private static ApiType LoadType(TypeDeclSym t)
    {
        var tk = TypeKindOf(t);
        string kind = "record";
        if (tk == LubTypeKind.Handle) kind = "handle";
        else if (tk == LubTypeKind.View) kind = "view";
        else if (tk == LubTypeKind.Keyed) kind = "keyed";
        else if (tk == LubTypeKind.Native) kind = "native";
        if (t.IsStruct) kind = "struct";
        var fields = new List<ApiField>();
        var methods = new List<ApiFunction>();
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Field && !m.IsStatic && IsPublic(FieldDecl(m)))
            {
                var field = LoadField(m);
                field.Readonly = t.IsStruct && m.IsReadonly;
                fields.Add(field);
            }
            // Auto properties of struct records ({ get; init; } of a readonly record struct) go into the value layout just like fields
            if (t.IsStruct && m.Kind == SymKind.Property && !m.IsStatic && IsPublic(m.Decl)) fields.Add(LoadProperty(m));
        }
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Method && !m.IsStatic && IsPublic(m.Decl) && !m.Name.StartsWith("op_")) methods.Add(LoadFunction(m));
        }
        // Inheritance is outside TinyC# (the stub too). Common fields are written in each class, and the parts that are passed around are kept in fields
        if (t.BaseClass != null) GenError.Report(t.Name + ": a stub class must not have a base class (" + t.BaseClass.Name + ")");
        var type = new ApiType(t.Name, kind, fields, methods, Doc(t.Decl, t.Syntax), Line(t.Decl, t.Syntax));
        if (t.IsStruct)
        {
            type.Declaration = ((t.Decl.Mods & Mods.Readonly) != 0 ? "readonly " : "") + (t.IsRecord ? "record struct" : "struct");
            if (t.RecordParams != null)
            {
                foreach (var p in t.RecordParams) type.PositionalParams.Add(p.Name);
            }
        }
        return type;
    }

    private static ApiFunction LoadFunction(Symbol m)
    {
        var ps = new List<ApiParam>();
        var decl = (MethodSyntax)m.Decl!;
        if (m.Params != null)
        {
            for (int i = 0; i < m.Params.Count; i++)
            {
                var p = m.Params[i];
                ParamSyntax? pn = decl.Params != null && i < decl.Params.Count ? decl.Params[i] : null;
                bool optional = p.Default != null;
                var dflt = new ConstVal(ValueKind.None);
                var bound = _bodies != null ? _bodies.Default(p) : null;
                if (bound != null && bound.Const != null) dflt = ConstVal.FromConst(bound.Const);
                var ap = new ApiParam(p.Name, Names.HostMember(p.Name), Resolve(p.Type), optional, p.IsOut,
                    pn == null ? -1 : ArrayLen(pn.Attrs), dflt);
                ap.IsCount = pn != null && HasAttr(pn.Attrs, "LubCount");
                ps.Add(ap);
            }
        }
        return new ApiFunction(m.Name, Names.HostMember(m.Name), Resolve(m.Type), ps, Doc(decl, m.DeclFile!),
            HasAttr(decl.Attrs, "LubNoFail"), HasAttr(decl.Attrs, "LubMaybe"), HasAttr(decl.Attrs, "LubNoC"));
    }

    private static ApiField LoadProperty(Symbol p)
    {
        // A property declaration keeps no attributes
        var decl = p.Decl!;
        var field = new ApiField(p.Name, Names.HostMember(p.Name), Resolve(p.Type), p.Type.Annotated || p.Type.Kind == TypeKind.Nullable,
            Doc(decl, p.DeclFile!), -1, false);
        field.Accessor = p.IsInit ? "init" : p.HasSetter ? "set" : "get";
        return field;
    }

    private static ApiField LoadField(Symbol f)
    {
        var decl = FieldDecl(f)!;
        bool optional = f.Type.Annotated || f.Type.Kind == TypeKind.Nullable;
        var field = new ApiField(f.Name, Names.HostMember(f.Name), Resolve(f.Type), optional, Doc(decl, f.DeclFile!), ArrayLen(decl.Attrs),
            HasAttr(decl.Attrs, "LubBits"));
        var init = f.Decl is VarDeclaratorSyntax v ? v.Init : null;
        if (init != null) field.Init = Text.Trim(f.DeclFile!.Text(init));
        return field;
    }

    private static int Line(Syntax n, SyntaxFile file) => file.Source.LineOf(file.Pos(n));

    private static bool SameAttr(string written, string name) =>
        written == name || written == name + "Attribute" || written.EndsWith("." + name) || written.EndsWith("." + name + "Attribute");

    private static bool HasAttr(List<AttributeSyntax>? attrs, string name)
    {
        if (attrs == null) return false;
        foreach (var a in attrs)
        {
            if (SameAttr(a.Name, name)) return true;
        }
        return false;
    }

    private static int ArrayLen(List<AttributeSyntax>? attrs)
    {
        if (attrs == null) return -1;
        foreach (var a in attrs)
        {
            if (!SameAttr(a.Name, "LubArray") || a.Args == null || a.Args.Count == 0) continue;
            return a.Args[0] is IntLiteralSyntax n ? Text.ParseInt(n.Text) : Text.ParseInt("");
        }
        return -1;
    }

    private static LubTypeKind TypeKindOf(TypeDeclSym t)
    {
        if (HasAttr(t.Decl.Attrs, "LubHandle")) return LubTypeKind.Handle;
        if (HasAttr(t.Decl.Attrs, "LubView")) return LubTypeKind.View;
        if (HasAttr(t.Decl.Attrs, "LubKeyed")) return LubTypeKind.Keyed;
        if (HasAttr(t.Decl.Attrs, "LubNative")) return LubTypeKind.Native;
        return LubTypeKind.Record;
    }

    public static TypeRef Resolve(TypeSym t)
    {
        bool nullable = t.Annotated;
        switch (t.Kind)
        {
            case TypeKind.Void:
                return TypeRef.VoidType;
            case TypeKind.Int:
                return new TypeRef(LubTypeKind.Int, "int", nullable, null, null, null);
            case TypeKind.Float:
                return new TypeRef(LubTypeKind.Double, "float", nullable, null, null, null);
            case TypeKind.Bool:
                return new TypeRef(LubTypeKind.Bool, "bool", nullable, null, null, null);
            case TypeKind.String:
                return new TypeRef(LubTypeKind.String, "string", nullable, null, null, null);
            case TypeKind.Array:
                return new TypeRef(LubTypeKind.Array, "array", nullable, Resolve(t.Args![0]), null, null);
            case TypeKind.Nullable:
                return Resolve(t.Args![0].WithoutAnnotation()).AsNullable();
            case TypeKind.List:
                return new TypeRef(LubTypeKind.List, "List", nullable, Resolve(t.Args![0]), null, null);
            case TypeKind.Delegate:
            {
                var ps = new List<TypeRef>();
                if (t.Args != null)
                {
                    foreach (var a in t.Args) ps.Add(Resolve(a));
                }
                return new TypeRef(LubTypeKind.Func, "Func", nullable, null, ps, Resolve(t.Ret!));
            }
            case TypeKind.Enum:
            {
                var d = t.Decl!;
                string ns = d.Outer != null ? d.Outer.Name : RootNamespace;
                return new TypeRef(LubTypeKind.Enum, ns + "." + d.Name, nullable, null, null, null);
            }
            case TypeKind.Class:
                return new TypeRef(TypeKindOf(t.Decl!), t.Decl!.Name, nullable, null, null, null);
            case TypeKind.Struct:
                return new TypeRef(LubTypeKind.Struct, t.Decl!.Name, nullable, null, null, null);
        }
        GenError.Report("unsupported stub type: " + t.Name);
        return TypeRef.VoidType;
    }

    // ---- doc comment (the <summary> of the `///` lines before a declaration) ----

    private static string Doc(Syntax decl, SyntaxFile file)
    {
        // If the declaration is not at the start of the line (such as an enum member with another token before it on the same line), there is no doc
        int pos = file.Pos(decl);
        int at = file.Source.LineOf(pos);
        string before = Text.Trim(Text.Sub(_lines[at - 1], 0, file.Source.ColumnOf(pos) - 1));
        if (before != "" && !before.StartsWith("[")) return "";
        // From the declaration line upward, skip attribute lines and collect the consecutive `///` lines
        int line = at - 2;
        // Also skip blank lines (the C# compiler also attaches a doc comment separated by blank lines to the declaration)
        while (line >= 0 && (Text.Trim(_lines[line]).StartsWith("[") || Text.Trim(_lines[line]) == "")) line--;
        var docs = new List<string>();
        while (line >= 0)
        {
            string l = Text.TrimStart(_lines[line]);
            if (!l.StartsWith("///")) break;
            docs.Insert(0, Text.From(l, 3));
            line--;
        }
        if (docs.Count == 0) return "";
        string xml = string.Join("\n", docs);
        // A doc with malformed XML (an unclosed tag etc.) is treated as absent, as the C# compiler does
        if (!Text.WellFormedXml(xml)) return "";
        string body = Text.Between(xml, "<summary>", "</summary>");
        if (body == "") return "";
        body = Text.StripTags(body);
        body = body.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        // Line joins are collapsed into a single space.
        // No space is inserted at a join between two CJK characters.
        var parts = new List<string>();
        int last = 0;
        foreach (var raw in body.Split('\n'))
        {
            string l = Text.Trim(raw);
            if (l == "") continue;
            if (parts.Count > 0 && !(Text.IsWide(last) && Text.IsWide(Text.FirstRune(l)))) parts.Add(" ");
            parts.Add(l);
            last = Text.LastRune(l);
        }
        return Text.Trim(Text.CollapseSpaces(string.Join("", parts)));
    }
}
