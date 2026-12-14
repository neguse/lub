using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Input to the backends that read IL (tcs c and tcs vm).
// Passes per-type metadata of the checked program and the IL of method bodies

public sealed class ExField
{
    public string Name;
    public IlType Type;
    public bool IsStatic;
    // The body that returns the initial value: statements, and last the return of the value (null for a field that starts with its default value)
    public IlBlock? Init;
    public string? InitHash;
    // Statics and consts read directly by static initializers ("type\nfield")
    public List<string> Reads = new List<string>();

    public ExField(string name, IlType type, bool isStatic, IlBlock? init, string? initHash)
    {
        Name = name;
        Type = type;
        IsStatic = isStatic;
        Init = init;
        InitHash = initHash;
    }
}

public sealed class ExMethod
{
    // The text of the method in its type (IlNames.MethodName: `Add(int,int)`)
    public string Name = "";
    // The name the method has in C# (`Add`). A host names a method by it
    public string CsName = "";
    public bool IsStatic;
    public List<string> Parameters = new List<string>();
    public IlBlock? Body;
    public IlType ReturnType = IlType.Void;
    public List<IlType> ParameterTypes = new List<IlType>();
    public List<IlExpr?> ParameterDefaults = new List<IlExpr?>();
    public bool IsAbstract;
    public List<string> OutParameters = new List<string>();
}

public sealed class ExCtor
{
    public List<string> Parameters = new List<string>();
    // The positional constructor of a record: the field each parameter is stored in (empty for another constructor)
    public List<string> ParameterFields = new List<string>();
    public List<IlType> ParameterTypes = new List<IlType>();
    public IlBlock? Body;
    public List<IlExpr> BaseArgs = new List<IlExpr>();
    public List<IlExpr?> ParameterDefaults = new List<IlExpr?>();
    public string Name = "new";
}

// class / record class / interface / external class (from --ref)
public sealed class ExClass
{
    public string Name = "";
    public string? BaseName;
    public List<ExField> Fields = new List<ExField>();
    // The statics are initialized on the first read or write of one of them (C# §15.5.6.2), not at the start:
    // true when a static initializer is not a constant, so that it can read the statics of other types whatever the order
    public bool LazyStatics;
    public string LayoutHash = "";
    public List<ExMethod> Methods = new List<ExMethod>();
    public List<ExCtor> Ctors = new List<ExCtor>();
    public bool IsRecord;
    // The interfaces of the program the class implements, by the name of their entry
    public List<string> Interfaces = new List<string>();
    // The interfaces of a --ref module the class implements, by their name in the host
    public List<string> HostInterfaces = new List<string>();
    public bool IsInterface;
    public bool IsExternal;
    // An object of the class has the value of the host in front of its fields: the class or a base of it is a data class of a --ref stub (docs/tcs/object-model.md §3)
    public bool HostValue;
    public string? DisplayName;
    // The declaring file (--trace decides by it which classes to record)
    public string File = "";
}

public sealed class ExStruct
{
    public string Name = "";
    public List<ExField> Fields = new List<ExField>();
    public string LayoutHash = "";
    public List<ExMethod> Methods = new List<ExMethod>();
    public List<ExCtor> Ctors = new List<ExCtor>();
    public bool IsRecord;
    public string? DisplayName;
    public List<ExField> StaticFields = new List<ExField>();
    // Same as ExClass.LazyStatics
    public bool LazyStatics;
}

public sealed class ExEnum
{
    public string Name = "";
    public List<string> MemberNames = new List<string>();
    public List<int> MemberValues = new List<int>();
    public string? DisplayName;
    // What Enum.ToString needs: [Flags], a uint underlying type, and the C# member names and values in the order of .NET's EnumInfo
    // (ascending unsigned value; EnumSort). The backends put these in the type descriptor table (docs/tcs/object-model.md §4.2)
    public bool IsFlags;
    public bool IsUnsigned;
    public List<string> SortedNames = new List<string>();
    public List<int> SortedValues = new List<int>();

    /// <summary>Fills the Enum.ToString part from the declaration.</summary>
    public void DescribeNames(TypeDeclSym d)
    {
        IsFlags = d.IsFlags;
        var underlying = IlTypes.EnumUnderlying(d.SelfType());
        IsUnsigned = underlying != null && underlying.Kind == TypeKind.UInt;
        var names = new List<string>();
        var keys = new List<int>();
        var order = new List<int>();
        foreach (var m in d.Members)
        {
            if (m.Kind != SymKind.EnumMember) continue;
            order.Add(names.Count);
            names.Add(m.Name);
            keys.Add(m.ConstVal != null ? m.ConstVal.I : 0);
        }
        EnumSort.SortByValue(keys, order);
        for (int i = 0; i < order.Count; i++)
        {
            SortedNames.Add(names[order[i]]);
            SortedValues.Add(keys[i]);
        }
    }
}

public sealed class ExForeignParameter
{
    public string Name;
    public IlType Type;
    public bool IsOut;
    public IlExpr? Default;

    public ExForeignParameter(string name, IlType type, bool isOut, IlExpr? dflt)
    {
        Name = name;
        Type = type;
        IsOut = isOut;
        Default = dflt;
    }
}

public sealed class ExForeignMethod
{
    public string Name = "";
    public IlType ReturnType = IlType.Void;
    public List<ExForeignParameter> Parameters = new List<ExForeignParameter>();
    public string? Receiver;
    // The C# method name (Name is the host name). For an interface method (the tcs VM calls methods of a --ref interface), Receiver is the display name of the interface
    public string MethodName = "";
}

public sealed class ExForeignValue
{
    public string Name;
    public IlType Type;

    public ExForeignValue(string name, IlType type)
    {
        Name = name;
        Type = type;
    }
}

public sealed class ExportResult
{
    public List<ExClass> Classes = new List<ExClass>();
    public List<string> Diagnostics = new List<string>();
    // The class the export makes for the top-level statements (they are its static Main). "" when the program has none
    public string TopLevelClass = "";
    public List<ExStruct> Structs = new List<ExStruct>();
    public List<string> Enums = new List<string>();
    public List<ExEnum> EnumTypes = new List<ExEnum>();
    public List<ExForeignMethod> ForeignMethods = new List<ExForeignMethod>();
    public List<ExForeignValue> ForeignValues = new List<ExForeignValue>();
    // IL that breaks a rule the compiler keeps (the exit form of the order pass, the IL check, a binding error in a specialized copy): a bug of the compiler, and no backend reads the export
    public List<string> InternalErrors = new List<string>();
    // List of host functions of types read with --ref (HostSurface; in per-module mixing, the C module exposes them to the VM)
    public List<ExHostFunction> HostFunctions = new List<ExHostFunction>();
}

