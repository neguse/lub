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
    public IlExpr? Init;
    public string? InitHash;
    // Statics and consts read directly by static initializers ("type\nfield")
    public List<string> Reads = new List<string>();

    public ExField(string name, IlType type, bool isStatic, IlExpr? init, string? initHash)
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
    public string Name = "";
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
    // The type and the function whose body is being built (null outside one), and the member it is written in.
    // The type is one the program declares or a closed instance of a generic one, and the function likewise: the syntax is that of the declaration,
    // and what is built from it is closed with the type arguments of the instance (Instantiator)
    private TypeDeclSym? _decl;
    private Symbol? _function;
    private Node? _member;
    // The bound tree of each body of a generic declaration, built once for all its instances (null: the builder refused it)
    private readonly Dictionary<Node, BoundBlock?> _open = new Dictionary<Node, BoundBlock?>();
    // How many temporaries the builder made in each of them, and in the body being built
    private readonly Dictionary<Node, int> _openTemps = new Dictionary<Node, int>();
    private int _temps;
    // Building the bodies of a generic declaration itself: only what the builder refuses is taken, since a generic has IL only where it is closed
    private bool _openOnly;
    // What each type and each interface of the program is exported as (a closed instance too)
    private readonly Dictionary<TypeDeclSym, ExStruct> _structs = new Dictionary<TypeDeclSym, ExStruct>();
    private readonly Dictionary<TypeDeclSym, ExClass> _classes = new Dictionary<TypeDeclSym, ExClass>();
    // IL that breaks a rule of the compiler (ExportResult.InternalErrors)
    private readonly List<string> _internal = new List<string>();
    private readonly List<int> _emitted = new List<int>();
    // Struct type (display name) → (name, type) of instance fields. Used to expand into structs for the layout hash
    private readonly Dictionary<string, List<ExField>> _structLayouts = new Dictionary<string, List<ExField>>();
    // What has no IL because the bound tree has no node for it (in statement blocks, expression bodies, initial values, default values, base arguments, top-level statements).
    // The compile reports each as TCS1001 (Session)
    public readonly List<Refusal> Refused = new List<Refusal>();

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
        // Decide IL local names (renaming locals that share a name with a reserved word, LocalNames)
        var reserved = LocalNames.ReservedTypeNames(_c);
        foreach (var i in _emitted) LocalNames.AssignUnit(_c.Units[i], reserved);

        // Every type the program declares that is not generic, in the order of the files. A generic one has IL only where it is closed:
        // its bodies are built here once, for what the builder refuses in them
        Instances.CloseDeclarations();
        var declared = new List<TypeDeclSym>();
        foreach (var i in _emitted) CollectTypes(_c.Units[i], declared, true, true, false);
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
            var ordered = new List<TypeDeclSym>();
            InOrder(_c.Units[i], null, _c.Files[i], ordered);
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
            CollectTypes(_c.Units[i], enums, false, false, true);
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

        var topLevel = new List<Node>();
        Node? topLevelUnit = null;
        foreach (var i in _emitted)
        {
            var ordered = new List<TypeDeclSym>();
            InOrder(_c.Units[i], null, _c.Files[i], ordered);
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
            var unit = _c.Units[i];
            if (unit.List2 != null && unit.List2.Count > 0)
            {
                foreach (var st in unit.List2) topLevel.Add(st);
                topLevelUnit = unit;
            }
        }
        foreach (var c in result.Classes)
        {
            if (!c.IsInterface) c.LayoutHash = LayoutHash(c.Fields);
        }
        if (topLevelUnit != null)
        {
            Enter(null, null, topLevelUnit);
            var main = new ExMethod();
            main.Name = "Main";
            main.IsStatic = true;
            main.Body = Stats(null, topLevel);
            main.ReturnType = topLevelUnit.Type != null ? IlTypes.Type(topLevelUnit.Type) : IlType.Void;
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

    private static bool HasComputedStaticInit(List<ExField> fields)
    {
        foreach (var f in fields)
        {
            if (f.IsStatic && f.Init != null && !IsConstant(f.Init)) return true;
        }
        return false;
    }

    // A combination of literals
    private static bool IsConstant(IlExpr e)
    {
        if (e is IlLit) return true;
        if (e is IlParen p) return IsConstant(p.E);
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
            var nodes = new List<Node>();
            var depths = new List<int>();
            CollectUses(_c.Units[i], 0, nodes, depths);
            SortByPosition(nodes, depths);
            foreach (var n in nodes)
            {
                if (!UseForeign(n, result, enums)) return;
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

    private void CollectUses(Node n, int depth, List<Node> nodes, List<int> depths)
    {
        if (n.Kind == NodeKind.Call || n.Kind == NodeKind.Member || n.Kind == NodeKind.Name || n.Kind == NodeKind.New || n.Kind == NodeKind.TypeName)
        {
            nodes.Add(n);
            depths.Add(depth);
        }
        if (n.A != null) CollectUses(n.A, depth + 1, nodes, depths);
        if (n.B != null) CollectUses(n.B, depth + 1, nodes, depths);
        if (n.C != null) CollectUses(n.C, depth + 1, nodes, depths);
        if (n.D != null) CollectUses(n.D, depth + 1, nodes, depths);
        if (n.List != null)
        {
            foreach (var x in n.List) CollectUses(x, depth + 1, nodes, depths);
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2) CollectUses(x, depth + 1, nodes, depths);
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3) CollectUses(x, depth + 1, nodes, depths);
        }
    }

    // Ascending by position; at the same position, shallower first (insertion sort keeps the order of equal keys)
    private static void SortByPosition(List<Node> nodes, List<int> depths)
    {
        for (int i = 1; i < nodes.Count; i++)
        {
            var x = nodes[i];
            int d = depths[i];
            int j = i - 1;
            while (j >= 0 && (nodes[j].Pos > x.Pos || nodes[j].Pos == x.Pos && depths[j] > d))
            {
                nodes[j + 1] = nodes[j];
                depths[j + 1] = depths[j];
                j--;
            }
            nodes[j + 1] = x;
            depths[j + 1] = d;
        }
    }

    // false: failure (a host overload with the same name); adds a diagnostic and aborts
    private bool UseForeign(Node n, ExportResult result, List<ExEnum> enums)
    {
        // The type syntax of declarations (field and parameter types) also uses host types
        if (n.Kind == NodeKind.TypeName)
        {
            if (n.Type != null && n.Type.Decl != null && n.Type.Decl.IsRef) ForeignType(n.Type, result, enums);
            return true;
        }
        if (n.Kind == NodeKind.Name || n.Kind == NodeKind.Member)
        {
            if (n.Info == RefKind.Type && n.Type != null && n.Type.Decl != null && n.Type.Decl.IsRef)
            {
                ForeignType(n.Type, result, enums);
                return true;
            }
        }
        var sym = n.Sym;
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
            var decl = sym.Decl;
            for (int i = 0; i < sym.Params.Count; i++)
            {
                var p = sym.Params[i];
                IlExpr? dflt = null;
                if (decl != null && decl.List != null && i < decl.List.Count && decl.List[i].B != null && decl.List[i].B!.Type != null)
                {
                    Enter(sym.Owner, null, decl);
                    dflt = Expr(decl.List[i].B, p.Type);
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
        for (int i = 0; i < _c.Files.Count; i++)
        {
            if (_c.Files[i].IsRef) HostSurfaceTypes(_c.Units[i], result);
        }
    }

    private void HostSurfaceTypes(Node container, ExportResult result)
    {
        if (container.List == null) return;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Namespace)
            {
                HostSurfaceTypes(n, result);
                continue;
            }
            var t = n.TypeDecl;
            if (t == null) continue;
            if ((t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.Interface) && t.TypeParams.Count == 0)
            {
                bool iface = t.DeclKind == DeclKinds.Interface;
                foreach (var m in t.Members)
                {
                    if (m.Kind != SymKind.Method || m.Decl == null || m.Decl.Kind != NodeKind.Method) continue;
                    if (iface ? m.IsStatic : !m.IsStatic || !m.Decl.Has(Mods.Public)) continue;
                    result.HostFunctions.Add(new ExHostFunction(RefTypePath(t) + "." + m.IlName, IlTypes.Display(t.SelfType()), m.Name));
                }
            }
            HostSurfaceTypes(n, result);
        }
    }

    private void CollectTypes(Node container, List<TypeDeclSym> into, bool structs, bool classes, bool enums)
    {
        if (container.List == null) return;
        foreach (var n in container.List)
        {
            if (n.Kind == NodeKind.Namespace)
            {
                CollectTypes(n, into, structs, classes, enums);
                continue;
            }
            if (n.Kind != NodeKind.TypeDecl || n.TypeDecl == null) continue;
            var t = n.TypeDecl;
            if (structs && t.IsStruct) into.Add(t);
            if (classes && (t.DeclKind == DeclKinds.Class || t.DeclKind == DeclKinds.RecordClass || t.IsInterface)) into.Add(t);
            if (enums && t.IsEnum) into.Add(t);
            CollectTypes(n, into, structs, classes, enums);
        }
    }

    // The types of a file in the order they are exported: each declared type, the types nested in it, and then the closed instances of the generic types nested in it;
    // after the declared types of the file, the closed instances of its other generic types
    private void InOrder(Node container, TypeDeclSym? outer, SourceFile file, List<TypeDeclSym> into)
    {
        if (container.List != null)
        {
            foreach (var n in container.List)
            {
                if (n.Kind == NodeKind.Namespace)
                {
                    InOrder(n, outer, file, into);
                    continue;
                }
                if (n.Kind != NodeKind.TypeDecl || n.TypeDecl == null) continue;
                into.Add(n.TypeDecl);
                InOrder(n, n.TypeDecl, file, into);
            }
        }
        if (container.Kind == NodeKind.Namespace) return;
        foreach (var t in Instances.Types)
        {
            if (t.Outer == outer && t.Decl.File == file) into.Add(t);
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
        var m = closed.Decl!;
        var x = ExportMethod(owner, m, closed);
        ExStruct? st;
        ExClass? cls;
        if (_structs.TryGetValue(owner, out st)) st.Methods.Add(x);
        else if (_classes.TryGetValue(owner, out cls)) cls.Methods.Add(x);
    }

    // ---- IL build context ----

    private void Enter(TypeDeclSym? type, Symbol? function, Node unitOrMember)
    {
        _decl = type;
        _function = function;
        _member = unitOrMember;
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

    // Everything the export turns from syntax into IL is one of these: a body of statements (a method, a constructor, an accessor, the top-level statements),
    // a body that is one expression (`=> e`), or an expression that is not in a body (the initial value of a field, the default value of a parameter).
    // Each goes bound tree → patterns → order → copies → IL. One the builder refuses has no IL (null), and what it refused is in Refused
    private BoundBuilder Builder()
    {
        return new BoundBuilder(_member);
    }

    private IlBlock? Ordered(BoundBlock? bound)
    {
        if (bound == null || _openOnly) return null;
        if (Instances.Any)
        {
            var closing = new Instantiator(Instances, TypeArgs, MethodArgs, _temps);
            bound = closing.Body(bound);
            foreach (var r in closing.Refused) Refused.Add(r);
            if (closing.Refused.Count > 0 || Instances.Error != "") return null;
        }
        var order = new Order(_function);
        var ordered = order.Body(new LowerPatterns().Body(bound));
        var broken = order.Violation(ordered);
        if (broken != "")
        {
            _internal.Add("order: " + broken);
            return null;
        }
        var gen = new IlGen();
        var il = gen.Block(new Copy(_function).Body(ordered));
        foreach (var what in gen.Unmapped) _internal.Add("IlGen: " + what);
        return il;
    }

    // The bound tree of a body, by the syntax it is built from (key). The body of a generic declaration is built once for all its instances.
    // What the builder refused goes to Refused (a refusal in a generic body is reported once, since every instance is refused where the body is)
    private bool Built(Node? key, out BoundBlock? bound)
    {
        bound = null;
        if (key == null || _decl == null || !(_decl.Open != null || _decl.TypeParams.Count > 0 || _function != null && (_function.MethodArgs != null || _function.TypeParams != null))) return false;
        if (!_open.TryGetValue(key, out bound)) return false;
        _temps = _openTemps[key];
        return true;
    }

    private BoundBlock? Keep(Node? key, BoundBuilder builder, BoundBlock? bound)
    {
        if (bound == null)
        {
            foreach (var r in builder.Refused) Refused.Add(r);
        }
        _temps = builder.Temps;
        if (key != null && _decl != null && (_decl.Open != null || _decl.TypeParams.Count > 0 || _function != null && (_function.MethodArgs != null || _function.TypeParams != null)))
        {
            _open[key] = bound;
            _openTemps[key] = _temps;
        }
        return bound;
    }

    // A body of statements: a block (body is its node), or the top-level statements
    private IlBlock? Stats(Node? body, List<Node>? statements)
    {
        BoundBlock? bound;
        if (!Built(body, out bound))
        {
            var builder = Builder();
            bound = Keep(body, builder, builder.Body(statements));
        }
        return Ordered(bound);
    }

    // An expression that is not in a body: the body that returns it, and then the value that body returns.
    // When the order pass needs statements before the value, the value is the IlIife of those statements.
    // place is the type of where the value goes as the declaration has it, when the caller knows it
    private IlExpr? Expr(Node? e, TypeSym? place)
    {
        if (e == null) return null;
        BoundBlock? bound;
        if (!Built(e, out bound))
        {
            var builder = Builder();
            var value = builder.Value(e, place);
            if (value != null)
            {
                var stats = new List<BoundStat>();
                stats.Add(new BoundReturn(value, value.Origin));
                bound = new BoundBlock(stats);
            }
            Keep(e, builder, bound);
        }
        var block = Ordered(bound);
        if (block == null) return null;
        if (block.Stats.Count == 1 && block.Stats[0] is IlReturn only && only.Value != null) return only.Value;
        return IlTyping.Iife(block.Stats, null);
    }

    // A body that is one expression: with returns the return of its value (a get accessor, a method that gives a value),
    // and without it the expression in statement position (a set accessor, a constructor, a method that gives none)
    private IlBlock? ExpressionBody(Node expr, bool returns)
    {
        BoundBlock? bound;
        if (!Built(expr, out bound))
        {
            var builder = Builder();
            bound = Keep(expr, builder, builder.ExpressionBody(expr, returns));
        }
        return Ordered(bound);
    }

    // ---- field ----

    // Instance / static fields and auto-implemented properties. For a positional record, the parameters come first
    private List<ExField> CollectFields(TypeDeclSym t, bool withInitializers)
    {
        var fields = new List<ExField>();
        var decl = t.Decl;
        if (t.IsRecord && decl.A != null && decl.A.List != null && t.RecordParams != null)
        {
            for (int i = 0; i < decl.A.List.Count && i < t.RecordParams.Count; i++)
                fields.Add(new ExField(RecordFieldName(t, decl.A.List[i].Text), IlTypes.Type(t.RecordParams[i].Type), false, null, null));
        }
        if (decl.List == null) return fields;
        foreach (var m in decl.List)
        {
            if (m.Kind == NodeKind.Field && m.List != null)
            {
                foreach (var v in m.List)
                {
                    var sym = In(t, v.Sym);
                    // A struct const is folded to its value where used and is not part of the value layout
                    if (sym != null && sym.IsConst && t.IsStruct) continue;
                    bool isStatic = sym != null ? sym.IsStatic || sym.IsConst : m.Has(Mods.Static);
                    IlExpr? init = null;
                    if (withInitializers && v.A != null && v.A.Type != null)
                    {
                        // Instance initializers run inside the constructor, so type-argument defaults are read from the constructor arguments
                        Enter(t, null, m);
                        init = Expr(v.A, v.Sym != null ? v.Sym.Type : null);
                    }
                    var field = new ExField(sym != null ? FieldName(t, sym) : v.Text, sym != null ? IlTypes.Type(sym.Type) : IlType.Unknown, isStatic, init, v.A != null ? InitializerHash(v.A, m.Has(Mods.Const)) : null);
                    if (isStatic) StaticReads(t, v.A, field.Reads);
                    fields.Add(field);
                }
            }
            else if (m.Kind == NodeKind.Property && IsAutoProperty(m))
            {
                var sym = In(t, m.Sym);
                bool isStatic = m.Has(Mods.Static);
                IlExpr? init = null;
                if (withInitializers && m.D != null && m.D.Type != null)
                {
                    Enter(t, null, m);
                    init = Expr(m.D, m.Sym != null ? m.Sym.Type : null);
                }
                var initNode = m.D;
                var field = new ExField(sym != null ? FieldName(t, sym) : m.Text, sym != null ? IlTypes.Type(sym.Type) : IlType.Unknown, isStatic, init, initNode != null ? InitializerHash(initNode, false) : null);
                if (isStatic) StaticReads(t, initNode, field.Reads);
                fields.Add(field);
            }
        }
        return fields;
    }

    // Collects static fields, auto-implemented properties, and consts looked up by name in the expression
    // t is the type the initializer is of: a static of the generic type it closes is its own
    private static void StaticReads(TypeDeclSym t, Node? n, List<string> reads)
    {
        if (n == null) return;
        var sym = n.Sym;
        if (sym != null && sym.Owner != null && (sym.Kind == SymKind.Field || sym.Kind == SymKind.Property) && (sym.IsStatic || sym.IsConst))
        {
            var owner = sym.Owner == t.Open ? t : sym.Owner;
            string key = owner.IlName + "\n" + FieldName(owner, sym);
            if (!reads.Contains(key)) reads.Add(key);
        }
        StaticReads(t, n.A, reads);
        StaticReads(t, n.B, reads);
        StaticReads(t, n.C, reads);
        StaticReads(t, n.D, reads);
        StaticReadsIn(t, n.List, reads);
        StaticReadsIn(t, n.List2, reads);
        StaticReadsIn(t, n.List3, reads);
    }

    private static void StaticReadsIn(TypeDeclSym t, List<Node>? list, List<string> reads)
    {
        if (list == null) return;
        foreach (var n in list) StaticReads(t, n, reads);
    }

    // Properties whose accessors have no body (excluding expression-bodied properties). B = get, C = set / init, D = initializer
    private static bool IsAutoProperty(Node p)
    {
        if (p.Value == 1) return false;
        if (p.B == null && p.C == null) return false;
        return (p.B == null || p.B.A == null && p.B.B == null) && (p.C == null || p.C.A == null && p.C.B == null);
    }

    // For classes of --ref (host) types, field names also follow the host rules
    private static string FieldName(TypeDeclSym t, Symbol sym)
    {
        return t.IsRef ? sym.IlName : sym.Name;
    }

    // Fields for the parameters of a positional record (for --ref types, the host name of the property)
    private static string RecordFieldName(TypeDeclSym t, string name)
    {
        if (!t.IsRef) return name;
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Property && m.Name == name) return m.IlName;
        }
        return name;
    }

    // Hash of an initializer (hot reload treats a change to an existing static initializer as requiring a restart). Constants are hashed by value, everything else by text
    public static string InitializerHash(Node init, bool isConst)
    {
        string kind = isConst ? "const-field " : "";
        string text;
        if (init.HasConst && init.Const != null)
        {
            switch (init.Const.Kind)
            {
                case ConstKind.Null: text = "null"; break;
                case ConstKind.Bool: text = "bool " + (init.Const.B ? "True" : "False"); break;
                case ConstKind.String: text = "string " + init.Const.S; break;
                case ConstKind.Int: text = "int " + init.Const.I; break;
                default: text = NormalizedText(init); break;
            }
        }
        else text = NormalizedText(init);
        return Hash64(kind + text);
    }

    // The token sequence without trivia (whitespace and comments). Token boundaries are marked by length
    private static string NormalizedText(Node init)
    {
        var tokens = new Lexer(init.File, new Diagnostics(), init.Pos, init.End).Tokenize();
        var parts = new List<string>();
        foreach (var t in tokens)
        {
            if (t.Kind == TokenKind.End) continue;
            string piece = init.File.Slice(t.Pos, t.End);
            parts.Add(new Utf8Bytes(piece).Length + ":" + piece);
        }
        return string.Join("", parts);
    }

    // FNV-1a (two 32-bit halves; cryptographic strength is not needed). int arithmetic wraps at 32 bits (the C backend has no uint)
    private const int FnvOffset = -2128831035;
    private const int FnvPrime = 16777619;

    public static string Hash64(string s)
    {
        var u = new Utf8Bytes(s);
        int a = FnvOffset;
        int b = FnvOffset;
        for (int i = 0; i < u.Length; i++)
        {
            a = (a ^ u[i]) * FnvPrime;
            b = (b ^ u[u.Length - 1 - i]) * FnvPrime;
        }
        return Hex8(a) + Hex8(b);
    }

    private static string Hex8(int v)
    {
        const string digits = "0123456789abcdef";
        var d = new Utf8Bytes(digits);
        var parts = new List<string>();
        for (int shift = 28; shift >= 0; shift -= 4)
        {
            int nibble = (v >> shift) & 15;
            parts.Add(d.Slice(nibble, 1).ToString());
        }
        return string.Join("", parts);
    }

    // ---- Layout hash (il-spec §14) ----

    // FNV-1a of the sequence of (name, type) of instance fields. Fields of struct type are expanded transitively into their inner layout
    private string LayoutHash(List<ExField> fields)
    {
        int h = FnvOffset;
        foreach (var f in fields)
        {
            if (f.IsStatic) continue;
            h = HashText(h, f.Name + ":");
            h = HashType(h, f.Type.Text, new List<string>());
            h = (h ^ ';') * FnvPrime;
        }
        return Hex8(h);
    }

    private static int HashText(int h, string s)
    {
        var u = new Utf8Bytes(s);
        for (int i = 0; i < u.Length; i++) h = (h ^ u[i]) * FnvPrime;
        return h;
    }

    private int HashType(int h, string type, List<string> expanding)
    {
        List<ExField>? layout;
        if (!_structLayouts.TryGetValue(type, out layout) || expanding.Contains(type)) return HashText(h, type);
        expanding.Add(type);
        h = (h ^ '{') * FnvPrime;
        foreach (var f in layout)
        {
            h = HashText(h, f.Name + ":");
            h = HashType(h, f.Type.Text, expanding);
            h = (h ^ ';') * FnvPrime;
        }
        h = (h ^ '}') * FnvPrime;
        expanding.Remove(type);
        return h;
    }

    // ---- Types ----

    private ExClass ExportClass(TypeDeclSym t)
    {
        var info = new ExClass();
        info.Name = t.IlName;
        info.File = t.Decl.File.Path;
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
                g.ReturnType = type;
                g.IsAbstract = true;
                r.Add(g);
            }
            if (member.HasSetter || member.IsInit)
            {
                var s = new ExMethod();
                s.Name = "set_" + member.Name;
                s.Parameters.Add("value");
                s.ParameterTypes.Add(type);
                s.IsAbstract = true;
                r.Add(s);
            }
            return r;
        }
        // A generic method has no entry of its own: its closed instances are members of the interface too
        if (member.Kind == SymKind.Method && member.TypeParams != null && !_openOnly) return r;
        if (member.Kind == SymKind.Method && !(inherited && member.IsStatic) && member.Decl != null && member.Decl.Kind == NodeKind.Method)
        {
            var decl = member.Decl;
            var m = new ExMethod();
            m.Name = IlNames.MethodName(member);
            m.IsStatic = member.IsStatic;
            m.ReturnType = IlTypes.Type(member.Type);
            m.IsAbstract = member.IsStatic ? decl.B == null && decl.C == null : true;
            if (member.Params != null)
            {
                for (int i = 0; i < member.Params.Count; i++)
                {
                    m.Parameters.Add(member.Params[i].Name);
                    m.ParameterTypes.Add(IlTypes.Type(member.Params[i].Type));
                    if (member.Params[i].IsOut) m.OutParameters.Add(member.Params[i].Name);
                }
            }
            Enter(member.Owner, member, decl);
            m.ParameterDefaults = ParameterDefaults(decl);
            r.Add(m);
        }
        return r;
    }

    private List<IlExpr?> ParameterDefaults(Node fn)
    {
        var r = new List<IlExpr?>();
        if (fn.List == null) return r;
        foreach (var p in fn.List) r.Add(p.B != null ? Expr(p.B, p.Local != null ? p.Local.Type : null) : null);
        return r;
    }

    private List<ExMethod> CollectMethods(TypeDeclSym t)
    {
        var methods = new List<ExMethod>();
        var decl = t.Decl;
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
                        g.ReturnType = type;
                        var body = new List<IlStat>();
                        body.Add(new IlReturn(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), impl.Name, type, null), null));
                        g.Body = new IlBlock(body);
                        methods.Add(g);
                    }
                    if ((p.HasSetter || p.IsInit) && !done.Contains("set_" + p.Name))
                    {
                        done.Add("set_" + p.Name);
                        var s = new ExMethod();
                        s.Name = "set_" + p.Name;
                        s.Parameters.Add("value");
                        s.ParameterTypes.Add(type);
                        var body = new List<IlStat>();
                        body.Add(new IlAssign(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), impl.Name, type, null), new IlVar("value", type, null), null));
                        s.Body = new IlBlock(body);
                        methods.Add(s);
                    }
                }
            }
        }
        if (decl.List == null) return methods;
        // A property whose accessors have bodies becomes get_ / set_ methods
        foreach (var m in decl.List)
        {
            if (m.Kind != NodeKind.Property || IsAutoProperty(m) || m.Value == 1 || (m.B == null && m.C == null)) continue;
            bool isStatic = m.Has(Mods.Static);
            var prop = In(t, m.Sym);
            var type = prop != null ? IlTypes.Type(prop.Type) : IlType.Unknown;
            var accessors = new List<Node>();
            if (m.B != null) accessors.Add(m.B);
            if (m.C != null) accessors.Add(m.C);
            if (m.B != null && m.C != null && m.C.Pos < m.B.Pos)
            {
                accessors.Clear();
                accessors.Add(m.C);
                accessors.Add(m.B);
            }
            foreach (var acc in accessors)
            {
                bool isGet = acc == m.B;
                var x = new ExMethod();
                x.Name = (isGet ? "get_" : "set_") + m.Text;
                x.IsStatic = isStatic;
                if (!isGet)
                {
                    x.Parameters.Add("value");
                    x.ParameterTypes.Add(type);
                }
                x.ReturnType = isGet ? type : IlType.Void;
                Enter(t, isGet ? prop : null, acc);
                if (acc.A != null) x.Body = Stats(acc.A, acc.A.List);
                else if (acc.B != null) x.Body = ExpressionBody(acc.B, isGet);
                methods.Add(x);
            }
        }
        // An expression-bodied property (`int X => ...`) has only a getter
        foreach (var m in decl.List)
        {
            if (m.Kind != NodeKind.Property || m.Value != 1 || m.B == null || m.B.B == null) continue;
            bool isStatic = m.Has(Mods.Static);
            var x = new ExMethod();
            x.Name = "get_" + m.Text;
            x.IsStatic = isStatic;
            var prop = In(t, m.Sym);
            x.ReturnType = prop != null ? IlTypes.Type(prop.Type) : IlType.Unknown;
            Enter(t, prop, m.B);
            x.Body = ExpressionBody(m.B.B, true);
            methods.Add(x);
        }
        // A user operator is a static method with an IL name (`__add`; overloads are `__mul__V__float` …)
        foreach (var m in decl.List)
        {
            if (m.Kind != NodeKind.OperatorDecl) continue;
            var op = In(t, m.Sym);
            var meta = IlNames.OperatorName(m, op);
            if (meta == null) continue;
            var x = new ExMethod();
            x.Name = meta;
            x.IsStatic = true;
            if (m.List != null)
            {
                foreach (var p in m.List) x.Parameters.Add(IlNames.ParamName(p));
            }
            x.ReturnType = op != null ? IlTypes.Type(op.Type) : IlType.Unknown;
            if (op != null && op.Params != null)
            {
                foreach (var p in op.Params) x.ParameterTypes.Add(IlTypes.Type(p.Type));
            }
            Enter(t, op, m);
            if (m.B != null) x.Body = Stats(m.B, m.B.List);
            else if (m.C != null) x.Body = ExpressionBody(m.C, true);
            methods.Add(x);
        }
        foreach (var m in decl.List)
        {
            if (m.Kind != NodeKind.Method) continue;
            var sym = In(t, m.Sym);
            // A generic method has IL only where it is closed (ExportClosedMethod): its body is built once here, for what the builder refuses in it
            if (sym != null && sym.TypeParams != null)
            {
                if (t.Open != null) continue;
                bool open = _openOnly;
                _openOnly = true;
                ExportMethod(t, m, sym);
                _openOnly = open;
                continue;
            }
            methods.Add(ExportMethod(t, m, sym));
        }
        return methods;
    }

    // The method the syntax m declares, as the member sym of t (a method of a closed type, or a closed generic method, has the syntax of the generic declaration)
    private ExMethod ExportMethod(TypeDeclSym t, Node m, Symbol? sym)
    {
        var x = new ExMethod();
        x.Name = sym != null ? IlNames.MethodName(sym) : m.Text;
        x.IsStatic = m.Has(Mods.Static);
        if (m.List != null)
        {
            foreach (var p in m.List)
            {
                x.Parameters.Add(IlNames.ParamName(p));
                if (p.Has(Mods.Out)) x.OutParameters.Add(IlNames.ParamName(p));
            }
        }
        x.ReturnType = sym != null ? IlTypes.Type(sym.Type) : IlType.Void;
        if (sym != null && sym.Params != null)
        {
            foreach (var p in sym.Params) x.ParameterTypes.Add(IlTypes.Type(p.Type));
        }
        x.IsAbstract = m.Has(Mods.Abstract) || t.IsInterface && m.B == null && m.C == null;
        Enter(t, sym, m);
        x.Body = MethodBody(m, sym);
        x.ParameterDefaults = ParameterDefaults(m);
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

    private IlBlock? MethodBody(Node m, Symbol? sym)
    {
        if (m.B != null) return Stats(m.B, m.B.List);
        if (m.C == null) return null;
        return ExpressionBody(m.C, !(sym != null && sym.Type.Kind == TypeKind.Void));
    }

    private List<ExCtor> BuildCtors(TypeDeclSym t)
    {
        var r = new List<ExCtor>();
        var decl = t.Decl;
        if (t.IsRecord && decl.A != null && decl.A.List != null && decl.A.List.Count > 0)
        {
            // Positional constructor: assigns to fields in declaration order
            var ctor = new ExCtor();
            var body = new List<IlStat>();
            for (int i = 0; i < decl.A.List.Count; i++)
            {
                var p = decl.A.List[i];
                ctor.Parameters.Add(p.Text);
                ctor.ParameterTypes.Add(t.RecordParams != null && i < t.RecordParams.Count ? IlTypes.Type(t.RecordParams[i].Type) : IlType.Unknown);
                body.Add(new IlAssign(new IlField(new IlVar("self", IlTypes.Type(t.SelfType()), null), p.Text, ParameterValueType(ctor.ParameterTypes[i]), null), new IlVar(p.Text, ParameterValueType(ctor.ParameterTypes[i]), null), null));
            }
            ctor.Body = new IlBlock(body);
            Enter(t, null, decl);
            for (int i = 0; i < decl.A.List.Count; i++)
            {
                var p = decl.A.List[i];
                var declared = t.Open != null ? t.Open.RecordParams : t.RecordParams;
                ctor.ParameterDefaults.Add(p.B != null ? Expr(p.B, declared != null && i < declared.Count ? declared[i].Type : null) : null);
            }
            ctor.Name = t.IsStruct ? "ctor" : "new";
            r.Add(ctor);
            return r;
        }
        if (decl.List == null) return r;
        // A parameterless struct constructor is rejected by the compliance check. Only instance constructors with parameters
        foreach (var m in decl.List)
        {
            if (m.Kind != NodeKind.Ctor || m.Has(Mods.Static)) continue;
            var ctor = new ExCtor();
            if (m.List != null)
            {
                foreach (var p in m.List) ctor.Parameters.Add(IlNames.ParamName(p));
            }
            var made = In(t, m.Sym);
            if (made != null && made.Params != null)
            {
                foreach (var p in made.Params) ctor.ParameterTypes.Add(IlTypes.Type(p.Type));
            }
            Enter(t, made, m);
            if (m.B != null) ctor.Body = Stats(m.B, m.B.List);
            // An expression body (`C(int x) => X = x;`) is an expression in statement position
            else if (m.C != null) ctor.Body = ExpressionBody(m.C, false);
            // The binder stops `: base(args)` (TCS1001), so these are built only in a program that has that error: each argument on its own
            if (m.D != null && m.D.Text == "base" && m.D.List != null)
            {
                var args = new List<IlExpr>();
                bool ok = true;
                foreach (var a in m.D.List)
                {
                    var built = a.A != null ? Expr(a.A, null) : null;
                    if (built == null) ok = false;
                    else args.Add(built);
                }
                if (ok) ctor.BaseArgs = args;
            }
            ctor.ParameterDefaults = ParameterDefaults(m);
            ctor.Name = made != null ? IlNames.CtorName(made) : "new";
            r.Add(ctor);
        }
        return r;
    }
}
