using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// Input to the backends that read IL (tcs c and tcs vm).
// Passes per-type metadata of the checked program and the IL of method bodies. Every entry is the entry of an entity, by its identity (EntityId), as IL names it;
// the text a backend writes for it is in Labels (the name of the entry, its owner, how C# shows a type).
// The positions of the IL of a body count tokens from its first token: each entry that has a body has where that token is in the parse of this compile (BodyPlace)

// A position of C#, as an output shows it: the file, the 1-based line and the 1-based column (UTF-8 bytes)
public sealed class IlPos
{
    public readonly string File;
    public readonly int Line;
    public readonly int Col;

    public IlPos(string file, int line, int col)
    {
        File = file;
        Line = line;
        Col = col;
    }
}

// Where a body is in the parse of the compile that outputs it: its IL's positions (tokens after its first token) are the tokens of File from First on.
// The export makes one for each body it outputs in each compile, so the IL of a body an edit moved is the same IL, placed in this parse.
// Two statements of one body are made from one position when they have the same place and the same Pos (--trace takes them for the parts of one statement)
public sealed class BodyPlace
{
    public readonly SourceFile File;
    // Where each token of File starts in this parse, and the body's first token
    private readonly int[] _starts;
    private readonly int _first;
    // The position made for each position of the IL asked for (made on the first ask): a line and a column are found once for each
    private Dictionary<int, IlPos>? _at;

    public BodyPlace(SourceFile file, int[] starts, int first)
    {
        File = file;
        _starts = starts;
        _first = first;
    }

    /// <summary>IL の位置 pos (body の先頭の token からの token の数) の file、行、列。位置の無い文は null。</summary>
    public IlPos? At(int pos)
    {
        if (pos == IlPositions.None) return null;
        if (_at == null) _at = new Dictionary<int, IlPos>();
        IlPos? p;
        if (_at.TryGetValue(pos, out p)) return p;
        int offset = _starts[_first + pos];
        p = new IlPos(File.Path, File.LineOf(offset), File.ColumnOf(offset));
        _at[pos] = p;
        return p;
    }
}

public sealed class ExField
{
    public EntityId Id;
    public IlType Type;
    public bool IsStatic;
    // The body that returns the initial value: statements, and last the return of the value (null for a field that starts with its default value)
    public IlBlock? Init;
    // Where Init is
    public BodyPlace? Place;
    public string? InitHash;
    // Statics and consts read directly by static initializers
    public List<EntityId> Reads = new List<EntityId>();

    public ExField(EntityId id, IlType type, bool isStatic, IlBlock? init, string? initHash)
    {
        Id = id;
        Type = type;
        IsStatic = isStatic;
        Init = init;
        InitHash = initHash;
    }
}

public sealed class ExMethod
{
    // The method (an accessor, an operator, an equality member). Its label is its text in its type (IlNames.MethodText: `Add(int,int)`), and its short name
    // the name it has in C# (`Add`), by which a host names it
    public EntityId Id;
    public bool IsStatic;
    public List<string> Parameters = new List<string>();
    public IlBlock? Body;
    // Where Body is
    public BodyPlace? Place;
    public IlType ReturnType = IlType.Void;
    public List<IlType> ParameterTypes = new List<IlType>();
    public List<IlExpr?> ParameterDefaults = new List<IlExpr?>();
    public bool IsAbstract;
    public List<string> OutParameters = new List<string>();

    public ExMethod(EntityId id)
    {
        Id = id;
    }
}

public sealed class ExCtor
{
    public EntityId Id;
    public List<string> Parameters = new List<string>();
    // The positional constructor of a record: the field each parameter is stored in (empty for another constructor)
    public List<EntityId> ParameterFields = new List<EntityId>();
    public List<IlType> ParameterTypes = new List<IlType>();
    public IlBlock? Body;
    // Where Body is
    public BodyPlace? Place;
    public List<IlExpr> BaseArgs = new List<IlExpr>();
    public List<IlExpr?> ParameterDefaults = new List<IlExpr?>();

    public ExCtor(EntityId id)
    {
        Id = id;
    }
}

// class / record class / interface / external class (from --ref)
public sealed class ExClass
{
    public EntityId Id;
    public EntityId? Base;
    public List<ExField> Fields = new List<ExField>();
    // The statics are initialized on the first read or write of one of them (C# §15.5.6.2), not at the start:
    // true when a static initializer is not a constant, so that it can read the statics of other types whatever the order
    public bool LazyStatics;
    public string LayoutHash = "";
    public List<ExMethod> Methods = new List<ExMethod>();
    public List<ExCtor> Ctors = new List<ExCtor>();
    public bool IsRecord;
    // The interfaces of the program the class implements
    public List<EntityId> Interfaces = new List<EntityId>();
    // The interfaces of a --ref module the class implements
    public List<EntityId> HostInterfaces = new List<EntityId>();
    public bool IsInterface;
    public bool IsExternal;
    // An object of the class has the value of the host in front of its fields: the class or a base of it is a data class of a --ref stub (docs/tcs/object-model.md §3)
    public bool HostValue;
    public string? DisplayName;
    // The declaring file (--trace decides by it which classes to record)
    public string File = "";

    public ExClass(EntityId id)
    {
        Id = id;
    }
}

public sealed class ExStruct
{
    public EntityId Id;
    public List<ExField> Fields = new List<ExField>();
    public string LayoutHash = "";
    public List<ExMethod> Methods = new List<ExMethod>();
    public List<ExCtor> Ctors = new List<ExCtor>();
    public bool IsRecord;
    public string? DisplayName;
    public List<ExField> StaticFields = new List<ExField>();
    // Same as ExClass.LazyStatics
    public bool LazyStatics;

    public ExStruct(EntityId id)
    {
        Id = id;
    }
}

public sealed class ExEnum
{
    public EntityId Id;
    public List<string> MemberNames = new List<string>();
    public List<int> MemberValues = new List<int>();
    public string? DisplayName;
    // What Enum.ToString needs: [Flags], a uint underlying type, and the C# member names and values in the order of .NET's EnumInfo
    // (ascending unsigned value; EnumSort). The backends put these in the type descriptor table (docs/tcs/object-model.md §4.2)
    public bool IsFlags;
    public bool IsUnsigned;
    public List<string> SortedNames = new List<string>();
    public List<int> SortedValues = new List<int>();

    public ExEnum(EntityId id)
    {
        Id = id;
    }