// Host function of a --ref type: Name is the host name, TypeDisplay is the type's display name, Method is the C# method name
public sealed class ExHostFunction
{
    public string Name;
    public string TypeDisplay;
    public string Method;

    public ExHostFunction(string name, string typeDisplay, string method)
    {
        Name = name;
        TypeDisplay = typeDisplay;
        Method = method;
    }
}

// Creates the export from a bound compilation
public sealed class IlExporter
{
    private readonly Compilation _c;
    // The closed instances of the generics the program names (Instantiate.cs). Its Error says why there is no export
    public readonly Instances Instances;
    // The type and the function whose body is being turned into IL (null outside one).
    // The type is one the program declares or a closed instance of a generic one, and the function likewise: the body is that of the declaration,
    // closed with the type arguments of the instance (Instantiator)
    private TypeDeclSym? _decl;
    private Symbol? _function;
    // How many temporaries the binder made in the body being turned into IL
    private int _temps;
    // Taking the bodies of a generic declaration itself: only what the binder refused in them is taken, since a generic has IL only where it is closed
    private bool _openOnly;
    // What each type and each interface of the program is exported as (a closed instance too)
    private readonly Dictionary<TypeDeclSym, ExStruct> _structs = new Dictionary<TypeDeclSym, ExStruct>();
    private readonly Dictionary<TypeDeclSym, ExClass> _classes = new Dictionary<TypeDeclSym, ExClass>();
    // IL that breaks a rule of the compiler (ExportResult.InternalErrors)
    private readonly List<string> _internal = new List<string>();
    // Whether the tree each lowering pass gives is checked against its stage (Session.VerifyStages)
    public bool VerifyStages;
    private readonly List<int> _emitted = new List<int>();
    // Struct type (display name) → (name, type) of instance fields. Used to expand into structs for the layout hash
    private readonly Dictionary<string, List<ExField>> _structLayouts = new Dictionary<string, List<ExField>>();
    // What has no closed form for the type arguments of an instance. The compile reports each (Session)
    public readonly List<Diagnostic> Refused = new List<Diagnostic>();

    public IlExporter(Compilation c)
    {
        _c = c;
        Instances = new Instances(c);
    }

    public ExportResult Export()
    {
        var result = new ExportResult();
        HostSurface(result);
        // Libraries come before user types
        for (int i = 0; i < _c.Files.Count; i++)
        {
            if (_c.Files[i].IsLibrary) _emitted.Add(i);
        }
        for (int i = 0; i < _c.Files.Count; i++)
        {
            if (!_c.Files[i].IsLibrary && !_c.Files[i].IsRef) _emitted.Add(i);
        }
        // Every type the program declares that is not generic, in the order of the files. A generic one has IL only where it is closed:
        // its bodies are built here once, for what the builder refuses in them
        Instances.CloseDeclarations();
        var declared = new List<TypeDeclSym>();
        foreach (var i in _emitted) CollectTypes(_c.Files[i], declared, true, true, false);
        foreach (var t in declared)
        {
            if (t.TypeParams.Count > 0) OpenBodies(t);
            else if (t.IsStruct) _structs[t] = ExportStruct(t);
            else if (!t.IsInterface) _classes[t] = ExportClass(t);
        }
        // The closed instances those name, and the ones their bodies name in turn, until none is new. The table of an interface has the closed generic methods
        // of the interfaces it inherits, so the interfaces are exported when every instance is known (and again when exporting them made a new one)
        var interfaces = new List<TypeDeclSym>();
        int types = 0;
        int methods = 0;
        while (true)
        {
            while (Instances.Error == "" && (types < Instances.Types.Count || methods < Instances.Methods.Count))
            {
                if (types < Instances.Types.Count)
                {
                    var t = Instances.Types[types];
                    types++;
                    if (t.IsStruct) _structs[t] = ExportStruct(t);
                    else if (!t.IsInterface) _classes[t] = ExportClass(t);
                    continue;
                }
                ExportClosedMethod(Instances.Methods[methods]);
                methods++;
            }
            interfaces.Clear();
            foreach (var t in declared)
            {
                if (t.IsInterface && t.TypeParams.Count == 0) interfaces.Add(t);
            }
            foreach (var t in Instances.Types)
            {
                if (t.IsInterface) interfaces.Add(t);
            }
            foreach (var t in interfaces) _classes[t] = ExportInterface(t);
            if (Instances.Error != "" || types == Instances.Types.Count && methods == Instances.Methods.Count) break;
        }

        // Structs of all files, then the enums, then for each file its classes and after them its interfaces. A closed type comes after the types
        // its generic is declared with (a nested one after the types nested in the same type, any other after the types of the file), in the order the instances were made.
        // The layout of a struct is expanded into the layout hash of what has a field of it, so the hashes are made when every struct is known
        foreach (var i in _emitted)
        {
            var ordered = InOrder(_c.Files[i]);
            foreach (var t in ordered)
            {
                ExStruct? info;
                if (_structs.TryGetValue(t, out info)) result.Structs.Add(info);
            }
        }
        foreach (var st in result.Structs) _structLayouts[st.DisplayName!] = st.Fields;
        foreach (var st in result.Structs) st.LayoutHash = LayoutHash(st.Fields);

        // Enum constant tables (values and names)
        foreach (var i in _emitted)
        {
            var enums = new List<TypeDeclSym>();
            CollectTypes(_c.Files[i], enums, false, false, true);
            foreach (var t in enums)
            {
                var info = new ExEnum();
                info.Name = t.IlName;
                info.DisplayName = IlTypes.Display(t.SelfType());
                foreach (var m in t.Members)
                {
                    if (m.Kind != SymKind.EnumMember) continue;
                    info.MemberNames.Add(m.Name);
                    info.MemberValues.Add(m.ConstVal != null ? m.ConstVal.I : 0);
                }
                info.DescribeNames(t);
                result.Enums.Add(info.Name);
                result.EnumTypes.Add(info);
            }
        }

        foreach (var i in _emitted)
        {
            var ordered = InOrder(_c.Files[i]);
            foreach (var t in ordered)
            {
                ExClass? info;
                if (!t.IsInterface && _classes.TryGetValue(t, out info)) result.Classes.Add(info);
            }
            foreach (var t in ordered)
            {
                ExClass? info;
                if (t.IsInterface && _classes.TryGetValue(t, out info)) result.Classes.Add(info);
            }
        }
        foreach (var c in result.Classes)
        {
            if (!c.IsInterface) c.LayoutHash = LayoutHash(c.Fields);
        }
        if (_c.Bodies.TopLevel != null && IsEmitted(_c.Bodies.TopLevelFile))
        {
            Enter(null, null);
            var main = new ExMethod();
            main.Name = "Main()";
            main.CsName = "Main";
            main.IsStatic = true;
            main.Body = Lowered(_c.Bodies.TopLevel);
            main.ReturnType = _c.Bodies.TopLevelReturn != null ? IlTypes.Type(_c.Bodies.TopLevelReturn) : IlType.Void;
            var top = new ExClass();
            top.Name = "TopLevel";
            top.LayoutHash = "0";
            top.Methods.Add(main);
            result.Classes.Add(top);
            result.TopLevelClass = top.Name;
        }
        foreach (var c in result.Classes) c.LazyStatics = HasComputedStaticInit(c.Fields);
        foreach (var s in result.Structs) s.LazyStatics = HasComputedStaticInit(s.StaticFields);
        ExportForeign(result);
        foreach (var ie in _internal) result.InternalErrors.Add(ie);
        return result;
    }

    // Whether the file is one whose declarations are exported (a library or a source of the program, not a --ref declaration)
    private bool IsEmitted(SourceFile? file)
    {
        foreach (var i in _emitted)
        {
            if (_c.Files[i] == file) return true;
        }
        return false;
    }

    private static bool HasComputedStaticInit(List<ExField> fields)
    {
        foreach (var f in fields)
        {
            if (f.IsStatic && f.Init != null && !(f.Init.Stats.Count == 1 && f.Init.Stats[0] is IlReturn only && only.Value != null && IsConstant(only.Value))) return true;
        }
        return false;
    }

    // A combination of literals
    private static bool IsConstant(IlExpr e)
    {
        if (e is IlLit) return true;
        if (e is IlUn u) return IsConstant(u.E);
        if (e is IlBin b) return IsConstant(b.L) && IsConstant(b.R);
        return false;
    }

    // ---- --ref (host) declarations ----

    // Host methods / static values / enums / data classes used by user code. C declares host functions as extern
    private readonly Dictionary<string, int> _methodKeys = new Dictionary<string, int>();
    // The second and later uses of the same host method are not written out again (owner number and host name (IlName) → the first symbol seen)
    private readonly Dictionary<string, Symbol> _methodSeen = new Dictionary<string, Symbol>();
    private readonly List<string> _methodSignatures = new List<string>();
    private readonly Dictionary<string, int> _valueKeys = new Dictionary<string, int>();
    private readonly Dictionary<string, int> _enumKeys = new Dictionary<string, int>();
    private readonly HashSet<int> _visited = new HashSet<int>();
    // Host enums written to tables (the same type uses the same table, so it is created only once)
    private readonly HashSet<int> _enumsDone = new HashSet<int>();
    private readonly List<TypeDeclSym> _pending = new List<TypeDeclSym>();