    /// <summary>Fills the Enum.ToString part from the declaration.</summary>
    public void DescribeNames(TypeDeclSym d, ConstTable consts)
    {
        IsFlags = d.IsFlags;
        var underlying = TypeFacts.EnumUnderlying(d.SelfType());
        IsUnsigned = underlying != null && underlying.Kind == TypeKind.UInt;
        var names = new List<string>();
        var keys = new List<int>();
        var order = new List<int>();
        foreach (var m in d.Members)
        {
            if (m.Kind != SymKind.EnumMember) continue;
            order.Add(names.Count);
            names.Add(m.Name);
            var value = consts.Of(m);
            keys.Add(value != null ? value.I : 0);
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

// A function of the host (a method of a --ref type) the program calls. Its label (Labels.Full) is its host name
public sealed class ExForeignMethod
{
    public EntityId Id;
    public IlType ReturnType = IlType.Void;
    public List<ExForeignParameter> Parameters = new List<ExForeignParameter>();
    // The type a method with a receiver is called on (null for a static method). For an interface method (the tcs VM calls methods of a --ref interface),
    // its label shows the interface
    public EntityId? Receiver;
    // The C# method name (the label is the host name)
    public string MethodName = "";

    public ExForeignMethod(EntityId id)
    {
        Id = id;
    }
}

// A value of the host (a static field of a --ref type) the program reads. Its label (Labels.Full) is its host name
public sealed class ExForeignValue
{
    public EntityId Id;
    public IlType Type;

    public ExForeignValue(EntityId id, IlType type)
    {
        Id = id;
        Type = type;
    }
}

public sealed class ExportResult
{
    public List<ExClass> Classes = new List<ExClass>();
    public List<string> Diagnostics = new List<string>();
    // The class the export makes for the top-level statements (they are its static Main). Null when the program has none
    public EntityId? TopLevel;
    public List<ExStruct> Structs = new List<ExStruct>();
    public List<ExEnum> EnumTypes = new List<ExEnum>();
    public List<ExForeignMethod> ForeignMethods = new List<ExForeignMethod>();
    public List<ExForeignValue> ForeignValues = new List<ExForeignValue>();
    // IL that breaks a rule the compiler keeps (the exit form of the order pass, the IL check, a binding error in a specialized copy): a bug of the compiler, and no backend reads the export
    public List<string> InternalErrors = new List<string>();
    // List of host functions of types read with --ref (HostSurface; in per-module mixing, the C module exposes them to the VM)
    public List<ExHostFunction> HostFunctions = new List<ExHostFunction>();
    // The functions lifted out of the bodies, each a function of its own that the IlMakeClosure of its closures names (in the order they are made),
    // and where the body each is lifted out of is (its positions count tokens from that body's first token)
    public List<IlLifted> Lambdas = new List<IlLifted>();
    public readonly Dictionary<EntityId, BodyPlace> LambdaPlaces = new Dictionary<EntityId, BodyPlace>();
    // The entries (methods, constructors, fields for their initial values, lifted functions) whose IL a compile of the same symbol table checked and found right:
    // the checks of the IL (IlTypeCheck, IlOrderCheck) do not walk it again (LoweredUnit.Checked)
    public readonly HashSet<EntityId> Checked = new HashSet<EntityId>();
    // The identities of the session the export was made in: an entry a backend makes itself takes its identity from here, so that the session has one identity for each entity
    public readonly Identity Ids;
    // The text of every entity the export and its IL name
    public readonly Labels Labels;

    public ExportResult(Identity ids, Labels labels)
    {
        Ids = ids;
        Labels = labels;
    }
}

// Host function of a --ref type: its label (Labels.Full) is the host name, TypeDisplay is the type's display name, Method is the C# method name
public sealed class ExHostFunction
{
    public EntityId Id;
    public string TypeDisplay;
    public string Method;

    public ExHostFunction(EntityId id, string typeDisplay, string method)
    {
        Id = id;
        TypeDisplay = typeDisplay;
        Method = method;
    }
}

// Creates the export from a bound compilation
public sealed class IlExporter
{
    private readonly Compilation _c;
    private readonly ConstTable _consts;
    // The closed instances of the generics the program has (Assemble.cs): every one is made before the export starts
    private readonly Instances Instances;
    // The IL types and the references of the compile
    private readonly IlNames _il;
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
    // The functions lifted out of the bodies, and where each body is (ExportResult.Lambdas, LambdaPlaces)
    private readonly List<IlLifted> _lambdas = new List<IlLifted>();
    private readonly Dictionary<EntityId, BodyPlace> _lambdaPlaces = new Dictionary<EntityId, BodyPlace>();
    // The entries whose IL is that of a kept unit that the checks found right (ExportResult.Checked)
    private readonly HashSet<EntityId> _checked = new HashSet<EntityId>();
    // Whether the tree each lowering pass gives is checked against its stage (Session.VerifyStages)
    public bool VerifyStages;
    // The files whose declarations are output (ProgramSet.Emitted)
    private readonly List<SourceFile> _emitted;
    // Struct type (display name) → (name, type) of instance fields. Used to expand into structs for the layout hash
    private readonly Dictionary<string, List<ExField>> _structLayouts = new Dictionary<string, List<ExField>>();

    // The value of an enum member (0 when the binder gave it none)
    private int Value(Symbol member)
    {
        var v = _consts.Of(member);
        return v != null ? v.I : 0;
    }

    // set is what assemble gave for the program: the program has no diagnostic of it. consts are the constants the signatures declare
    // The bodies the binder bound
    private readonly Bodies _bodies;

    private readonly List<HostUse> _hostUses;
    // What lowering gave in the compiles of this symbol table, by unit: a unit it has is not lowered again (LowerMemo), and the labels of the entities
    private readonly LowerMemo _memo;

    // hostUses: what the program names of the host, in the order the export lists them. memo: what lowering gave before, for this symbol table
    public IlExporter(Compilation c, ProgramSet set, ConstTable consts, Bodies bodies, List<HostUse> hostUses, LowerMemo memo)
    {
        _c = c;
        _hostUses = hostUses;
        _consts = consts;
        _bodies = bodies;
        _memo = memo;
        Instances = set.Instances;
        _emitted = set.Emitted;
        _il = new IlNames(set.Instances, c.Ids, memo.Labels);
    }

    public ExportResult Export()
    {
        var result = new ExportResult(_il.Ids, _il.Labels);
        HostSurface(result);
        // Every type the program declares that is not generic, in the order of the files. A generic one has IL only where it is closed:
        // its bodies are built here once, for what the builder refuses in them
        var declared = new List<TypeDeclSym>();
        foreach (var f in _emitted) CollectTypes(f, declared, true, true, false);
        foreach (var t in declared)
        {
            if (t.TypeParams.Count > 0) OpenBodies(t);
            else if (t.IsStruct) _structs[t] = ExportStruct(t);
            else if (!t.IsInterface) _classes[t] = ExportClass(t);
        }
        // The closed instances, in the order assemble made them. The table of an interface has the closed generic methods of the interfaces it inherits
        foreach (var t in Instances.Types)
        {
            if (t.IsStruct) _structs[t] = ExportStruct(t);
            else if (!t.IsInterface) _classes[t] = ExportClass(t);
        }
        foreach (var m in Instances.Methods) ExportClosedMethod(m);
        foreach (var t in declared)
        {
            if (t.IsInterface && t.TypeParams.Count == 0) _classes[t] = ExportInterface(t);
        }
        foreach (var t in Instances.Types)
        {
            if (t.IsInterface) _classes[t] = ExportInterface(t);
        }

        // Structs of all files, then the enums, then for each file its classes and after them its interfaces. A closed type comes after the types
        // its generic is declared with (a nested one after the types nested in the same type, any other after the types of the file), in the order the instances were made.
        // The layout of a struct is expanded into the layout hash of what has a field of it, so the hashes are made when every struct is known
        foreach (var f in _emitted)
        {
            var ordered = InOrder(f);
            foreach (var t in ordered)
            {
                ExStruct? info;
                if (_structs.TryGetValue(t, out info)) result.Structs.Add(info);
            }
        }
        foreach (var st in result.Structs) _structLayouts[st.DisplayName!] = st.Fields;
        foreach (var st in result.Structs) st.LayoutHash = LayoutHash(st.Fields);

        // Enum constant tables (values and names)
        foreach (var f in _emitted)
        {
            var enums = new List<TypeDeclSym>();
            CollectTypes(f, enums, false, false, true);
            foreach (var t in enums)
            {
                var info = new ExEnum(_il.TypeRef(t));
                info.DisplayName = Names.TypeDisplay(t.SelfType());
                foreach (var m in t.Members)
                {
                    if (m.Kind != SymKind.EnumMember) continue;
                    info.MemberNames.Add(m.Name);
                    info.MemberValues.Add(Value(m));
                }
                info.DescribeNames(t, _consts);
                result.EnumTypes.Add(info);
            }
        }

        foreach (var f in _emitted)
        {
            var ordered = InOrder(f);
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
        if (_bodies.TopLevel != null && IsEmitted(_bodies.TopLevelFile))
        {
            Enter(null, null);
            // The type of the top-level statements has no declaration: its identity is one no declaration can have
            var topId = _il.Ids.Type(null, "<top-level>", 0);
            _il.Labels.Type(topId, "TopLevel", "TopLevel");
            var main = new ExMethod(_il.Made(_il.Ids.Method(topId, "Main", 0, new List<ParamKey>()), "TopLevel", "Main()"));
            _il.Labels.Short(main.Id, "Main");
            main.IsStatic = true;
            main.Body = Lowered(_bodies.TopLevel, main.Id, out var placed);
            main.Place = placed;
            main.ReturnType = _bodies.TopLevelReturn != null ? _il.Type(_bodies.TopLevelReturn) : IlType.Void;
            var top = new ExClass(topId);
            top.LayoutHash = "0";
            top.Methods.Add(main);
            result.Classes.Add(top);
            result.TopLevel = topId;
        }
        foreach (var c in result.Classes) c.LazyStatics = HasComputedStaticInit(c.Fields);
        foreach (var s in result.Structs) s.LazyStatics = HasComputedStaticInit(s.StaticFields);
        ExportForeign(result);
        EqualityMembers(result);
        foreach (var m in Instances.Missed) _internal.Add("assemble: " + m);
        foreach (var ie in _internal) result.InternalErrors.Add(ie);
        foreach (var f in _lambdas) result.Lambdas.Add(f);
        foreach (var kv in _lambdaPlaces) result.LambdaPlaces[kv.Key] = kv.Value;
        foreach (var id in _checked) result.Checked.Add(id);
        return result;
    }

    // The equality members (Equality.cs) of every record class (the equality of an object by its runtime type compares a record by them), then of each other type
    // whose equality the IL names, in the order it was first named: a member of a type that compares the members of another names the equality of that one too,
    // so the list grows while it is walked
    private void EqualityMembers(ExportResult result)
    {
        var structs = new Dictionary<EntityId, ExStruct>();
        foreach (var st in result.Structs) structs[st.Id] = st;
        var classes = new Dictionary<EntityId, ExClass>();
        foreach (var c in result.Classes) classes[c.Id] = c;
        var declOf = new Dictionary<ExClass, TypeDeclSym>();
        foreach (var t in _classes.Keys) declOf[_classes[t]] = t;
        foreach (var c in result.Classes)
        {
            TypeDeclSym? decl;
            if (c.IsRecord && declOf.TryGetValue(c, out decl)) _il.Equality(decl);
        }
        for (int i = 0; i < _il.Compared.Count; i++)
        {
            var t = _il.Compared[i];
            var members = EqualityOf(t);
            ExStruct? st;
            ExClass? cls;
            List<ExMethod>? methods = null;
            if (structs.TryGetValue(t.Id, out st)) methods = st.Methods;
            else if (classes.TryGetValue(t.Id, out cls)) methods = cls.Methods;
            if (methods == null)
            {
                _internal.Add("equality of " + Names.Type(t) + ", a type that is not exported");
                continue;
            }
            methods.Add(EqualityMethod(t, members, true));
            methods.Add(EqualityMethod(t, members, false));
        }
    }

    // The members a value of t has, in the order of its layout (CollectFields): the parameters of a positional record, then the fields and the auto properties
    private List<EqualityMember> EqualityOf(TypeDeclSym t)
    {
        var members = new List<EqualityMember>();
        var open = t.Open != null ? t.Open : t;
        if (t.IsRecord && open.RecordParams != null && t.RecordParams != null)
        {
            for (int i = 0; i < open.RecordParams.Count && i < t.RecordParams.Count; i++)
                members.Add(new EqualityMember(RecordField(t, open.RecordParams[i].Name), t.RecordParams[i].Type));
        }
        foreach (var declared in open.Members)
        {
            bool field = declared.Kind == SymKind.Field;
            if (!field && !(declared.Kind == SymKind.Property && !declared.IsPositional && declared.IsBodiless)) continue;
            var sym = In(t, declared)!;
            bool isStatic = field ? sym.IsStatic || sym.IsConst : (declared.Modifiers & Mods.Static) != 0;
            if (isStatic) continue;
            members.Add(new EqualityMember(_il.Field(sym), sym.Type));
        }
        return members;
    }

    private ExMethod EqualityMethod(TypeDeclSym t, List<EqualityMember> members, bool equal)
    {
        var self = t.SelfType();
        var m = new ExMethod(equal ? _il.Equality(t) : _il.Inequality(t));
        m.IsStatic = true;
        m.Parameters.Add("a");
        m.Parameters.Add("b");
        m.ParameterTypes.Add(_il.Type(self));
        m.ParameterTypes.Add(_il.Type(self));
        m.ReturnType = IlType.Bool;
        m.Body = Made(m.Id, () => Equality.Body(self, members, equal, _il));
        return m;
    }

    // Whether the file is one whose declarations are exported (a library the program uses or a source of the program, not a --ref declaration)
    private bool IsEmitted(SourceFile? file) => file != null && _emitted.Contains(file);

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
        foreach (var f in _emitted)
        {
            // In order of position in the file (at the same position, the outer expression comes first), which the order of the uses is (Session)
            foreach (var u in _hostUses)
            {
                if (_c.File(u.At) == f) UseForeign(u, result, enums);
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
                var st = new ExStruct(_il.TypeRef(t));
                foreach (var f in CollectFields(t, false))
                {
                    if (!f.IsStatic) st.Fields.Add(f);
                }
                st.LayoutHash = LayoutHash(st.Fields);
                st.IsRecord = t.DeclKind == TypeDeclKind.RecordStruct;
                st.DisplayName = Names.TypeDisplay(t.SelfType());
                result.Structs.Add(st);
                foreach (var m in t.Members)
                {
                    if (m.Kind == SymKind.Field || m.Kind == SymKind.Property) ForeignType(m.Type, result, enums);
                }
                continue;
            }
            if (t.DeclKind != TypeDeclKind.Class) continue;
            // A host data class has only the field layout (the host owns the bodies; --ref bodies are not bound, so they are not turned into IL)
            var cls = new ExClass(_il.TypeRef(t));
            cls.Base = t.BaseClass != null ? _il.TypeRef(t.BaseClass) : null;
            cls.Fields = CollectFields(t, true);
            cls.LayoutHash = LayoutHash(cls.Fields);
            cls.IsExternal = true;
            cls.HostValue = true;
            AddInterfaces(cls, t);
            cls.DisplayName = Names.TypeDisplay(t.SelfType());
            result.Classes.Add(cls);
            if (t.BaseClass != null) ForeignType(t.BaseClass.SelfType(), result, enums);
            foreach (var m in t.Members)
            {
                if (m.Kind == SymKind.Field) ForeignType(m.Type, result, enums);
            }
        }
        foreach (var e in enums) result.EnumTypes.Add(e);
    }

    // Two host methods of one host name do not reach here: Declarer refuses two declarations with one host name, a call of an overload is MethodOverload,
    // and a use of a private member is CS0122
    private void UseForeign(HostUse use, ExportResult result, List<ExEnum> enums)
    {
        // The type syntax of declarations (field and parameter types) also uses host types, and so does a name that is a host type
        if (use.Type != null)
        {
            ForeignType(use.Type, result, enums);
            return;
        }
        var sym = use.Sym;
        if (sym == null || sym.Owner == null || !sym.Owner.IsRef) return;
        if (sym.Kind == SymKind.Field || sym.Kind == SymKind.EnumMember)
        {
            ForeignType(sym.Type, result, enums);
            if (sym.IsStatic && !sym.Owner.IsEnum && sym.Kind == SymKind.Field)
            {
                AddValue(result, new ExForeignValue(_il.Field(sym), _il.Type(sym.Type)));
            }
            else ForeignType(sym.Owner.SelfType(), result, enums);
            return;
        }
        if (sym.Kind != SymKind.Method && sym.Kind != SymKind.Ctor) return;
        ForeignType(sym.Owner.SelfType(), result, enums);
        bool interfaceMethod = !sym.IsStatic && sym.Owner.DeclKind == TypeDeclKind.Interface;
        if (sym.Kind != SymKind.Method || !sym.IsStatic && sym.Owner.DeclKind != TypeDeclKind.Class && !interfaceMethod) return;
        // Second and later uses of a method already written out (its type is written out too)
        string seenKey = sym.Owner.Order + ":" + Names.Member(sym);
        Symbol? seen;
        if (_methodSeen.TryGetValue(seenKey, out seen) && seen == sym) return;
        ForeignType(sym.Type, result, enums);
        if (sym.Params != null)
        {
            foreach (var p in sym.Params) ForeignType(p.Type, result, enums);
        }
        var fm = new ExForeignMethod(_il.Method(sym));
        var methodKey = _il.Labels.Full(fm.Id);
        int at;
        if (!_methodKeys.TryGetValue(methodKey, out at)) at = -1;
        fm.ReturnType = _il.Type(sym.Type);
        if (sym.Params != null)
        {
            for (int i = 0; i < sym.Params.Count; i++)
            {
                var p = sym.Params[i];
                IlExpr? dflt = null;
                var value = _bodies.Default(p);
                if (value != null)
                {
                    Enter(sym.Owner, null);
                    dflt = Value(value);
                }
                fm.Parameters.Add(new ExForeignParameter(p.Name, _il.Type(p.Type), p.IsOut, dflt));
            }
        }
        fm.Receiver = sym.IsStatic ? null : _il.TypeRef(sym.Owner);
        fm.MethodName = sym.Name;
        if (at >= 0) result.ForeignMethods[at] = fm;
        else
        {
            _methodKeys[methodKey] = result.ForeignMethods.Count;
            result.ForeignMethods.Add(fm);
        }
        if (!_methodSeen.ContainsKey(seenKey)) _methodSeen[seenKey] = sym;
    }

    private void AddValue(ExportResult result, ExForeignValue v)
    {
        int at;
        var key = _il.Labels.Full(v.Id);
        if (_valueKeys.TryGetValue(key, out at)) result.ForeignValues[at] = v;
        else
        {
            _valueKeys[key] = result.ForeignValues.Count;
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
            var info = new ExEnum(_il.TypeRef(d));
            var display = _il.Labels.Name(info.Id);
            foreach (var m in d.Members)
            {
                if (m.Kind != SymKind.EnumMember) continue;
                int value = Value(m);
                info.MemberNames.Add(Names.HostConst(m.Name));
                info.MemberValues.Add(value);
            }
            info.DescribeNames(d, _consts);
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


    // ---- Type collection (in declaration order within the file; nested types after the outer type) ----

    // Host functions of non-generic classes and interfaces read with --ref (public static methods of classes, and interface methods that take the receiver as the first argument)
    private void HostSurface(ExportResult result)
    {
        foreach (var t in _c.Symbols.Types)
        {
            if (!t.IsRef) continue;
            if ((t.DeclKind == TypeDeclKind.Class || t.DeclKind == TypeDeclKind.Interface) && t.TypeParams.Count == 0)
            {
                bool iface = t.DeclKind == TypeDeclKind.Interface;
                foreach (var m in t.Members)
                {
                    if (m.Kind != SymKind.Method || m.Operator != "") continue;
                    if (iface ? m.IsStatic : !m.IsStatic || (m.Modifiers & Mods.Public) == 0) continue;
                    result.HostFunctions.Add(new ExHostFunction(_il.Method(m), Names.TypeDisplay(t.SelfType()), m.Name));
                }
            }
        }
    }

    // The types a file declares, in the order they are declared (a nested type after the type it is nested in)
    private void CollectTypes(SourceFile file, List<TypeDeclSym> into, bool structs, bool classes, bool enums)
    {
        foreach (var t in _c.Symbols.Types)
        {
            if (_c.File(t.Decl) != file) continue;
            if (structs && t.IsStruct) into.Add(t);
            if (classes && (t.IsClass || t.IsInterface)) into.Add(t);
            if (enums && t.IsEnum) into.Add(t);
        }
    }

    // The types of a file in the order they are exported: each declared type, the types nested in it, and then the closed instances of the generic types nested in it;
    // after the declared types of the file, the closed instances of its other generic types
    private List<TypeDeclSym> InOrder(SourceFile file)
    {
        var into = new List<TypeDeclSym>();
        foreach (var t in _c.Symbols.Types)
        {
            if (t.Outer == null && _c.File(t.Decl) == file) InOrder(t, file, into);
        }
        foreach (var t in Instances.Types)
        {
            if (t.Outer == null && _c.File(t.Decl) == file) into.Add(t);
        }
        return into;
    }

    private void InOrder(TypeDeclSym type, SourceFile file, List<TypeDeclSym> into)
    {
        into.Add(type);
        foreach (var nested in type.Nested) InOrder(nested, file, into);
        foreach (var t in Instances.Types)
        {
            if (t.Outer == type && _c.File(t.Decl) == file) into.Add(t);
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
    // Each goes bound tree → closed instance → desugar → order → value semantics → IL. With VerifyStages, the tree each pass gives is checked against its stage (BoundVerifier),
    // and the exit forms of desugar (Desugar.Violation), of order (OrderCheck, after order and after value semantics) and of value semantics (CopyCheck).
    // One the binder refused has no IL (null)
    private IlBlock? Ordered(BoundBody body, EntityId? fn, BodyPlace? place)
    {
        var bound = body.Block;
        if (bound == null || _openOnly || !Verified(BoundStage.Bound, bound, BoundStage.Bound, null)) return null;
        var closed = bound;
        // A body of an instance has its type arguments substituted; any other body names closed types, unless it names nothing generic (its summary has no use)
        if (Instances.Any && (TypeArgs != null || MethodArgs != null || body.Summary()!.Uses.Count > 0))
        {
            var closing = new Instantiator(Instances, TypeArgs, MethodArgs, _temps);
            closed = closing.Body(bound);
            foreach (var b in closing.Broken) _internal.Add("instantiate: no form of " + b + " (assemble did not refuse it)");
            if (closing.Broken.Count > 0 || !Verified(BoundStage.Closed, closed, BoundStage.Bound, bound)) return null;
        }
        else if (Instances.Any && VerifyStages && new Instantiator(Instances, null, null, _temps).Body(bound) != bound) _internal.Add("instantiate: a body whose summary names nothing generic changes when it is closed");
        var core = new Desugar(_c.Interner).Body(closed);
        if (!Verified(BoundStage.Core, core, BoundStage.Closed, closed)) return null;
        var held = VerifyStages ? Desugar.Violation(closed, core) : "";
        if (held != "")
        {
            _internal.Add("desugar: " + held);
            return null;
        }
        var ordered = new Order(body.ThisWrittenInExpression).Body(core);
        if (!Verified(BoundStage.Ordered, ordered, BoundStage.Core, core) || !OrderHolds("order", ordered)) return null;
        var explicitForms = new ValueSemantics().Body(ordered);
        if (!Verified(BoundStage.Explicit, explicitForms, BoundStage.Ordered, ordered) || !OrderHolds("value semantics", explicitForms) || !CopiesHold(explicitForms)) return null;
        var functions = ClosureConversion.Convert(explicitForms, body.Lambdas.Count > 0);
        if (body.Lambdas.Count > 0 && !Lifted(functions, explicitForms)) return null;
        int made = _lambdas.Count;
        var block = new IlGen(_il).Function(functions, fn, _lambdas);
        if (place != null)
        {
            for (int i = made; i < _lambdas.Count; i++) _lambdaPlaces[_lambdas[i].Id] = place;
        }
        return block;
    }

    // Where the body is in the parse of this compile (null for a body that is not in a file)
    private BodyPlace? Place(BoundBody body)
    {
        var file = _c.File(body.Where);
        if (file == null) return null;
        var anchors = _c.Anchors[body.Where.File];
        return new BodyPlace(file, anchors.Starts, anchors.Token(body.Where) + body.Start);
    }

    // Whether the functions closure conversion gave have the kinds of the stage Lifted and its exit form (ClosureConversion.Violation)
    private bool Lifted(List<LoweredFunction> functions, BoundBlock input)
    {
        if (!VerifyStages) return true;
        foreach (var f in functions)
        {
            if (!Verified(BoundStage.Lifted, f.Body, BoundStage.Explicit, f.Lambda == null ? input : null)) return false;
        }
        var broken = ClosureConversion.Violation(functions);
        if (broken == "") return true;
        _internal.Add(broken);
        return false;
    }

    // Whether the tree a pass gave has the exit form of the order pass (OrderCheck): the value semantics pass replaces a node only by one of the same effect, so it keeps it
    private bool OrderHolds(string pass, BoundBlock tree)
    {
        if (!VerifyStages) return true;
        var broken = OrderCheck.Violation(tree);
        if (broken == "") return true;
        _internal.Add(pass + ": " + broken);
        return false;
    }

    // Whether a value of a struct is a value of its own at every copy point of the tree the value semantics pass gave (CopyCheck)
    private bool CopiesHold(BoundBlock tree)
    {
        if (!VerifyStages) return true;
        var broken = CopyCheck.Violation(tree);
        if (broken == "") return true;
        _internal.Add("value semantics: " + broken);
        return false;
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

    // The IL of a body the binder bound, of the function fn (null for the default value of a parameter, which has no function value), and where the body is.
    // A unit the memo has (the body, as the body of fn, closed with the same type arguments) is not lowered again: its IL, the functions lifted out of it and the
    // equality members it names are what lowering it gives, and they go where lowering it puts them (LowerMemo). A unit whose lowering found a bug of the compiler
    // is not kept
    private IlBlock? Lowered(BoundBody? body, EntityId? fn, out BodyPlace? place)
    {
        place = null;
        if (body == null) return null;
        place = Place(body);
        if (body.Block == null || _openOnly) return null;
        var type = TypeArgs != null ? _decl!.Id : null;
        var method = MethodArgs != null ? _function!.Id : null;
        var kept = _memo.Get(body, fn, type, method);
        if (kept != null)
        {
            Take(kept, place);
            // The entry of an initial value is its field
            if (kept.Checked && fn != null) _checked.Add(fn.Kind == EntityKind.FieldInit ? fn.Owner! : fn);
            return kept.Block;
        }
        _temps = body.Temps;
        int lambdas = _lambdas.Count;
        int internals = _internal.Count;
        int missed = Instances.Missed.Count;
        var named = new List<EntityId>();
        _il.Naming = named;
        var block = Ordered(body, fn, place);
        _il.Naming = null;
        if (block == null || _internal.Count != internals || Instances.Missed.Count != missed)
        {
            _memo.Lost();
            return block;
        }
        List<IlLifted>? lifted = null;
        for (int i = lambdas; i < _lambdas.Count; i++)
        {
            if (lifted == null) lifted = new List<IlLifted>();
            lifted.Add(_lambdas[i]);
        }
        _memo.Put(body, new LoweredUnit(fn, type, method, block, lifted, named.Count > 0 ? named : null));
        return block;
    }

    // The IL of a function the export makes itself, of no bound body (an equality member, an accessor of a field that implements a property of an interface,
    // a positional constructor): a function of its identity and the symbol table, made once for the symbol table (LowerMemo.Made) with the equality members it names
    private IlBlock Made(EntityId fn, System.Func<IlBlock> make)
    {
        var kept = _memo.Made(fn);
        if (kept != null)
        {
            Take(kept, null);
            if (kept.Checked) _checked.Add(fn);
            return kept.Block;
        }
        var named = new List<EntityId>();
        _il.Naming = named;
        var block = make();
        _il.Naming = null;
        _memo.PutMade(new LoweredUnit(fn, null, null, block, null, named.Count > 0 ? named : null));
        return block;
    }

    // A body of one statement
    private static IlBlock One(IlStat s)
    {
        var body = new List<IlStat>();
        body.Add(s);
        return new IlBlock(body);
    }

    // The positional constructor of a record: it stores each parameter in its field, in the order of the declaration
    private IlBlock PositionalBody(TypeDeclSym t, ExCtor ctor)
    {
        var body = new List<IlStat>();
        for (int i = 0; i < ctor.Parameters.Count && i < ctor.ParameterFields.Count; i++)
        {
            var type = ParameterValueType(ctor.ParameterTypes[i]);
            body.Add(new IlAssign(new IlField(new IlVar(Names.This, _il.Type(t.SelfType())), ctor.ParameterFields[i], type), new IlVar(ctor.Parameters[i], type), IlPositions.None));
        }
        return new IlBlock(body);
    }

    // A kept unit, where lowering it would have put what it gives: its lifted functions after those made before it, and the equality members its IL names
    private void Take(LoweredUnit kept, BodyPlace? place)
    {
        if (kept.Lambdas != null)
        {
            foreach (var f in kept.Lambdas)
            {
                _lambdas.Add(f);
                if (place != null) _lambdaPlaces[f.Id] = place;
                if (kept.Checked) _checked.Add(f.Id);
            }
        }
        if (kept.Compared == null) return;
        foreach (var id in kept.Compared)
        {
            var t = Instances.TypeOf(id);
            if (t != null) _il.Equality(t);
        }
    }

    // The default value of a parameter: the one expression its body returns. C# takes only a constant there, so the body has no other statement
    private IlExpr? Value(BoundBody? body)
    {
        var block = Lowered(body, null, out var placed);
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
                fields.Add(new ExField(RecordField(t, open.RecordParams[i].Name), _il.Type(t.RecordParams[i].Type), false, null, null));
        }
        foreach (var declared in open.Members)
        {
            bool field = declared.Kind == SymKind.Field;
            if (!field && !(declared.Kind == SymKind.Property && !declared.IsPositional && declared.IsBodiless)) continue;
            var sym = In(t, declared)!;
            // A struct const is folded to its value where used and is not part of the value layout
            if (field && sym.IsConst && t.IsStruct) continue;
            bool isStatic = field ? sym.IsStatic || sym.IsConst : (declared.Modifiers & Mods.Static) != 0;
            IlBlock? init = null;
            BodyPlace? place = null;
            var initial = _bodies.Initial(declared);
            var id = _il.Field(sym);
            if (withInitializers && initial != null)
            {
                // Instance initializers run inside the constructor, so type-argument defaults are read from the constructor arguments
                Enter(t, null);
                init = Lowered(initial, _il.FieldInit(id), out place);
            }
            var made = new ExField(id, _il.Type(sym.Type), isStatic, init, initial != null ? InitializerHash(initial, field && declared.IsConst) : null);
            made.Place = place;
            if (isStatic) StaticReads(t, initial, made.Reads, _il);
            fields.Add(made);
        }
        return fields;
    }

    // The static fields, auto-implemented properties and consts the initial value names.
    // t is the type the initializer is of: a static of the generic type it closes is its own
    private static void StaticReads(TypeDeclSym t, BoundBody? initial, List<EntityId> reads, IlNames il)
    {
        if (initial == null || initial.Reads == null) return;
        foreach (var sym in initial.Reads)
        {
            var member = sym.Owner == t.Open && t.Open != null ? In(t, sym)! : sym;
            var id = il.Field(member);
            if (!reads.Contains(id)) reads.Add(id);
        }
    }

    // The field of a positional parameter of a record: its property (for --ref types, labeled by the host name of the property)
    private EntityId RecordField(TypeDeclSym t, string name)
    {
        foreach (var m in t.Members)
        {
            if (m.Kind == SymKind.Property && m.Name == name) return _il.Field(m);
        }
        return _il.Made(_il.Ids.Field(t.Id, name), Names.Type(t), name);
    }

    // Hash of an initializer (hot reload treats a change to an existing static initializer as requiring a restart). Constants are hashed by value, everything else
    // by its tokens as written (BoundBody.Written: whitespace and comments are not in it). initial is the bound value
    private static string InitializerHash(BoundBody initial, bool isConst)
    {
        string kind = isConst ? "const-field " : "";
        string text = initial.Written != null ? initial.Written : "";
        ConstValue? c = initial.Const;
        if (c != null)
        {
            switch (c.Kind)
            {
                case ConstKind.Null: text = "null"; break;
                case ConstKind.Bool: text = "bool " + (c.B ? "True" : "False"); break;
                case ConstKind.String: text = "string " + c.S; break;
                case ConstKind.Int: text = "int " + c.I; break;
            }
        }
        var h = new Hasher(HashFormat);
        h.Bytes(new Utf8Bytes(kind + text));
        return h.Finish().Key();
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
        h.Bytes(new Utf8Bytes(_il.Labels.Name(f.Id)));
        h.Byte(':');
        string type = IlType.Text(f.Type, _il.Labels);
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
        var info = new ExClass(_il.TypeRef(t));
        info.File = _c.File(t.Decl).Path;
        info.Base = t.BaseClass != null ? _il.TypeRef(t.BaseClass) : null;
        info.Fields = CollectFields(t, true);
        info.Methods = CollectMethods(t);
        info.Ctors = BuildCtors(t);
        info.IsRecord = t.DeclKind == TypeDeclKind.RecordClass;
        for (var b = t.BaseClass; b != null; b = b.BaseClass)
        {
            if (b.IsRef) info.HostValue = true;
        }
        AddInterfaces(info, t);
        info.DisplayName = Names.TypeDisplay(t.SelfType());
        return info;
    }

    // The interfaces a class implements: those of the program by the name of their entry, and those of the host by their name in the host
    private void AddInterfaces(ExClass info, TypeDeclSym t)
    {
        foreach (var i in Instances.AllInterfaces(t))
        {
            var type = _il.Type(i);
            if (type.Def == null) continue;
            if (type.Kind == IlTypeKind.HostInterface) info.HostInterfaces.Add(type.Def);
            else info.Interfaces.Add(type.Def);
        }
    }

    // struct / record struct: fields (including positional ones), members, and constructors
    private ExStruct ExportStruct(TypeDeclSym t)
    {
        var info = new ExStruct(_il.TypeRef(t));
        var all = CollectFields(t, true);
        foreach (var f in all)
        {
            if (f.IsStatic) info.StaticFields.Add(f);
            else info.Fields.Add(f);
        }
        info.Methods = CollectMethods(t);
        info.Ctors = BuildCtors(t);
        info.IsRecord = t.DeclKind == TypeDeclKind.RecordStruct;
        info.DisplayName = Names.TypeDisplay(t.SelfType());
        return info;
    }

    // Copies inherited members into its own table so they can be called through a derived interface type too
    private ExClass ExportInterface(TypeDeclSym t)
    {
        var info = new ExClass(_il.TypeRef(t));
        info.IsInterface = true;
        info.LayoutHash = "0";
        info.DisplayName = Names.TypeDisplay(t.SelfType());
        var owners = new List<TypeDeclSym>();
        owners.Add(t);
        foreach (var i in Instances.AllInterfaces(t))
        {
            if (i.Decl != null) owners.Add(i.Decl);
        }
        var names = new List<string>();
        foreach (var owner in owners)
        {
            bool inherited = owner != t;
            foreach (var member in Instances.Members(owner))
            {
                foreach (var m in ExportInterfaceMember(member, inherited))
                {
                    var name = _il.Labels.Name(m.Id);
                    int at = names.IndexOf(name);
                    if (at >= 0) info.Methods[at] = m;
                    else
                    {
                        names.Add(name);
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
            var type = _il.Type(member.Type);
            if (member.HasGetter)
            {
                var g = new ExMethod(_il.Getter(member));
                g.ReturnType = type;
                g.IsAbstract = true;
                r.Add(g);
            }
            if (member.HasSetter || member.IsInit)
            {
                var s = new ExMethod(_il.Setter(member));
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
            var m = new ExMethod(_il.Method(member));
            m.IsStatic = member.IsStatic;
            m.ReturnType = _il.Type(member.Type);
            m.IsAbstract = member.IsStatic ? !member.HasBody : true;
            if (member.Params != null)
            {
                for (int i = 0; i < member.Params.Count; i++)
                {
                    m.Parameters.Add(member.Params[i].Name);
                    m.ParameterTypes.Add(_il.Type(member.Params[i].Type));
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
        foreach (var p in declared.Params) r.Add(Value(_bodies.Default(p)));
        return r;
    }

    // The names the parameters of a method, an operator or a constructor have in its body (the names of their locals)
    private List<string> ParameterNames(Symbol fn)
    {
        var r = new List<string>();
        var declared = Bodies.Declared(fn);
        List<LocalSym>? locals;
        if (_bodies.Params.TryGetValue(declared, out locals))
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
            foreach (var i in Instances.AllInterfaces(t))
            {
                foreach (var p in i.Decl!.Members)
                {
                    if (p.Kind != SymKind.Property) continue;
                    var impl = ImplementingMember(t, p.Name);
                    if (impl == null || impl.IsCustomProperty) continue;
                    var type = _il.Type(impl.Type);
                    if (p.HasGetter && !done.Contains("get_" + p.Name))
                    {
                        done.Add("get_" + p.Name);
                        var g = new ExMethod(_il.Getter(impl));
                        g.ReturnType = type;
                        g.Body = Made(g.Id, () => One(new IlReturn(new IlField(new IlVar(Names.This, _il.Type(t.SelfType())), _il.Field(impl), type), IlPositions.None)));
                        methods.Add(g);
                    }
                    if ((p.HasSetter || p.IsInit) && !done.Contains("set_" + p.Name))
                    {
                        done.Add("set_" + p.Name);
                        var s = new ExMethod(_il.Setter(impl));
                        s.Parameters.Add("value");
                        s.ParameterTypes.Add(type);
                        s.Body = Made(s.Id, () => One(new IlAssign(new IlField(new IlVar(Names.This, _il.Type(t.SelfType())), _il.Field(impl), type), new IlVar("value", type), IlPositions.None)));
                        methods.Add(s);
                    }
                }
            }
        }
        var open = t.Open != null ? t.Open : t;
        // A property whose accessors have bodies becomes get_ / set_ methods
        foreach (var declared in open.Members)
        {
            if (declared.Kind != SymKind.Property || declared.IsPositional || declared.IsBodiless || declared.IsExpressionBodied) continue;
            bool hasSet = declared.HasSetter || declared.IsInit;
            if (!declared.HasGetter && !hasSet) continue;
            bool isStatic = (declared.Modifiers & Mods.Static) != 0;
            var prop = In(t, declared)!;
            var type = _il.Type(prop.Type);
            for (int k = 0; k < 2; k++)
            {
                bool isGet = declared.SetterFirst ? k == 1 : k == 0;
                if (isGet ? !declared.HasGetter : !hasSet) continue;
                var x = new ExMethod(isGet ? _il.Getter(prop) : _il.Setter(prop));
                x.IsStatic = isStatic;
                if (!isGet)
                {
                    x.Parameters.Add("value");
                    x.ParameterTypes.Add(type);
                }
                x.ReturnType = isGet ? type : IlType.Void;
                Enter(t, isGet ? prop : null);
                x.Body = Lowered(isGet ? _bodies.Getter(declared) : _bodies.Setter(declared), x.Id, out var placed);
                x.Place = placed;
                methods.Add(x);
            }
        }
        // An expression-bodied property (`int X => ...`) has only a getter
        foreach (var declared in open.Members)
        {
            if (declared.Kind != SymKind.Property || !declared.IsExpressionBodied) continue;
            var prop = In(t, declared)!;
            var x = new ExMethod(_il.Getter(prop));
            x.IsStatic = (declared.Modifiers & Mods.Static) != 0;
            x.ReturnType = _il.Type(prop.Type);
            Enter(t, prop);
            x.Body = Lowered(_bodies.Getter(declared), x.Id, out var placed);
            x.Place = placed;
            methods.Add(x);
        }
        // A user operator is a static method named by its metadata name and parameter types (`op_Multiply(V,float)`)
        foreach (var declared in open.Members)
        {
            if (declared.Kind != SymKind.Method || declared.Operator == "") continue;
            var op = In(t, declared)!;
            var meta = Names.Operator(op);
            if (meta == null) continue;
            var x = new ExMethod(_il.Method(op));
            x.IsStatic = true;
            x.Parameters = ParameterNames(declared);
            x.ReturnType = _il.Type(op.Type);
            if (op.Params != null)
            {
                foreach (var p in op.Params) x.ParameterTypes.Add(_il.Type(p.Type));
            }
            Enter(t, op);
            x.Body = Lowered(_bodies.Body(declared), x.Id, out var placed);
            x.Place = placed;
            methods.Add(x);
        }
        foreach (var declared in open.Members)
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

    // The method sym of the type t (a method of a closed type, or a closed generic method, has the body of the generic declaration)
    private ExMethod ExportMethod(TypeDeclSym t, Symbol sym)
    {
        var declared = Bodies.Declared(sym);
        var x = new ExMethod(_il.Method(sym));
        x.IsStatic = (declared.Modifiers & Mods.Static) != 0;
        x.Parameters = ParameterNames(declared);
        if (declared.Params != null)
        {
            for (int i = 0; i < declared.Params.Count && i < x.Parameters.Count; i++)
            {
                if (declared.Params[i].IsOut) x.OutParameters.Add(x.Parameters[i]);
            }
        }
        x.ReturnType = _il.Type(sym.Type);
        if (sym.Params != null)
        {
            foreach (var p in sym.Params) x.ParameterTypes.Add(_il.Type(p.Type));
        }
        x.IsAbstract = (declared.Modifiers & Mods.Abstract) != 0 || t.IsInterface && !declared.HasBody;
        Enter(t, sym);
        x.Body = Lowered(_bodies.Body(declared), x.Id, out var placed);
        x.Place = placed;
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
            var positional = PositionalCtor(t);
            var ctor = new ExCtor(t.IsStruct ? _il.StructCtor(t, positional) : _il.New(t, positional));
            ctor.Parameters = ParameterNames(PositionalCtor(open));
            for (int i = 0; i < open.RecordParams.Count; i++)
            {
                ctor.ParameterTypes.Add(t.RecordParams != null && i < t.RecordParams.Count ? _il.Type(t.RecordParams[i].Type) : IlType.Unknown);
                ctor.ParameterFields.Add(RecordField(t, open.RecordParams[i].Name));
            }
            ctor.Body = Made(ctor.Id, () => PositionalBody(t, ctor));
            Enter(t, null);
            foreach (var p in open.RecordParams) ctor.ParameterDefaults.Add(Value(_bodies.Default(p)));
            r.Add(ctor);
            return r;
        }
        // A parameterless struct constructor is rejected by the compliance check. Only instance constructors with parameters
        foreach (var declared in open.Ctors)
        {
            if (declared.IsPositional) continue;
            var made = In(t, declared)!;
            var ctor = new ExCtor(t.IsStruct ? _il.StructCtor(t, made) : _il.New(t, made));
            ctor.Parameters = ParameterNames(declared);
            if (made.Params != null)
            {
                foreach (var p in made.Params) ctor.ParameterTypes.Add(_il.Type(p.Type));
            }
            Enter(t, made);
            // An expression body (`C(int x) => X = x;`) is an expression in statement position
            ctor.Body = Lowered(_bodies.Body(declared), ctor.Id, out var placed);
            ctor.Place = placed;
            ctor.ParameterDefaults = ParameterDefaults(declared);
            r.Add(ctor);
        }
        return r;
    }
}