    private void ExportForeign(ExportResult result)
    {
        bool anyRef = false;
        foreach (var f in _c.Files)
        {
            if (f.IsRef) anyRef = true;
        }
        if (!anyRef) return;
        var enums = new List<ExEnum>();
        foreach (var i in _emitted)
        {
            // In order of position in the file (at the same position, the outer expression comes first)
            var uses = new List<HostUse>();
            foreach (var u in _c.HostUses)
            {
                if (u.File == _c.Files[i]) uses.Add(u);
            }
            SortByPosition(uses);
            foreach (var u in uses)
            {
                if (!UseForeign(u, result, enums)) return;
            }
        }
        int k = 0;
        while (k < _pending.Count)
        {
            var t = _pending[k];
            k++;
            if (t.IsStruct)
            {
                // A host struct has only the field layout (exchanged with the host as a C struct value; docs/tcs/object-model.md §5)
                var st = new ExStruct();
                st.Name = IlTypes.EntryName(t);
                foreach (var f in CollectFields(t, false))
                {
                    if (!f.IsStatic) st.Fields.Add(f);
                }
                st.LayoutHash = LayoutHash(st.Fields);
                st.IsRecord = t.DeclKind == DeclKinds.RecordStruct;
                st.DisplayName = IlTypes.Display(t.SelfType());
                result.Structs.Add(st);
                foreach (var m in t.Members)
                {
                    if (m.Kind == SymKind.Field || m.Kind == SymKind.Property) ForeignType(m.Type, result, enums);
                }
                continue;
            }
            if (t.DeclKind != DeclKinds.Class) continue;
            // A host data class has only the field layout (the host owns the bodies; --ref bodies are not bound, so they are not turned into IL)
            var cls = new ExClass();
            cls.Name = IlTypes.EntryName(t);
            cls.BaseName = t.BaseClass != null ? IlTypes.EntryName(t.BaseClass) : null;
            cls.Fields = CollectFields(t, true);
            cls.LayoutHash = LayoutHash(cls.Fields);
            cls.IsExternal = true;
            cls.HostValue = true;
            AddInterfaces(cls, t);
            cls.DisplayName = IlTypes.Display(t.SelfType());
            result.Classes.Add(cls);
            if (t.BaseClass != null) ForeignType(t.BaseClass.SelfType(), result, enums);
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Field) ForeignType(m.Type, result, enums);
            }
        }
        foreach (var e in enums) result.EnumTypes.Add(e);
    }

    // Ascending by position; at the same position, shallower first (insertion sort keeps the order of equal keys)
    private static void SortByPosition(List<HostUse> uses)
    {
        for (int i = 1; i < uses.Count; i++)
        {
            var x = uses[i];
            int j = i - 1;
            while (j >= 0 && (uses[j].Pos > x.Pos || uses[j].Pos == x.Pos && uses[j].Depth > x.Depth))
            {
                uses[j + 1] = uses[j];
                j--;
            }
            uses[j + 1] = x;
        }
    }

    // false: failure (a host overload with the same name); adds a diagnostic and aborts
    private bool UseForeign(HostUse use, ExportResult result, List<ExEnum> enums)
    {
        // The type syntax of declarations (field and parameter types) also uses host types, and so does a name that is a host type
        if (use.Type != null)
        {
            ForeignType(use.Type, result, enums);
            return true;
        }
        var sym = use.Sym;
        if (sym == null || sym.Owner == null || !sym.Owner.IsRef) return true;
        if (sym.Kind == SymKind.Field || sym.Kind == SymKind.EnumMember)
        {
            ForeignType(sym.Type, result, enums);
            if (sym.IsStatic && !sym.Owner.IsEnum && sym.Kind == SymKind.Field)
            {
                var key = RefTypePath(sym.Owner) + "." + sym.IlName;
                AddValue(result, new ExForeignValue(key, IlTypes.Type(sym.Type)));
            }
            else ForeignType(sym.Owner.SelfType(), result, enums);
            return true;
        }
        if (sym.Kind != SymKind.Method && sym.Kind != SymKind.Ctor) return true;
        ForeignType(sym.Owner.SelfType(), result, enums);
        bool interfaceMethod = !sym.IsStatic && sym.Owner.DeclKind == DeclKinds.Interface;
        if (sym.Kind != SymKind.Method || !sym.IsStatic && sym.Owner.DeclKind != DeclKinds.Class && !interfaceMethod) return true;
        // Second and later uses of a method already written out (its type is written out too)
        string seenKey = sym.Owner.Order + ":" + sym.IlName;
        Symbol? seen;
        if (_methodSeen.TryGetValue(seenKey, out seen) && seen == sym) return true;
        ForeignType(sym.Type, result, enums);
        if (sym.Params != null)
        {
            foreach (var p in sym.Params) ForeignType(p.Type, result, enums);
        }
        var methodKey = RefTypePath(sym.Owner) + "." + sym.IlName;
        var signature = sym.Owner.FullName + "." + Declarer.Signature(sym);
        int at;
        if (!_methodKeys.TryGetValue(methodKey, out at)) at = -1;
        if (at >= 0 && _methodSignatures[at] != signature)
        {
            result.Diagnostics.Add("C foreign overloads require distinct names: " + methodKey);
            return false;
        }
        var fm = new ExForeignMethod();
        fm.Name = methodKey;
        fm.ReturnType = IlTypes.Type(sym.Type);
        if (sym.Params != null)
        {
            for (int i = 0; i < sym.Params.Count; i++)
            {
                var p = sym.Params[i];
                IlExpr? dflt = null;
                var value = _c.Bodies.Default(p);
                if (value != null)
                {
                    Enter(sym.Owner, null);
                    dflt = Value(value);
                }
                fm.Parameters.Add(new ExForeignParameter(p.Name, IlTypes.Type(p.Type), p.IsOut, dflt));
            }
        }
        fm.Receiver = sym.IsStatic ? null : interfaceMethod ? IlTypes.Display(sym.Owner.SelfType()) : IlTypes.EntryName(sym.Owner);
        fm.MethodName = sym.Name;
        if (at >= 0) result.ForeignMethods[at] = fm;
        else
        {
            _methodKeys[methodKey] = result.ForeignMethods.Count;
            _methodSignatures.Add(signature);
            result.ForeignMethods.Add(fm);
        }
        if (!_methodSeen.ContainsKey(seenKey)) _methodSeen[seenKey] = sym;
        return true;
    }

    private void AddValue(ExportResult result, ExForeignValue v)
    {
        int at;
        if (_valueKeys.TryGetValue(v.Name, out at)) result.ForeignValues[at] = v;
        else
        {
            _valueKeys[v.Name] = result.ForeignValues.Count;
            result.ForeignValues.Add(v);
        }
    }

    // If the type is a host type, an enum is written later as a constant table and a class as an external class
    private void ForeignType(TypeSym t, ExportResult result, List<ExEnum> enums)
    {
        if (t.Kind == TypeKind.Array || t.Kind == TypeKind.Nullable)
        {
            if (t.Args != null && t.Args.Count > 0) ForeignType(t.Args[0], result, enums);
            return;
        }
        if (t.Args != null)
        {
            foreach (var a in t.Args) ForeignType(a, result, enums);
        }
        var d = t.Decl;
        if (d == null || !d.IsRef || d.IsStatic) return;
        if (d.IsEnum)
        {
            if (!_enumsDone.Add(d.Order)) return;
            var display = IlTypes.EntryName(d);
            var info = new ExEnum();
            info.Name = display;
            foreach (var m in d.Members)
            {
                if (m.Kind != SymKind.EnumMember) continue;
                int value = m.ConstVal != null ? m.ConstVal.I : 0;
                info.MemberNames.Add(HostNames.HostConst(m.Name));
                info.MemberValues.Add(value);
            }
            info.DescribeNames(d);
            int at;
            if (_enumKeys.TryGetValue(display, out at)) enums[at] = info;
            else
            {
                _enumKeys[display] = enums.Count;
                enums.Add(info);
            }
            return;
        }
        if (!_visited.Add(d.Order)) return;
        _pending.Add(d);
    }


    // The path of a host type (namespace and nested types joined with . using the host naming rules). An enum goes under its containing type or namespace (a global enum uses its own name)
    public static string RefTypePath(TypeDeclSym t)
    {
        var parts = new List<string>();
        TypeDeclSym? cur = t;
        bool skipSelf = t.IsEnum && (t.Outer != null || t.Namespace != "");
        if (skipSelf) cur = t.Outer;
        while (cur != null)
        {
            parts.Insert(0, HostNames.HostPathSegment(cur.Name));
            cur = cur.Outer;
        }
        if (t.Namespace != "")
        {
            var ns = t.Namespace.Split('.');
            for (int i = ns.Length - 1; i >= 0; i--) parts.Insert(0, HostNames.HostPathSegment(ns[i]));
        }
        return string.Join(".", parts);
    }

    // ---- Type collection (in declaration order within the file; nested types after the outer type) ----

    // Host functions of non-generic classes and interfaces read with --ref (public static methods of classes, and interface methods that take the receiver as the first argument)
    private void HostSurface(ExportResult result)
    {
        foreach (var t in _c.Types)
        {
            if (!t.IsRef) continue;
            if ((t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.Interface) && t.TypeParams.Count == 0)
            {
                bool iface = t.DeclKind == DeclKinds.Interface;
                foreach (var m in t.Members)
                {
                    if (m.Kind != SymKind.Method || m.Operator != "") continue;
                    if (iface ? m.IsStatic : !m.IsStatic || (m.Modifiers & Mods.Public) == 0) continue;
                    result.HostFunctions.Add(new ExHostFunction(RefTypePath(t) + "." + m.IlName, IlTypes.Display(t.SelfType()), m.Name));
                }
            }
        }
    }

    // The types a file declares, in the order they are declared (a nested type after the type it is nested in)
    private void CollectTypes(SourceFile file, List<TypeDeclSym> into, bool structs, bool classes, bool enums)
    {
        foreach (var t in _c.Types)
        {
            if (t.File != file) continue;
            if (structs && t.IsStruct) into.Add(t);
            if (classes && (t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.RecordClass || t.IsInterface)) into.Add(t);
            if (enums && t.IsEnum) into.Add(t);
        }
    }

    // The types of a file in the order they are exported: each declared type, the types nested in it, and then the closed instances of the generic types nested in it;
    // after the declared types of the file, the closed instances of its other generic types
    private List<TypeDeclSym> InOrder(SourceFile file)
    {
        var into = new List<TypeDeclSym>();
        foreach (var t in _c.Types)
        {
            if (t.Outer == null && t.File == file) InOrder(t, file, into);
        }
        foreach (var t in Instances.Types)
        {
            if (t.Outer == null && t.File == file) into.Add(t);
        }
        return into;
    }

    private void InOrder(TypeDeclSym type, SourceFile file, List<TypeDeclSym> into)
    {
        into.Add(type);
        foreach (var nested in type.Nested) InOrder(nested, file, into);
        foreach (var t in Instances.Types)
        {
            if (t.Outer == type && t.File == file) into.Add(t);
        }
    }

    // The bodies of a generic type, built for what the builder refuses in them (the type has IL only where it is closed)
    private void OpenBodies(TypeDeclSym t)
    {
        _openOnly = true;
        if (t.IsStruct) ExportStruct(t);
        else if (t.IsInterface) ExportInterface(t);
        else ExportClass(t);
        _openOnly = false;
    }

    // A closed generic method is a method of the type that declares it, after the methods the type declares
    private void ExportClosedMethod(Symbol closed)
    {
        var owner = closed.Owner!;
        if (owner.IsInterface) return;
        var x = ExportMethod(owner, closed);
        ExStruct? st;
        ExClass? cls;
        if (_structs.TryGetValue(owner, out st)) st.Methods.Add(x);
        else if (_classes.TryGetValue(owner, out cls)) cls.Methods.Add(x);
    }

    // ---- IL build context ----

    private void Enter(TypeDeclSym? type, Symbol? function)
    {
        _decl = type;
        _function = function;
    }

    // The type arguments that close what is being built: those of the type it is a member of, and those of the generic method it is the body of
    private List<TypeSym>? TypeArgs => _decl != null ? _decl.OpenArgs : null;

    private List<TypeSym>? MethodArgs => _function != null ? _function.MethodArgs : null;

    // The symbol of a member of the declaration being walked, as a member of the type being built (the member of the closed type at the same position)
    private static Symbol? In(TypeDeclSym t, Symbol? declared)
    {
        if (declared == null || t.Open == null || declared.Owner == t) return declared;
        return declared.Kind == SymKind.Ctor ? t.Ctors[declared.Slot] : t.Members[declared.Slot];
    }

    // A type the syntax of the declaration has, closed with the type arguments of what is being built
    private TypeSym Closed(TypeSym t)
    {
        return _openOnly ? t : Instances.Apply(t, TypeArgs, MethodArgs);
    }

    // Everything the export turns into IL is a body the binder bound: a body of statements (a method, a constructor, an accessor, the top-level statements),
    // a body that is one expression (`=> e`), or an expression that is not in a body (the initial value of a field, the default value of a parameter).
    // Each goes bound tree → closed instance → patterns → order → copies → IL. With VerifyStages, the tree each pass gives is checked against its stage (BoundVerifier).
    // One the binder refused has no IL (null)
    private IlBlock? Ordered(BoundBlock? bound)
    {
        if (bound == null || _openOnly || !Verified(BoundStage.Bound, bound, BoundStage.Bound, null)) return null;
        var closed = bound;
        if (Instances.Any)
        {
            var closing = new Instantiator(Instances, TypeArgs, MethodArgs, _temps);
            closed = closing.Body(bound);
            foreach (var r in closing.Refused) Refused.Add(r);
            if (closing.Refused.Count > 0 || Instances.Error != "" || !Verified(BoundStage.Closed, closed, BoundStage.Bound, bound)) return null;
        }
        var core = new LowerPatterns().Body(closed);
        if (!Verified(BoundStage.Core, core, BoundStage.Closed, closed)) return null;
        var ordered = new Order(_function).Body(core);
        var broken = VerifyStages ? Order.Violation(ordered) : "";
        if (broken != "")
        {
            _internal.Add("order: " + broken);
            return null;
        }
        if (!Verified(BoundStage.Ordered, ordered, BoundStage.Core, core)) return null;
        var copied = new Copy(_function).Body(ordered);
        if (!Verified(BoundStage.Explicit, copied, BoundStage.Ordered, ordered)) return null;
        return new IlGen().Block(copied);
    }

    // Whether the tree a pass gave has only kinds of its stage. A tree with another kind is a bug of the pass that made it: an internal error, and no IL.
    // A pass that gave back the tree it took (input, of the stage from) changed nothing, and that tree is of this stage when this stage has every kind of that one
    private bool Verified(BoundStage stage, BoundBlock tree, BoundStage from, BoundBlock? input)
    {
        if (!VerifyStages) return true;
        if (input != null && tree.Stats == input.Stats && BoundVerifier.Keeps(from, stage)) return true;
        var broken = BoundVerifier.Violation(stage, tree);
        if (broken == "") return true;
        _internal.Add(broken);
        return false;
    }

    // The IL of a body the binder bound
    private IlBlock? Lowered(BoundBody? body)
    {
        if (body == null) return null;
        _temps = body.Temps;
        return Ordered(body.Block);
    }

    // The default value of a parameter: the one expression its body returns. C# takes only a constant there, so the body has no other statement
    private IlExpr? Value(BoundBody? body)
    {
        var block = Lowered(body);
        if (block == null) return null;
        if (block.Stats.Count == 1 && block.Stats[0] is IlReturn only && only.Value != null) return only.Value;
        _internal.Add("a default value is not one expression");
        return null;
    }

    // ---- field ----

    // Instance / static fields and auto-implemented properties. For a positional record, the parameters come first
    private List<ExField> CollectFields(TypeDeclSym t, bool withInitializers)
    {
        var fields = new List<ExField>();
        var open = t.Open != null ? t.Open : t;
        if (t.IsRecord && open.RecordParams != null && t.RecordParams != null)
        {
            for (int i = 0; i < open.RecordParams.Count && i < t.RecordParams.Count; i++)
                fields.Add(new ExField(RecordFieldName(t, open.RecordParams[i].Name), IlTypes.Type(t.RecordParams[i].Type), false, null, null));
        }
        foreach (var declared in Declared(open))
        {
            bool field = declared.Kind == SymKind.Field;
            if (!field && !(declared.Kind == SymKind.Property && !declared.IsPositional && declared.IsBodiless)) continue;
            var sym = In(t, declared)!;
            // A struct const is folded to its value where used and is not part of the value layout
            if (field && sym.IsConst && t.IsStruct) continue;
            bool isStatic = field ? sym.IsStatic || sym.IsConst : (declared.Modifiers & Mods.Static) != 0;
            IlBlock? init = null;
            var initial = _c.Bodies.Initial(declared);
            if (withInitializers && initial != null)
            {
                // Instance initializers run inside the constructor, so type-argument defaults are read from the constructor arguments
                Enter(t, null);
                init = Lowered(initial);
            }
            var made = new ExField(FieldName(t, sym), IlTypes.Type(sym.Type), isStatic, init, declared.InitEnd > 0 ? InitializerHash(open, declared, initial, field && declared.IsConst) : null);
            if (isStatic) StaticReads(t, initial, made.Reads);
            fields.Add(made);
        }
        return fields;
    }

    // The static fields, auto-implemented properties and consts the initial value names.
    // t is the type the initializer is of: a static of the generic type it closes is its own
    private static void StaticReads(TypeDeclSym t, BoundBody? initial, List<string> reads)
    {
        if (initial == null || initial.Reads == null) return;
        foreach (var sym in initial.Reads)
        {
            var owner = sym.Owner == t.Open ? t : sym.Owner!;
            string key = owner.IlName + "\n" + FieldName(owner, sym);
            if (!reads.Contains(key)) reads.Add(key);
        }
    }

    private static string FieldName(TypeDeclSym t, Symbol sym)
    {
        return t.IsRef ? sym.IlName : sym.Name;
    }

    // Fields for the parameters of a positional record (for --ref types, the host name of the property)
    // The field of a positional parameter of a record: its property
    private static IlRef RecordField(TypeDeclSym t, string name)
    {
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Property && m.Name == name) return IlNames.Field(m);
        }
        return IlNames.Named(IlRefKind.Field, t.IlName, name);
    }

    private static string RecordFieldName(TypeDeclSym t, string name)
    {
        if (!t.IsRef) return name;
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Property && m.Name == name) return m.IlName;
        }
        return name;
    }

    // Hash of an initializer (hot reload treats a change to an existing static initializer as requiring a restart). Constants are hashed by value, everything else by text.
    // declared is the field or the property of the type t that has the initializer, and initial its bound value (null when it was not bound)
    private static string InitializerHash(TypeDeclSym t, Symbol declared, BoundBody? initial, bool isConst)
    {
        string kind = isConst ? "const-field " : "";
        string text;
        ConstValue? c = initial != null ? initial.Const : null;
        if (c != null)
        {
            switch (c.Kind)
            {
                case ConstKind.Null: text = "null"; break;
                case ConstKind.Bool: text = "bool " + (c.B ? "True" : "False"); break;
                case ConstKind.String: text = "string " + c.S; break;
                case ConstKind.Int: text = "int " + c.I; break;
                default: text = NormalizedText(t.File, declared.InitPos, declared.InitEnd); break;
            }
        }
        else text = NormalizedText(t.File, declared.InitPos, declared.InitEnd);
        var h = new Hasher(HashFormat);
        h.Bytes(new Utf8Bytes(kind + text));
        return h.Finish().Key();
    }

    // The token sequence without trivia (whitespace and comments). Token boundaries are marked by length
    private static string NormalizedText(SourceFile file, int pos, int end)
    {
        var tokens = new Lexer(file, new Diagnostics(), pos, end).Tokenize();
        var parts = new List<string>();
        foreach (var t in tokens)
        {
            if (t.Kind == TokenKind.End) continue;
            string piece = file.Slice(t.Pos, t.End);
            parts.Add(new Utf8Bytes(piece).Length + ":" + piece);
        }
        return string.Join("", parts);
    }

    // The seed of the hashes the export makes (Hasher): the version of what they hash. Change it when that changes
    private const int HashFormat = 1;

    // ---- Layout hash (il-spec §14) ----

    // Hash of the sequence of (name, type) of instance fields. Fields of struct type are expanded transitively into their inner layout.
    // The layout hash of the C type table is 32 bits: the first word of the hash
    private string LayoutHash(List<ExField> fields)
    {
        var h = new Hasher(HashFormat);
        foreach (var f in fields)
        {
            if (f.IsStatic) continue;
            HashField(h, f, new List<string>());
        }
        return Strings.Prefix(h.Finish().Key(), 8);
    }

    private void HashField(Hasher h, ExField f, List<string> expanding)
    {
        h.Bytes(new Utf8Bytes(f.Name));
        h.Byte(':');
        string type = f.Type.Text;
        List<ExField>? layout;
        if (!_structLayouts.TryGetValue(type, out layout) || expanding.Contains(type)) h.Bytes(new Utf8Bytes(type));
        else
        {
            expanding.Add(type);
            h.Byte('{');
            foreach (var inner in layout) HashField(h, inner, expanding);
            h.Byte('}');
            expanding.Remove(type);
        }
        h.Byte(';');
    }

    // ---- Types ----

    private ExClass ExportClass(TypeDeclSym t)
    {
        var info = new ExClass();
        info.Name = t.IlName;
        info.File = t.File.Path;
        info.BaseName = t.BaseClass != null ? t.BaseClass.IlName : null;
        info.Fields = CollectFields(t, true);
        info.Methods = CollectMethods(t);
        info.Ctors = BuildCtors(t);
        info.IsRecord = t.DeclKind == DeclKinds.RecordClass;
        for (var b = t.BaseClass; b != null; b = b.BaseClass)
        {
            if (b.IsRef) info.HostValue = true;
        }
        AddInterfaces(info, t);
        info.DisplayName = IlTypes.Display(t.SelfType());
        return info;
    }

    // The interfaces a class implements: those of the program by the name of their entry, and those of the host by their name in the host
    private static void AddInterfaces(ExClass info, TypeDeclSym t)
    {
        foreach (var i in IlTypes.AllInterfaces(t))
        {
            var type = IlTypes.Type(i);
            if (type.Kind == IlTypeKind.HostInterface) info.HostInterfaces.Add(type.Name);
            else info.Interfaces.Add(type.Kind == IlTypeKind.Interface ? type.Name : type.Text);
        }
    }

    // struct / record struct: fields (including positional ones), members, and constructors
    private ExStruct ExportStruct(TypeDeclSym t)
    {
        var info = new ExStruct();
        info.Name = t.IlName;
        var all = CollectFields(t, true);
        foreach (var f in all)
        {
            if (f.IsStatic) info.StaticFields.Add(f);
            else info.Fields.Add(f);
        }
        info.Methods = CollectMethods(t);
        info.Ctors = BuildCtors(t);
        info.IsRecord = t.DeclKind == DeclKinds.RecordStruct;
        info.DisplayName = IlTypes.Display(t.SelfType());
        return info;
    }

    // Copies inherited members into its own table so they can be called through a derived interface type too
    private ExClass ExportInterface(TypeDeclSym t)
    {
        var info = new ExClass();
        info.Name = t.IlName;
        info.IsInterface = true;
        info.LayoutHash = "0";
        info.DisplayName = IlTypes.Display(t.SelfType());
        var owners = new List<TypeDeclSym>();
        owners.Add(t);
        foreach (var i in IlTypes.AllInterfaces(t))
        {
            if (i.Decl != null) owners.Add(i.Decl);
        }
        var names = new List<string>();
        foreach (var owner in owners)
        {
            bool inherited = owner != t;
            foreach (var member in owner.Members)
            {
                foreach (var m in ExportInterfaceMember(member, inherited))
                {
                    int at = names.IndexOf(m.Name);
                    if (at >= 0) info.Methods[at] = m;
                    else
                    {
                        names.Add(m.Name);
                        info.Methods.Add(m);
                    }
                }
            }
        }
        return info;
    }

    private List<ExMethod> ExportInterfaceMember(Symbol member, bool inherited)
    {
        var r = new List<ExMethod>();
        if (member.Kind == SymKind.Property && !member.IsStatic)
        {
            var type = IlTypes.Type(member.Type);
            if (member.HasGetter)
            {
                var g = new ExMethod();
                g.Name = "get_" + member.Name;
                g.CsName = g.Name;
                g.ReturnType = type;
                g.IsAbstract = true;
                r.Add(g);
            }
            if (member.HasSetter || member.IsInit)
            {
                var s = new ExMethod();
                s.Name = "set_" + member.Name;
                s.CsName = s.Name;
                s.Parameters.Add("value");
                s.ParameterTypes.Add(type);
                s.IsAbstract = true;
                r.Add(s);
            }
            return r;
        }
        // A generic method has no entry of its own: its closed instances are members of the interface too
        if (member.Kind == SymKind.Method && member.TypeParams != null && !_openOnly) return r;
        if (member.Kind == SymKind.Method && !(inherited && member.IsStatic) && member.Operator == "")
        {
            var m = new ExMethod();
            m.Name = IlNames.MethodName(member);
            m.CsName = IlNames.CsName(member);
            m.IsStatic = member.IsStatic;
            m.ReturnType = IlTypes.Type(member.Type);
            m.IsAbstract = member.IsStatic ? !member.HasBody : true;
            if (member.Params != null)
            {
                for (int i = 0; i < member.Params.Count; i++)
                {
                    m.Parameters.Add(member.Params[i].Name);
                    m.ParameterTypes.Add(IlTypes.Type(member.Params[i].Type));
                    if (member.Params[i].IsOut) m.OutParameters.Add(member.Params[i].Name);
                }
            }
            Enter(member.Owner, member);
            m.ParameterDefaults = ParameterDefaults(member);
            r.Add(m);
        }
        return r;
    }

    // The default value of each parameter of a method or a constructor (null for a parameter that has none)
    private List<IlExpr?> ParameterDefaults(Symbol fn)
    {
        var r = new List<IlExpr?>();
        var declared = Bodies.Declared(fn);
        if (declared.Params == null) return r;
        foreach (var p in declared.Params) r.Add(Value(_c.Bodies.Default(p)));
        return r;
    }

    // The names the parameters of a method, an operator or a constructor have in its body (the names of their locals)
    private List<string> ParameterNames(Symbol fn)
    {
        var r = new List<string>();
        var declared = Bodies.Declared(fn);
        List<LocalSym>? locals;
        if (_c.Bodies.Params.TryGetValue(declared, out locals))
        {
            foreach (var l in locals) r.Add(l.IlName);
        }
        else if (declared.Params != null)
        {
            foreach (var p in declared.Params) r.Add(p.Name);
        }
        return r;
    }

    private List<ExMethod> CollectMethods(TypeDeclSym t)
    {
        var methods = new List<ExMethod>();
        // Implements an interface property with an auto-implemented property or a field: adds accessors (for reads and writes through the interface)
        if (!t.IsInterface && !t.IsStruct)
        {
            // Accessors already added are counted as "get_X" / "set_X" (the getter and setter may be required by different interfaces)
            var done = new List<string>();
            foreach (var i in IlTypes.AllInterfaces(t))
            {
                foreach (var p in i.Decl!.Members)
                {
                    if (p.Kind != SymKind.Property) continue;
                    var impl = ImplementingMember(t, p.Name);
                    if (impl == null || IlTypes.IsCustomProperty(impl)) continue;
                    var type = IlTypes.Type(impl.Type);
                    if (p.HasGetter && !done.Contains("get_" + p.Name))
                    {
                        done.Add("get_" + p.Name);
                        var g = new ExMethod();
                        g.Name = "get_" + p.Name;
                        g.CsName = g.Name;
                        g.ReturnType = type;
                        var body = new List<IlStat>();
                        body.Add(new IlReturn(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), IlNames.Field(impl), type, null), null));
                        g.Body = new IlBlock(body);
                        methods.Add(g);
                    }
                    if ((p.HasSetter || p.IsInit) && !done.Contains("set_" + p.Name))
                    {
                        done.Add("set_" + p.Name);
                        var s = new ExMethod();
                        s.Name = "set_" + p.Name;
                        s.CsName = s.Name;
                        s.Parameters.Add("value");
                        s.ParameterTypes.Add(type);
                        var body = new List<IlStat>();
                        body.Add(new IlAssign(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), IlNames.Field(impl), type, null), new IlVar("value", type, null), null));
                        s.Body = new IlBlock(body);
                        methods.Add(s);
                    }
                }
            }
        }
        var open = t.Open != null ? t.Open : t;
        // A property whose accessors have bodies becomes get_ / set_ methods
        foreach (var declared in Declared(open))
        {
            if (declared.Kind != SymKind.Property || declared.IsPositional || declared.IsBodiless || declared.IsExpressionBodied) continue;
            bool hasSet = declared.HasSetter || declared.IsInit;
            if (!declared.HasGetter && !hasSet) continue;
            bool isStatic = (declared.Modifiers & Mods.Static) != 0;
            var prop = In(t, declared)!;
            var type = IlTypes.Type(prop.Type);
            for (int k = 0; k < 2; k++)
            {
                bool isGet = declared.SetterFirst ? k == 1 : k == 0;
                if (isGet ? !declared.HasGetter : !hasSet) continue;
                var x = new ExMethod();
                x.Name = (isGet ? "get_" : "set_") + declared.Name;
                x.CsName = x.Name;
                x.IsStatic = isStatic;
                if (!isGet)
                {
                    x.Parameters.Add("value");
                    x.ParameterTypes.Add(type);
                }
                x.ReturnType = isGet ? type : IlType.Void;
                Enter(t, isGet ? prop : null);
                x.Body = Lowered(isGet ? _c.Bodies.Getter(declared) : _c.Bodies.Setter(declared));
                methods.Add(x);
            }
        }
        // An expression-bodied property (`int X => ...`) has only a getter
        foreach (var declared in Declared(open))
        {
            if (declared.Kind != SymKind.Property || !declared.IsExpressionBodied) continue;
            var x = new ExMethod();
            x.Name = "get_" + declared.Name;
            x.CsName = x.Name;
            x.IsStatic = (declared.Modifiers & Mods.Static) != 0;
            var prop = In(t, declared)!;
            x.ReturnType = IlTypes.Type(prop.Type);
            Enter(t, prop);
            x.Body = Lowered(_c.Bodies.Getter(declared));
            methods.Add(x);
        }
        // A user operator is a static method with an IL name (`__add`; overloads are `__mul__V__float` …)
        foreach (var declared in Declared(open))
        {
            if (declared.Kind != SymKind.Method || declared.Operator == "") continue;
            var op = In(t, declared)!;
            var meta = IlNames.OperatorName(op);
            if (meta == null) continue;
            var x = new ExMethod();
            x.Name = meta;
            x.CsName = x.Name;
            x.IsStatic = true;
            x.Parameters = ParameterNames(declared);
            x.ReturnType = IlTypes.Type(op.Type);
            if (op.Params != null)
            {
                foreach (var p in op.Params) x.ParameterTypes.Add(IlTypes.Type(p.Type));
            }
            Enter(t, op);
            x.Body = Lowered(_c.Bodies.Body(declared));
            methods.Add(x);
        }
        foreach (var declared in Declared(open))
        {
            if (declared.Kind != SymKind.Method || declared.Operator != "") continue;
            var sym = In(t, declared)!;
            // A generic method has IL only where it is closed (ExportClosedMethod): its body is taken once here, for what the binder refused in it
            if (sym.TypeParams != null)
            {
                if (t.Open != null) continue;
                bool openOnly = _openOnly;
                _openOnly = true;
                ExportMethod(t, sym);
                _openOnly = openOnly;
                continue;
            }
            methods.Add(ExportMethod(t, sym));
        }
        return methods;
    }

    // The members the type declares, in the order they are declared. The closed instances of its generic methods, which are members of it too
    // (and are made while its bodies are turned into IL), are not among them
    private static List<Symbol> Declared(TypeDeclSym t)
    {
        var r = new List<Symbol>();
        foreach (var m in t.Members)
        {
            if (m.MethodArgs == null) r.Add(m);
        }
        return r;
    }

    // The method sym of the type t (a method of a closed type, or a closed generic method, has the body of the generic declaration)
    private ExMethod ExportMethod(TypeDeclSym t, Symbol sym)
    {
        var declared = Bodies.Declared(sym);
        var x = new ExMethod();
        x.Name = IlNames.MethodName(sym);
        x.CsName = IlNames.CsName(sym);
        x.IsStatic = (declared.Modifiers & Mods.Static) != 0;
        x.Parameters = ParameterNames(declared);
        if (declared.Params != null)
        {
            for (int i = 0; i < declared.Params.Count && i < x.Parameters.Count; i++)
            {
                if (declared.Params[i].IsOut) x.OutParameters.Add(x.Parameters[i]);
            }
        }
        x.ReturnType = IlTypes.Type(sym.Type);
        if (sym.Params != null)
        {
            foreach (var p in sym.Params) x.ParameterTypes.Add(IlTypes.Type(p.Type));
        }
        x.IsAbstract = (declared.Modifiers & Mods.Abstract) != 0 || t.IsInterface && !declared.HasBody;
        Enter(t, sym);
        x.Body = Lowered(_c.Bodies.Body(declared));
        x.ParameterDefaults = ParameterDefaults(declared);
        return x;
    }

    // A property or field with the same name declared by the type itself (implicit implementation of an interface property)
    private static Symbol? ImplementingMember(TypeDeclSym t, string name)
    {
        var list = t.Lookup(name);
        if (list == null) return null;
        foreach (var s in list)
        {
            if (s.Kind == SymKind.Property || s.Kind == SymKind.Field) return s;
        }
        return null;
    }

    // The type of a positional parameter as a value. A parameter whose type is not known has none
    private static IlType? ParameterValueType(IlType type)
    {
        return type == IlType.Unknown ? null : type;
    }

    // The positional constructor of a record with a parameter list (the Declarer makes one for each)
    private static Symbol PositionalCtor(TypeDeclSym t)
    {
        foreach (var c in t.Ctors)
        {
            if (c.IsPositional) return c;
        }
        return null!;
    }

    private List<ExCtor> BuildCtors(TypeDeclSym t)
    {
        var r = new List<ExCtor>();
        var open = t.Open != null ? t.Open : t;
        if (t.IsRecord && open.RecordParams != null && open.RecordParams.Count > 0)
        {
            // Positional constructor: assigns to fields in declaration order. The initializers of the instance members read its parameters by these names
            var ctor = new ExCtor();
            var body = new List<IlStat>();
            ctor.Parameters = ParameterNames(PositionalCtor(open));
            for (int i = 0; i < open.RecordParams.Count; i++)
            {
                string name = open.RecordParams[i].Name;
                ctor.ParameterTypes.Add(t.RecordParams != null && i < t.RecordParams.Count ? IlTypes.Type(t.RecordParams[i].Type) : IlType.Unknown);
                ctor.ParameterFields.Add(RecordFieldName(t, name));
                body.Add(new IlAssign(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), RecordField(t, name), ParameterValueType(ctor.ParameterTypes[i]), null), new IlVar(ctor.Parameters[i], ParameterValueType(ctor.ParameterTypes[i]), null), null));
            }
            ctor.Body = new IlBlock(body);
            Enter(t, null);
            foreach (var p in open.RecordParams) ctor.ParameterDefaults.Add(Value(_c.Bodies.Default(p)));
            ctor.Name = t.IsStruct ? "ctor" : "new";
            r.Add(ctor);
            return r;
        }
        // A parameterless struct constructor is rejected by the compliance check. Only instance constructors with parameters
        foreach (var declared in open.Ctors)
        {
            if (declared.IsPositional) continue;
            var ctor = new ExCtor();
            ctor.Parameters = ParameterNames(declared);
            var made = In(t, declared)!;
            if (made.Params != null)
            {
                foreach (var p in made.Params) ctor.ParameterTypes.Add(IlTypes.Type(p.Type));
            }
            Enter(t, made);
            // An expression body (`C(int x) => X = x;`) is an expression in statement position
            ctor.Body = Lowered(_c.Bodies.Body(declared));
            ctor.ParameterDefaults = ParameterDefaults(declared);
            ctor.Name = IlNames.CtorName(made);
            r.Add(ctor);
        }
        return r;
    }
}
