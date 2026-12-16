using System.Collections.Generic;
using TcsC;
using Tcs;
using TypeTable = TcsC.TypeTable;
using TinySystem.Text;

namespace TcsVm;

/// <summary>One entry of the static field table ("type.field", first slot, type), and its index in the table.</summary>
public sealed class StaticField
{
    public string Name;
    public int Slot;
    public VType Type;
    public int Entry;

    public StaticField(string name, int slot, VType type, int entry)
    {
        Name = name;
        Slot = slot;
        Type = type;
        Entry = entry;
    }
}

/// <summary>A type with static fields, and its static fields ((Name, Statics) in the C# version).</summary>
public sealed class StaticOwner
{
    public string Name;
    public List<ExField> Statics;

    public StaticOwner(string name, List<ExField> statics)
    {
        Name = name;
        Statics = statics;
    }
}

/// <summary>A static (type, field).</summary>
public sealed class StaticKey
{
    public string Owner;
    public string Field;

    public StaticKey(string owner, string field)
    {
        Owner = owner;
        Field = field;
    }
}

/// <summary>Selector of an interface method (name and function type), and the text of its identity (name and function type).</summary>
public sealed class SelectorInfo
{
    public string Name;
    public VType Type;
    public string Key;

    public SelectorInfo(string name, VType type, string key)
    {
        Name = name;
        Type = type;
        Key = key;
    }
}

/// <summary>--trace: the files to record are those under the path prefixes a module is built with.
/// If there are none, nothing is recorded. Paths are compared with '\\' changed to '/'.</summary>
public static class VmTrace
{
    public static string Normalize(string path)
    {
        var p = path.Replace("\\", "/");
        while (p.StartsWith("./")) p = Strings.From(p, 2);
        return p;
    }

    public static bool Matches(List<string> prefixes, string path)
    {
        if (prefixes.Count == 0 || path == "") return false;
        var normalized = Normalize(path);
        foreach (var raw in prefixes)
        {
            var prefix = Normalize(raw);
            while (prefix.EndsWith("/")) prefix = Strings.Prefix(prefix, Strings.ByteLength(prefix) - 1);
            if (prefix == "" || normalized == prefix || normalized.StartsWith(prefix + "/")) return true;
        }
        return false;
    }
}

/// <summary>Location of an assignment value for --trace (#c of TVAL). The value is Leaves leaves of type Type.</summary>
public sealed class TraceValueSite
{
    public string File;
    public int Line;
    public int Col;
    public string Label;
    public VType Type;
    public int Leaves;

    public TraceValueSite(string file, int line, int col, string label, VType type, int leaves)
    {
        File = file;
        Line = line;
        Col = col;
        Label = label;
        Type = type;
        Leaves = leaves;
    }
}

/// <summary>A field of a value type (name and type).</summary>
public sealed class NamedType
{
    public string Name;
    public VType Type;

    public NamedType(string name, VType type)
    {
        Name = name;
        Type = type;
    }
}

/// <summary>One .tcsb module. Builds the type / constant / static / function tables and writes them to a byte sequence (the format is what tcsvm_load.c parses).
/// Only functions that are called (reached) are built. Output follows the IL order (Dictionary is used only for lookup).</summary>
public sealed class ModuleBuilder
{
    public const int Magic = 0x42534354; // "TCSB"
    public const int Version = 12;
    // The format of the identities of the entries (Key): a change of the texts they hash changes it
    private const int KeyFormat = 1;
    public const int NoType = 0xFFFF;

    // Tables for lookup (not enumerated. The order is in the List below)
    public Dictionary<string, ExClass> Classes = new Dictionary<string, ExClass>();
    public Dictionary<string, ExStruct> Structs = new Dictionary<string, ExStruct>();
    private List<string> _classOrder = new List<string>();
    private List<string> _structOrder = new List<string>();
    private Dictionary<string, ExEnum> _enums = new Dictionary<string, ExEnum>();

    private TypeTableStrings _strings = new TypeTableStrings();
    private List<List<int>> _consts = new List<List<int>>();
    private List<string> _constTexts = new List<string>();
    private Dictionary<string, int> _constIndex = new Dictionary<string, int>();
    private List<VType> _types = new List<VType>();
    private Dictionary<string, int> _typeIndex = new Dictionary<string, int>();
    private List<RegInfo> _statics = new List<RegInfo>();
    /// <summary>Static field table ("type.field", first slot, type). Reload maps them to the old version's statics by name
    /// (docs/tcs/object-model.md §6). The lazy-initialization flag is "type.&lt;init&gt;".</summary>
    private List<StaticField> _staticFields = new List<StaticField>();
    // "type\nfield" → static field
    private Dictionary<string, StaticField> _staticSlots = new Dictionary<string, StaticField>();
    public List<FunctionDef> Functions = new List<FunctionDef>();
    private Dictionary<string, int> _functionIndex = new Dictionary<string, int>();
    // --trace: the line table ("file:line" → index), the locations of assignment values, and the classes of the recorded files (in the order found)
    private List<string> _traceLineFiles = new List<string>();
    private List<int> _traceLines = new List<int>();
    private Dictionary<string, int> _traceLineIndex = new Dictionary<string, int>();
    private List<TraceValueSite> _traceValues = new List<TraceValueSite>();
    private List<string> _traceValueKeys = new List<string>();
    private Dictionary<string, int> _traceValueIndex = new Dictionary<string, int>();
    // The fields of classes and cells that field instructions name: the text of the identity of each (its object type and its name), and the entry of each
    // by its type's entry and its name
    private List<string> _fieldKeys = new List<string>();
    private Dictionary<int, Dictionary<string, int>> _fieldIndex = new Dictionary<int, Dictionary<string, int>>();
    // The leaf of its class each field starts at
    private List<int> _fieldFirstLeaf = new List<int>();
    // For each kind of import, by entry: the function that last named the entry (its index + 1; 0 for none) and the import it is there.
    // One function is compiled at a time, so the function being compiled finds its own imports here
    private List<List<int>> _namedBy = new List<List<int>>();
    private List<List<int>> _namedAs = new List<List<int>>();
    // For the kinds whose imports name a leaf (fields and statics), by entry and leaf: the number the pair stands for in _namedBy and _namedAs and in the
    // imports (+1; 0 for not yet), and by that number the entry and the leaf
    private List<List<List<int>>> _leafIds = new List<List<List<int>>>();
    private List<List<int>> _leafEntries = new List<List<int>>();
    private List<List<int>> _leafLeaves = new List<List<int>>();
    // How many imports of each kind the function being compiled has, and that function (its index + 1): an import's number counts only those of its kind
    private List<int> _kindCounts = new List<int>();
    private int _countsOf;
    private List<string> _tracedClasses = new List<string>();
    private Dictionary<string, bool> _tracedPaths = new Dictionary<string, bool>();
    private List<FunctionDef> _pending = new List<FunctionDef>();
    private int _pendingHead;
    public int Entry = -1;

    // Host (--ref stub) functions and values. Names are IL host names ("eng.gfx.begin")
    private Dictionary<string, ExForeignMethod> _foreignMethods = new Dictionary<string, ExForeignMethod>();
    private List<string> _foreignOrder = new List<string>();
    private Dictionary<string, ExForeignValue> _foreignValues = new Dictionary<string, ExForeignValue>();
    // The functions lifted out of the bodies, by identity
    private Dictionary<EntityId, IlLifted> _lambdas = new Dictionary<EntityId, IlLifted>();
    // Where the body each lifted function is lifted out of is (ExportResult.LambdaPlaces)
    private Dictionary<EntityId, BodyPlace> _lambdaPlaces = new Dictionary<EntityId, BodyPlace>();
    // The hash of the content of each lifted function hashed so far (Content)
    private Dictionary<EntityId, Hash128> _contents = new Dictionary<EntityId, Hash128>();

    // The first error of the conversion this module is built in
    public readonly CFail Fail;

    // The text of the entities the export names (the names this module writes)
    public readonly Labels Labels;

    private readonly List<string> _traces;

    public ModuleBuilder(ExportResult program, List<string> traces, CFail fail)
    {
        for (int k = 0; k < VImport.Kinds; k++)
        {
            _namedBy.Add(new List<int>());
            _namedAs.Add(new List<int>());
            _leafIds.Add(new List<List<int>>());
            _leafEntries.Add(new List<int>());
            _leafLeaves.Add(new List<int>());
            _kindCounts.Add(0);
        }
        _traces = traces;
        Fail = fail;
        Labels = program.Labels;
        foreach (var c in program.Classes)
        {
            var name = Labels.Name(c.Id);
            if (!Classes.ContainsKey(name)) _classOrder.Add(name);
            Classes[name] = c;
        }
        foreach (var s in program.Structs)
        {
            var name = Labels.Name(s.Id);
            if (!Structs.ContainsKey(name)) _structOrder.Add(name);
            Structs[name] = s;
        }
        foreach (var m in program.ForeignMethods)
        {
            var name = Labels.Full(m.Id);
            if (!_foreignMethods.ContainsKey(name)) _foreignOrder.Add(name);
            _foreignMethods[name] = m;
        }
        foreach (var v in program.ForeignValues) _foreignValues[Labels.Full(v.Id)] = v;
        foreach (var e in program.EnumTypes)
        {
            _enums[Labels.Name(e.Id)] = e;
        }
        foreach (var f in program.Lambdas) _lambdas[f.Id] = f;
        _lambdaPlaces = program.LambdaPlaces;
    }

    /// <summary>The lifted function of this identity (an IlMakeClosure names one).</summary>
    public IlLifted Lambda(EntityId id) => _lambdas[id];

    /// <summary>Where the body the lifted function of this identity is lifted out of is (null: in no file).</summary>
    public BodyPlace? LambdaPlace(EntityId id)
    {
        BodyPlace? place;
        return _lambdaPlaces.TryGetValue(id, out place) ? place : null;
    }

    /// <summary>The hash of the content of a lifted function: its IL without positions, with each closure it makes hashed as the content of that
    /// function. Reload maps a live closure by it (tcs_map_func), so two lifted functions that differ only in a function value they make differ.</summary>
    public Hash128 Content(EntityId id)
    {
        Hash128 content;
        if (_contents.TryGetValue(id, out content)) return content;
        var h = new IlHash(inner => Content(inner));
        h.Tree(_lambdas[id].Body);
        content = h.Finish();
        _contents[id] = content;
        return content;
    }

    /// <summary>Name of a class in the module's type table (the name written to the type table).</summary>
    public List<string> UsedClasses()
    {
        var names = new List<string>();
        foreach (var t in _types)
        {
            if (t.Tag == VT.Class) names.Add(t.Display());
        }
        return names;
    }

    public ExClass? ClassInfo(string name)
    {
        ExClass? c;
        if (Classes.TryGetValue(name, out c)) return c;
        return null;
    }

    public ExForeignMethod? ForeignMethod(string name)
    {
        ExForeignMethod? m;
        if (_foreignMethods.TryGetValue(name, out m)) return m;
        return null;
    }

    /// <summary>Method of a `--ref` interface (receiver is the interface's display name, method is the C# name).</summary>
    public ExForeignMethod? ForeignInterfaceMethod(string receiver, string method)
    {
        foreach (var name in _foreignOrder)
        {
            var m = _foreignMethods[name];
            // IL calls it by the host name (snake_case)
            if (m.Receiver != null && Labels.Name(m.Receiver) == receiver && (m.MethodName == method || Labels.Full(m.Id).EndsWith("." + method))) return m;
        }
        return null;
    }

    public ExForeignValue? ForeignValue(string name)
    {
        ExForeignValue? v;
        if (_foreignValues.TryGetValue(name, out v)) return v;
        return null;
    }

    public bool IsStruct(string name) => Structs.ContainsKey(name);

    public bool IsClass(string name) => Classes.ContainsKey(name);

    /// <summary>Name of a type that can have static fields (class or struct).</summary>


    // ---- Types ----

    public VType Map(IlType t)
    {
        switch (t.Kind)
        {
            case IlTypeKind.Void: return VType.Void;
            case IlTypeKind.Int:
            case IlTypeKind.Char:
            case IlTypeKind.Byte:
            case IlTypeKind.UInt:
            case IlTypeKind.Short:
            case IlTypeKind.UShort:
            case IlTypeKind.SByte:
                return VType.Int;
            case IlTypeKind.Float: return VType.Float;
            case IlTypeKind.Bool: return VType.Bool;
            case IlTypeKind.String: return VType.String;
            case IlTypeKind.Object: return VType.Object;
            case IlTypeKind.Utf8Bytes: return VType.Utf8();
            case IlTypeKind.Random: return VType.Random();
            case IlTypeKind.Class:
            case IlTypeKind.Interface:
                {
                    var name = Labels.Name(t.Def!);
                    ExClass? cls;
                    if (Classes.TryGetValue(name, out cls)) return cls.IsInterface ? VType.OfIface(name) : VType.OfClass(name);
                    Fail.Internal("no entry for the type " + name);
                    return VType.Void;
                }
            // An interface of a --ref module (X-4): VM classes implement it and the C module calls it. Held as object inside the VM
            case IlTypeKind.HostInterface: return VType.OfHostIface(Labels.Name(t.Def!));
            case IlTypeKind.Struct:
                {
                    var name = Labels.Name(t.Def!);
                    if (Structs.ContainsKey(name)) return VType.OfStruct(name);
                    Fail.Internal("no entry for the type " + name);
                    return VType.Void;
                }
            // An enum is i32 (il-spec §2)
            case IlTypeKind.Enum:
                {
                    var name = Labels.Name(t.Def!);
                    if (_enums.ContainsKey(name)) return VType.Int;
                    Fail.Internal("no entry for the type " + name);
                    return VType.Void;
                }
            case IlTypeKind.Array: return VType.OfArray(Map(t.Elem));
            // A nullable annotation on a reference type does not change the type
            case IlTypeKind.Nullable:
                {
                    var inner = Map(t.Elem);
                    return inner.IsRef ? inner : VType.OfNullable(inner);
                }
            // Dictionary Keys / Values are a List in insertion order in the VM (the receiver of LINQ)
            case IlTypeKind.DictKeys:
            case IlTypeKind.DictValues:
                {
                    var dict = Map(t.Elem);
                    if (Fail.Failed) return VType.Void;
                    if (dict.Tag == VT.Dict) return VType.OfList(t.Kind == IlTypeKind.DictKeys ? dict.Key! : dict.Value!);
                    Fail.Internal("type '" + IlType.Text(t, Labels) + "' is not in the VM yet");
                    return VType.Void;
                }
        }
        var args = new List<VType>();
        foreach (var a in t.Args) args.Add(Map(a));
        var ret = t.Ret != null ? Map(t.Ret) : VType.Void;
        if (Fail.Failed) return VType.Void;
        switch (t.Kind)
        {
            case IlTypeKind.List: return VType.OfList(args[0]);
            case IlTypeKind.Dict: return VType.OfDict(args[0], args[1]);
            case IlTypeKind.Func: return VType.OfFunc(args, ret);
            case IlTypeKind.KeyValuePair: return VType.OfKvp(args[0], args[1]);
            case IlTypeKind.Queue: return VType.OfQueue(args[0]);
            case IlTypeKind.HashSet: return VType.OfSet(args[0]);
        }
        Fail.Internal("type '" + IlType.Text(t, Labels) + "' is not in the VM yet");
        return VType.Void;
    }

    // Leaf sequence of a type (computed only once per type. The caller does not modify the sequence)
    private Dictionary<string, List<Leaf>> _leaves = new Dictionary<string, List<Leaf>>();
    private Dictionary<string, List<Leaf>> _objectLeaves = new Dictionary<string, List<Leaf>>();

    public List<Leaf> Leaves(VType t)
    {
        // Not looked up by display name (the user class `@float` and float, and the user class Random and TinySystem.Random, have the same display name)
        string key = t.Ident();
        List<Leaf>? cached;
        if (_leaves.TryGetValue(key, out cached)) return cached;
        var list = new List<Leaf>();
        Flatten(t, "", list, 0);
        if (!Fail.Failed) _leaves[key] = list;
        return list;
    }

    private static string SubPath(string path, string name) => path == "" ? name : path + "." + name;

    private void Flatten(VType t, string path, List<Leaf> list, int depth)
    {
        if (Fail.Failed) return;
        if (depth > 32)
        {
            Fail.Limit("struct nesting too deep");
            return;
        }
        switch (t.Tag)
        {
            case VT.Struct:
                foreach (var f in Structs[t.Name].Fields)
                {
                    if (!f.IsStatic) Flatten(Map(f.Type), SubPath(path, Labels.Name(f.Id)), list, depth + 1);
                }
                return;
            case VT.Nullable:
                list.Add(new Leaf(SubPath(path, "HasValue"), VType.Bool));
                Flatten(t.Inner!, SubPath(path, "Value"), list, depth + 1);
                return;
            case VT.Kvp:
                Flatten(t.Key!, SubPath(path, "Key"), list, depth + 1);
                Flatten(t.Value!, SubPath(path, "Value"), list, depth + 1);
                return;
            case VT.Tuple:
                for (int k = 0; k < t.Items.Count; k++)
                {
                    if (t.Items[k].Tag != VT.Void) Flatten(t.Items[k], SubPath(path, "Item" + (k + 1)), list, depth + 1);
                }
                return;
            case VT.Utf8:
                list.Add(new Leaf(SubPath(path, "S"), VType.String));
                list.Add(new Leaf(SubPath(path, "O"), VType.Int));
                list.Add(new Leaf(SubPath(path, "Length"), VType.Int));
                return;
        }
        if (t.Tag == VT.Prim || t.IsRef)
        {
            list.Add(new Leaf(path, t));
            return;
        }
        Fail.Internal("no leaves for " + t.Display());
    }

    /// <summary>Leaves of a class instance (instance fields expanded down to structs). A cell gives the leaves of the value inside.</summary>
    public List<Leaf> ObjectLeaves(VType t)
    {
        if (t.Tag == VT.Cell) return Leaves(t.Inner!);
        string key = t.Ident();
        List<Leaf>? cached;
        if (_objectLeaves.TryGetValue(key, out cached)) return cached;
        var list = new List<Leaf>();
        foreach (var f in Classes[t.Name].Fields)
        {
            if (!f.IsStatic) Flatten(Map(f.Type), Labels.Name(f.Id), list, 0);
        }
        if (!Fail.Failed) _objectLeaves[key] = list;
        return list;
    }

    public VType FieldType(VType owner, string field)
    {
        if (owner.Tag == VT.Nullable && field == "Value") return owner.Inner!;
        if (owner.Tag == VT.Nullable && field == "HasValue") return VType.Bool;
        if (owner.Tag == VT.Kvp && field == "Key") return owner.Key!;
        if (owner.Tag == VT.Kvp && field == "Value") return owner.Value!;
        if (owner.Tag == VT.Utf8 && field == "Length") return VType.Int;
        List<ExField> fields;
        if (owner.Tag == VT.Class) fields = Classes[owner.Name].Fields;
        else if (owner.Tag == VT.Struct) fields = Structs[owner.Name].Fields;
        else
        {
            Fail.Internal("field '" + field + "' of " + owner.Display() + " is not in the VM yet");
            return VType.Void;
        }
        foreach (var f in fields)
        {
            if (Labels.Name(f.Id) == field && !f.IsStatic) return Map(f.Type);
        }
        Fail.Internal("no field '" + field + "' in " + owner.Display());
        return VType.Void;
    }

    /// <summary>Type table index of the entry of an enum (its members; String.FormatEnum looks names up there).</summary>
    public int EnumIndex(string enumName)
    {
        var name = enumName;
        if (!_enums.ContainsKey(name))
        {
            Fail.Internal("no enum " + enumName);
            return NoType;
        }
        var t = VType.OfEnum(name);
        int i;
        if (_typeIndex.TryGetValue(t.Ident(), out i)) return i;
        // The VM holds the member names as string constants, which need the string type
        TypeIndex(VType.String);
        i = _types.Count;
        _types.Add(t);
        _typeIndex[t.Ident()] = i;
        if (_types.Count > NoType) Fail.Limit("too many types");
        return i;
    }

    public int TypeIndex(VType t)
    {
        if (t.Tag == VT.Prim || t.Tag == VT.Null) return NoType;
        int i;
        if (_typeIndex.TryGetValue(t.Ident(), out i)) return i;
        if (!t.IsRef && !t.IsAggregate)
        {
            Fail.Internal("no type index for " + t.Display());
            return NoType;
        }
        i = _types.Count;
        _types.Add(t);
        _typeIndex[t.Ident()] = i;
        if (_types.Count > NoType)
        {
            Fail.Limit("too many types");
            return NoType;
        }
        // Inner types also go into the table (a recursive class stops because it already took its index above)
        switch (t.Tag)
        {
            case VT.Class:
                foreach (var l in ObjectLeaves(t)) TypeIndex(l.Type);
                foreach (var iface in Interfaces(t.Name)) TypeIndex(VType.OfIface(iface));
                foreach (var iface in HostInterfaces(t.Name)) TypeIndex(iface);
                break;
            case VT.Cell:
                foreach (var l in ObjectLeaves(t)) TypeIndex(l.Type);
                break;
            case VT.Array:
                TypeIndex(t.Elem!);
                break;
            case VT.List:
            case VT.Queue:
            case VT.Set:
                TypeIndex(t.Elem!);
                break;
            case VT.Dict:
                if (t.Key!.IsAggregate)
                {
                    Fail.Internal(t.Display() + ": struct keys are not in the VM yet");
                    return i;
                }
                TypeIndex(t.Key);
                TypeIndex(t.Value!);
                break;
            case VT.Func:
                foreach (var p in t.Params)
                {
                    foreach (var l in Leaves(p)) TypeIndex(l.Type);
                }
                if (t.Ret!.Tag != VT.Void)
                {
                    foreach (var l in Leaves(t.Ret)) TypeIndex(l.Type);
                }
                break;
            default:
                if (t.IsAggregate)
                {
                    foreach (var l in Leaves(t)) TypeIndex(l.Type);
                }
                break;
        }
        return i;
    }

    public RegInfo Info(VType leafType) => new RegInfo(leafType.Tag == VT.Prim ? leafType.PKind : Kind.Ref, TypeIndex(leafType));

    // ---- interface ----

    /// <summary>Interfaces a class implements (only those in the program).</summary>
    public List<string> Interfaces(string cls)
    {
        var r = new List<string>();
        foreach (var id in Classes[cls].Interfaces)
        {
            var n = Labels.Name(id);
            ExClass? i;
            if (Classes.TryGetValue(n, out i) && i.IsInterface) r.Add(n);
        }
        return r;
    }

    /// <summary>--ref module interfaces a class implements (X-4). The C module's interface check looks them up by name (object-model §10.6).</summary>
    public List<VType> HostInterfaces(string cls)
    {
        var r = new List<VType>();
        foreach (var n in Classes[cls].HostInterfaces) r.Add(VType.OfHostIface(Labels.Name(n)));
        return r;
    }

    /// <summary>Function type of a method call. out parameters are removed from the parameters, and the return value and out values are returned as multiple values (Tuple)
    /// (the implementing function returns the out leaves after the return value leaves).</summary>
    public VType SelectorType(ExMethod method)
    {
        var types = new List<VType>();
        foreach (var p in method.ParameterTypes) types.Add(Map(p));
        var ret = Map(method.ReturnType);
        if (method.OutParameters.Count == 0) return VType.OfFunc(types, ret);
        var ins = new List<VType>();
        var outTypes = new List<VType>();
        if (ret.Tag != VT.Void) outTypes.Add(ret);
        for (int i = 0; i < method.Parameters.Count; i++)
        {
            if (method.OutParameters.Contains(method.Parameters[i])) outTypes.Add(types[i]);
            else ins.Add(types[i]);
        }
        return VType.OfFunc(ins, VType.OfTuple(outTypes));
    }

    /// <summary>Whether a class implements an interface (including inherited interfaces).</summary>
    private bool Implements(string cls, string iface)
    {
        var seen = new HashSet<string>();
        // C# Stack: pops in the reverse order of pushing
        var work = new List<string>();
        foreach (var i in Interfaces(cls)) work.Add(i);
        while (work.Count > 0)
        {
            var i = work[work.Count - 1];
            work.RemoveAt(work.Count - 1);
            if (i == iface) return true;
            if (seen.Contains(i)) continue;
            seen.Add(i);
            foreach (var m0 in Classes[i].Interfaces)
            {
                string m = Labels.Name(m0);
                if (Classes.ContainsKey(m)) work.Add(m);
            }
        }
        return false;
    }

    private List<SelectorInfo> _selectors = new List<SelectorInfo>();
    private Dictionary<string, int> _selectorIndex = new Dictionary<string, int>();
    private Dictionary<string, List<TypeTableItable>> _itables = new Dictionary<string, List<TypeTableItable>>();

    /// <summary>Selector of an interface method. Puts functions into the itables of implementing classes (builds methods only for reached classes).
    /// requestMethod returns a function index from (class, implementing method, selector function type).</summary>
    public int Selector(string iface0, ExMethod method, System.Func<string, ExMethod, VType, int> requestMethod)
    {
        // One selector per name and function type (a specialized generic interface has the same name with different types: IGen<int> and IGen<string>)
        var ft = SelectorType(method);
        var methodName = Labels.Name(method.Id);
        string key = methodName + ":" + ft.Display();
        int i;
        if (_selectorIndex.TryGetValue(key, out i)) return i;
        i = _selectors.Count;
        // CALLI holds the selector in its 16-bit c after loading
        if (i > 0xFFFF) Fail.Limit("more than 65536 interface methods");
        _selectors.Add(new SelectorInfo(methodName, ft, key));
        _selectorIndex[key] = i;
        TypeIndex(ft);
        string iface = iface0;
        foreach (var name in _classOrder)
        {
            var cls = Classes[name];
            if (cls.IsInterface || cls.IsExternal || Interfaces(name).Count == 0) continue;
            ExMethod? impl = null;
            foreach (var m in cls.Methods)
            {
                if (Labels.Name(m.Id) == methodName && !m.IsStatic)
                {
                    impl = m;
                    break;
                }
            }
            if (impl == null) continue;
            // Implementations with different types exist only in classes that implement this interface (an adapter matches the types)
            bool same = VType.Same(SelectorType(impl), ft);
            if (!same && !Implements(name, iface)) continue;
            List<TypeTableItable>? table;
            if (!_itables.TryGetValue(name, out table))
            {
                table = new List<TypeTableItable>();
                _itables[name] = table;
            }
            table.Add(new TypeTableItable(i, requestMethod(name, impl, ft)));
        }
        return i;
    }

    // ---- Functions CALLR calls: runtime operations by their number, host functions by name ----

    private List<RuntimeCall> _calls = new List<RuntimeCall>();
    private Dictionary<int, int> _builtinIndex = new Dictionary<int, int>();
    private Dictionary<string, int> _hostIndex = new Dictionary<string, int>();

    /// <summary>The entry of CALLR for the runtime function of op (the VM binds it by the number of op).</summary>
    public int Builtin(BuiltinOp op)
    {
        int n = (int)op;
        int i;
        if (_builtinIndex.TryGetValue(n, out i)) return i;
        i = _calls.Count;
        // CALLR holds the entry in its 16-bit c after loading
        if (i > 0xFFFF) Fail.Limit("more than 65536 runtime and host functions");
        _calls.Add(new RuntimeCall(false, n, ""));
        _builtinIndex[n] = i;
        return i;
    }

    /// <summary>The entry of CALLR for the host function of this name.</summary>
    public int Host(string name)
    {
        int i;
        if (_hostIndex.TryGetValue(name, out i)) return i;
        i = _calls.Count;
        if (i > 0xFFFF) Fail.Limit("more than 65536 runtime and host functions");
        _calls.Add(new RuntimeCall(true, 0, name));
        _hostIndex[name] = i;
        return i;
    }

    // ---- Constants ----

    /// <summary>The entry of a string constant (one entry for each sequence of bytes).</summary>
    public int Const(string text)
    {
        var utf8 = VBytes.Utf8(text);
        string key = VBytes.Base64(utf8);
        int i;
        if (!_constIndex.TryGetValue(key, out i))
        {
            i = _consts.Count;
            _consts.Add(utf8);
            _constTexts.Add(text);
            _constIndex[key] = i;
        }
        TypeIndex(VType.String);
        return i;
    }

    // ---- Fields ----

    /// <summary>The entry of a field of a class or a cell (a cell has the one field "value"), which a field instruction names.</summary>
    public int Field(VType owner, string field)
    {
        int type = TypeIndex(owner);
        Dictionary<string, int>? byName;
        if (!_fieldIndex.TryGetValue(type, out byName))
        {
            byName = new Dictionary<string, int>();
            _fieldIndex[type] = byName;
        }
        int i;
        if (byName.TryGetValue(field, out i)) return i;
        i = _fieldKeys.Count;
        _fieldKeys.Add(owner.Ident() + "\n" + field);
        byName[field] = i;
        // Where the field starts among the leaves of its class (the one field of a cell starts at 0)
        int first = 0;
        if (owner.Tag == VT.Class)
        {
            foreach (var f in Classes[owner.Name].Fields)
            {
                if (f.IsStatic) continue;
                if (Labels.Name(f.Id) == field) break;
                first += Leaves(Map(f.Type)).Count;
            }
        }
        _fieldFirstLeaf.Add(first);
        return i;
    }

    // ---- Imports ----

    /// <summary>The import of function f that names the entry of a kind (docs/tcs/vm-design.md §9.3), added the first time f names it.</summary>
    public int Import(FunctionDef f, int kind, int entry) => Named(f, kind, entry);

    /// <summary>The import of function f that names a leaf of a field (VImport.Field) or of a static (VImport.Static): each leaf of one is an import of
    /// its own, so an instruction holds no leaf. A type has at most 65536 leaves (the VM counts them in 16 bits), and a field instruction holds the
    /// leaf of the class after loading in its 16-bit c.</summary>
    public int LeafImport(FunctionDef f, int kind, int entry, int leaf)
    {
        if (leaf > 0xFFFF || (kind == VImport.Field && _fieldFirstLeaf[entry] + leaf > 0xFFFF))
            Fail.Limit(f.Name + ": a leaf past the 65536th of its " + (kind == VImport.Field ? "class" : "static"));
        var ids = _leafIds[kind];
        while (ids.Count <= entry) ids.Add(new List<int>());
        var of = ids[entry];
        while (of.Count <= leaf) of.Add(0);
        if (of[leaf] == 0)
        {
            _leafEntries[kind].Add(entry);
            _leafLeaves[kind].Add(leaf);
            of[leaf] = _leafEntries[kind].Count;
        }
        return Named(f, kind, of[leaf] - 1);
    }

    // The import of f for what key stands for in a kind (the entry, or the number of a pair of an entry and a leaf); f names each at most once. An
    // import's number counts only the imports of its kind, so that the operands of one kind reach as many as their width holds whatever else the function
    // names. One function is compiled at a time, so the counts are those of the function being compiled
    private int Named(FunctionDef f, int kind, int key)
    {
        var by = _namedBy[kind];
        var at = _namedAs[kind];
        while (by.Count <= key)
        {
            by.Add(0);
            at.Add(0);
        }
        if (by[key] == f.Index + 1) return at[key];
        if (_countsOf != f.Index + 1)
        {
            for (int k = 0; k < _kindCounts.Count; k++) _kindCounts[k] = 0;
            _countsOf = f.Index + 1;
        }
        int i = _kindCounts[kind];
        if (i > ImportLimit(kind)) Fail.Limit(f.Name + ": more than " + (ImportLimit(kind) + 1) + " imports of one kind");
        _kindCounts[kind] = i + 1;
        f.ImportKinds.Add(kind);
        f.ImportEntries.Add(key);
        by[key] = f.Index + 1;
        at[key] = i;
        return i;
    }

    // The largest number of an import of a kind, as its operand holds it (docs/tcs/vm-design.md §7.1): a type is also a register type, where 0xFFFF
    // is no type, a trace value location takes c and x (24 bits), and a static, a string constant and a trace line are an immediate (32 bits)
    private static int ImportLimit(int kind)
    {
        if (kind == VImport.Type) return 0xFFFE;
        if (kind == VImport.TraceValue) return 0xFFFFFF;
        if (kind == VImport.Static || kind == VImport.Const || kind == VImport.TraceLine) return 0x7FFFFFFE;
        return 0xFFFF;
    }

    // ---- static ----

    /// <summary>The entry of a static field in the static field table (its type goes into type).</summary>
    public int Static(string cls0, string field, out VType type)
    {
        string cls = cls0;
        string key = cls + "\n" + field;
        StaticField? s;
        if (_staticSlots.TryGetValue(key, out s))
        {
            type = s.Type;
            return s.Entry;
        }
        List<ExField> fields = StaticFieldsOf(cls);
        ExField? info = null;
        foreach (var f in fields)
        {
            if (Labels.Name(f.Id) == field && f.IsStatic)
            {
                info = f;
                break;
            }
        }
        if (info == null)
        {
            Fail.Internal("no static '" + field + "' in " + cls);
            type = VType.Int;
            return 0;
        }
        type = Map(info.Type);
        int slot = _statics.Count;
        foreach (var l in Leaves(type)) _statics.Add(Info(l.Type));
        var sf = new StaticField(Names.Display(cls, field), slot, type, _staticFields.Count);
        _staticFields.Add(sf);
        _staticSlots[key] = sf;
        return sf.Entry;
    }

    private List<ExField> StaticFieldsOf(string owner)
    {
        ExClass? c;
        if (Classes.TryGetValue(owner, out c)) return c.Fields;
        ExStruct? s;
        if (Structs.TryGetValue(owner, out s)) return s.StaticFields;
        return new List<ExField>();
    }

    // ---- Static initialization (same as il-spec and tcs2c): types whose initializers are only constants are initialized first,
    //      other types only once, on the first read or write of a static (same as C# §15.5.6.2; handles forward references and cycles) ----

    /// <summary>Types with static fields (classes and structs) in declaration order.</summary>
    public List<StaticOwner> StaticOwners()
    {
        var r = new List<StaticOwner>();
        foreach (var name in _classOrder)
        {
            var c = Classes[name];
            if (c.IsInterface || c.IsExternal) continue;
            var statics = new List<ExField>();
            foreach (var f in c.Fields)
            {
                if (f.IsStatic) statics.Add(f);
            }
            r.Add(new StaticOwner(name, statics));
        }
        foreach (var name in _structOrder)
        {
            var s = Structs[name];
            if (s.StaticFields.Count == 0) continue;
            var statics = new List<ExField>();
            foreach (var f in s.StaticFields)
            {
                if (f.IsStatic) statics.Add(f);
            }
            r.Add(new StaticOwner(name, statics));
        }
        return r;
    }

    public bool IsLazyStatic(string owner0)
    {
        string owner = owner0;
        ExClass? c;
        if (Classes.TryGetValue(owner, out c)) return c.LazyStatics;
        ExStruct? s;
        if (Structs.TryGetValue(owner, out s)) return s.LazyStatics;
        return false;
    }

    private Dictionary<string, int> _initFlags = new Dictionary<string, int>();

    /// <summary>The entry of the "initialization started" flag of a lazily initialized type (a bool static) in the static field table.</summary>
    public int InitFlag(string owner0)
    {
        string owner = owner0;
        int entry;
        if (_initFlags.TryGetValue(owner, out entry)) return entry;
        entry = _staticFields.Count;
        _staticFields.Add(new StaticField(Names.StaticInitFlag(owner), _statics.Count, VType.Bool, entry));
        _statics.Add(new RegInfo(Kind.Bool, NoType));
        _initFlags[owner] = entry;
        return entry;
    }

    private int _sharedRandom = -1;

    /// <summary>The entry of the hidden static that holds Random.Shared (created and seeded on first reference) in the static field table.</summary>
    public int SharedRandom()
    {
        if (_sharedRandom >= 0) return _sharedRandom;
        _sharedRandom = _staticFields.Count;
        _staticFields.Add(new StaticField("TinySystem.Random.Shared", _statics.Count, VType.Random(), _sharedRandom));
        _statics.Add(Info(VType.Random()));
        return _sharedRandom;
    }

    // ---- Functions ----

    /// <summary>Returns the function index. If it is new, creates it and queues it for compilation.</summary>
    public int Request(string name, System.Action<FunctionDef> compile)
    {
        int i;
        if (_functionIndex.TryGetValue(name, out i)) return i;
        i = Functions.Count;
        if (i > 0xFFFF)
        {
            Fail.Limit("too many functions");
            return 0;
        }
        var def = new FunctionDef(name);
        def.Index = i;
        def.Compile = compile;
        Functions.Add(def);
        _functionIndex[name] = i;
        _pending.Add(def);
        return i;
    }

    /// <summary>Function index (-1 if missing).</summary>
    public int FindFunction(string name)
    {
        int i;
        if (_functionIndex.TryGetValue(name, out i)) return i;
        return -1;
    }

    /// <summary>Compiles until the queue is empty (if a compiled function calls new functions, they are queued too).</summary>
    public void CompilePending()
    {
        while (_pendingHead < _pending.Count && !Fail.Failed)
        {
            var def = _pending[_pendingHead];
            _pendingHead++;
            def.Compile!(def);
            // Attaches the location of the statement being compiled to the error. Uses the same form as other diagnostics so the host can show the line
            if (Fail.Failed && def.At != null)
                Fail.Error = def.At.File + "(" + def.At.Line + "," + def.At.Col + "): error TCS1001: " + Fail.Error;
        }
    }

    public int Str(string s) => _strings.Str(s);

    // ---- --trace ----

    public bool IsTraced(string path)
    {
        bool traced;
        if (_tracedPaths.TryGetValue(path, out traced)) return traced;
        traced = VmTrace.Matches(_traces, path);
        _tracedPaths[path] = traced;
        return traced;
    }

    /// <summary>Index into the line table (#imm of TRACE).</summary>
    public int TraceLine(string path, int line)
    {
        string file = VmTrace.Normalize(path);
        string key = file + ":" + line;
        int index;
        if (_traceLineIndex.TryGetValue(key, out index)) return index;
        index = _traceLines.Count;
        _traceLineFiles.Add(file);
        _traceLines.Add(line);
        _traceLineIndex[key] = index;
        return index;
    }

    /// <summary>Index of an assignment value location (TVAL names it, in its 24 bits of c and x). One location written twice (an initial value in every
    /// constructor) is one entry.</summary>
    public int TraceValue(string path, int line, int col, string label, VType type, int leaves)
    {
        var site = new TraceValueSite(VmTrace.Normalize(path), line, col, label, type, leaves);
        string key = site.File + ":" + line + ":" + col + ":" + label + ":" + type.Ident() + ":" + leaves;
        int i;
        if (_traceValueIndex.TryGetValue(key, out i)) return i;
        i = _traceValues.Count;
        if (i > 0xFFFFFF) Fail.Limit("more than 16777216 --trace value locations");
        _traceValues.Add(site);
        _traceValueKeys.Add(key);
        _traceValueIndex[key] = i;
        return i;
    }

    public void TraceClass(string name)
    {
        if (!_tracedClasses.Contains(name)) _tracedClasses.Add(name);
    }

    // ---- Output ----

    /// <summary>The static (type, field) pairs of the module (a reload compares them with the next version's).</summary>
    public List<StaticKey> StaticKeys()
    {
        var statics = new List<StaticKey>();
        foreach (var s in _staticFields)
        {
            int dot = LastDot(s.Name);
            statics.Add(new StaticKey(ContractFacts.Sub(s.Name, 0, dot), ContractFacts.Sub(s.Name, dot + 1, ContractFacts.Len(s.Name))));
        }
        return statics;
    }

    private static int LastDot(string s)
    {
        var u = new Utf8Bytes(s);
        for (int i = u.Length - 1; i >= 0; i--)
        {
            if (u[i] == '.') return i;
        }
        return -1;
    }

    public List<int> Write()
    {
        foreach (var f in Functions)
        {
            Str(f.Name);
            Str(f.File);
        }
        foreach (var s in _selectors) Str(s.Name);
        foreach (var call in _calls)
        {
            if (call.Host) Str(call.Name);
        }
        // Names of the --trace tables and types of the value locations (decided before the type table)
        foreach (var f in Functions) Str(f.Path);
        foreach (var file in _traceLineFiles) Str(file);
        var traceInfos = new List<TypeTableInfo>();
        foreach (var site in _traceValues)
        {
            Str(site.File);
            Str(site.Label);
            traceInfos.Add(FieldInfo(site.Type));
        }
        foreach (var name in _tracedClasses) Str(name);
        // Types in the static field table are decided before the type table (struct types are added to the table)
        var staticNames = new List<int>();
        var staticInfos = new List<TypeTableInfo>();
        foreach (var s in _staticFields)
        {
            staticNames.Add(Str(s.Name));
            staticInfos.Add(FieldInfo(s.Type));
        }
        // Type table (docs/tcs/object-model.md §4). Names go into the string table first
        var entries = new List<TypeTableEntry>();
        for (int i = 0; i < _types.Count; i++) entries.Add(TypeEntry(_types[i]));
        foreach (var name in TypeTable.Names(entries)) Str(name);

        // The identity of each entry an import can name, by kind and entry (docs/tcs/vm-design.md §9.3)
        var keys = new List<List<Hash128>>();
        for (int k = 0; k < VImport.Kinds; k++) keys.Add(new List<Hash128>());
        foreach (var f in Functions) keys[VImport.Function].Add(Key(f.Name));
        foreach (var t in _types) keys[VImport.Type].Add(Key(t.Ident()));
        foreach (var s in _staticFields) keys[VImport.Static].Add(Key(s.Name));
        foreach (var f in _fieldKeys) keys[VImport.Field].Add(Key(f));
        foreach (var c in _constTexts) keys[VImport.Const].Add(Key(c));
        foreach (var s in _selectors) keys[VImport.Selector].Add(Key(s.Key));
        // A runtime function by its number (its row of BuiltinTable), a host function by its name
        foreach (var call in _calls) keys[VImport.Call].Add(call.Host ? Key(call.Name) : new Hash128(call.Op, 0, 0, 0));
        for (int i = 0; i < _traceLines.Count; i++) keys[VImport.TraceLine].Add(Key(_traceLineFiles[i] + ":" + _traceLines[i]));
        foreach (var v in _traceValueKeys) keys[VImport.TraceValue].Add(Key(v));

        var w = new List<int>();
        VBytes.I32(w, Magic);
        VBytes.I32(w, Version);
        VBytes.I32(w, OpAbi.Hash);
        VBytes.I32(w, BuiltinTable.Hash);

        VBytes.I32(w, _strings.Strings.Count);
        // The string table does not grow while writing (all names were added above)
        foreach (var s in _strings.Strings)
        {
            var b = VBytes.Utf8(s);
            VBytes.I32(w, b.Count);
            VBytes.Bytes(w, b);
        }

        VBytes.I32(w, _consts.Count);
        for (int i = 0; i < _consts.Count; i++)
        {
            VBytes.I32(w, _consts[i].Count);
            VBytes.Bytes(w, _consts[i]);
            WriteKey(w, keys[VImport.Const][i]);
        }

        TypeTable.Write(w, entries, _strings);
        // The identity of each type, then of each field of each class (in the order of the type table)
        foreach (var k in keys[VImport.Type]) WriteKey(w, k);
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].TKind != TypeTable.Class) continue;
            foreach (var f in entries[i].Fields) WriteKey(w, Key(_types[i].Ident() + "\n" + f.Name));
        }

        VBytes.I32(w, _selectors.Count);
        for (int i = 0; i < _selectors.Count; i++)
        {
            VBytes.I32(w, Str(_selectors[i].Name));
            VBytes.U16(w, TypeIndex(_selectors[i].Type));
            WriteKey(w, keys[VImport.Selector][i]);
        }

        VBytes.I32(w, _calls.Count);
        for (int i = 0; i < _calls.Count; i++)
        {
            var call = _calls[i];
            VBytes.U8(w, call.Host ? 1 : 0);
            VBytes.I32(w, call.Host ? Str(call.Name) : call.Op);
            WriteKey(w, keys[VImport.Call][i]);
        }

        VBytes.I32(w, _statics.Count);
        foreach (var info in _statics) WriteInfo(w, info);
        VBytes.I32(w, _staticFields.Count);
        for (int i = 0; i < _staticFields.Count; i++)
        {
            VBytes.I32(w, staticNames[i]);
            VBytes.I32(w, _staticFields[i].Slot);
            VBytes.U8(w, staticInfos[i].Kind);
            VBytes.U16(w, staticInfos[i].Type);
            WriteKey(w, keys[VImport.Static][i]);
        }

        VBytes.I32(w, Functions.Count);
        for (int fi = 0; fi < Functions.Count; fi++)
        {
            var f = Functions[fi];
            if (!f.HasCode)
            {
                Fail.Internal("function " + f.Name + " has no body");
                return w;
            }
            VBytes.I32(w, Str(f.Name));
            VBytes.I32(w, Str(f.File));
            VBytes.I32(w, f.Print);
            WriteKey(w, keys[VImport.Function][fi]);
            VBytes.U16(w, f.NParams);
            VBytes.U16(w, f.Rets.Count);
            VBytes.U16(w, f.Regs.Count);
            // The imports: a kind and the identity of the entry it names (a call is a runtime function or a host function), and the leaf inside it for a
            // field and a static
            VBytes.I32(w, f.ImportKinds.Count);
            for (int i = 0; i < f.ImportKinds.Count; i++)
            {
                int kind = f.ImportKinds[i];
                int entry = f.ImportEntries[i];
                bool leafKind = kind == VImport.Field || kind == VImport.Static;
                if (leafKind) entry = _leafEntries[kind][f.ImportEntries[i]];
                VBytes.U8(w, kind == VImport.Call && _calls[entry].Host ? VImport.Host : kind);
                WriteKey(w, keys[kind][entry]);
                if (leafKind) VBytes.U16(w, _leafLeaves[kind][f.ImportEntries[i]]);
            }
            foreach (var info in f.Regs) WriteInfo(w, info);
            foreach (var info in f.Rets) WriteInfo(w, info);
            VBytes.U16(w, f.Caps.Count);
            foreach (var info in f.Caps) WriteInfo(w, info);
            VBytes.I32(w, f.CodeLo.Count);
            for (int i = 0; i < f.CodeLo.Count; i++)
            {
                VBytes.I32(w, f.CodeLo[i]);
                VBytes.I32(w, f.CodeHi[i]);
            }
            VBytes.I32(w, f.Lines.Count);
            foreach (var l in f.Lines)
            {
                VBytes.I32(w, l.Pc);
                VBytes.I32(w, l.Line);
            }
        }
        VBytes.I32(w, Entry);
        // Per-function file paths and --trace tables, each entry with its identity (read_debug in tcsvm_load.c)
        VBytes.I32(w, Functions.Count);
        foreach (var f in Functions) VBytes.I32(w, Str(f.Path));
        VBytes.I32(w, _traceLines.Count);
        for (int i = 0; i < _traceLines.Count; i++)
        {
            VBytes.I32(w, Str(_traceLineFiles[i]));
            VBytes.I32(w, _traceLines[i]);
            WriteKey(w, keys[VImport.TraceLine][i]);
        }
        VBytes.I32(w, _traceValues.Count);
        for (int i = 0; i < _traceValues.Count; i++)
        {
            var site = _traceValues[i];
            VBytes.I32(w, Str(site.File));
            VBytes.I32(w, site.Line);
            VBytes.I32(w, site.Col);
            VBytes.I32(w, Str(site.Label));
            VBytes.U8(w, traceInfos[i].Kind);
            VBytes.U16(w, traceInfos[i].Type);
            VBytes.U16(w, site.Leaves);
            WriteKey(w, keys[VImport.TraceValue][i]);
        }
        VBytes.I32(w, _tracedClasses.Count);
        foreach (var name in _tracedClasses) VBytes.I32(w, Str(name));
        return w;
    }

    // The identity of an entry of a table, which the imports of the functions name: the hash of the text of its identity (a function's name, a type's
    // VType.Ident, a static's name, a field's type and name, a constant's text, a selector's name and function type, a host function's name)
    private static Hash128 Key(string text)
    {
        var h = new Hasher(KeyFormat);
        h.Bytes(new Utf8Bytes(text));
        return h.Finish();
    }

    // An identity as the module has it: the first 64 bits of the hash
    private static void WriteKey(List<int> w, Hash128 key)
    {
        VBytes.I32(w, key.A);
        VBytes.I32(w, key.B);
    }

    // ---- Type descriptors (docs/tcs/object-model.md §4) ----

    private TypeTableInfo FieldInfo(VType t)
    {
        if (t.Tag == VT.Prim) return new TypeTableInfo((int)t.PKind, NoType);
        if (t.IsAggregate) return new TypeTableInfo(TypeTable.KindStruct, TypeIndex(t));
        return new TypeTableInfo(TypeTable.KindRef, TypeIndex(t));
    }

    /// <summary>A field of a value type (name and type). The leaves (Leaves) are this sequence expanded depth-first.</summary>
    private List<NamedType> AggregateFields(VType t)
    {
        var r = new List<NamedType>();
        if (t.Tag == VT.Struct)
        {
            foreach (var f in Structs[t.Name].Fields)
            {
                if (!f.IsStatic) r.Add(new NamedType(Labels.Name(f.Id), Map(f.Type)));
            }
        }
        else if (t.Tag == VT.Nullable)
        {
            r.Add(new NamedType("HasValue", VType.Bool));
            r.Add(new NamedType("Value", t.Inner!));
        }
        else if (t.Tag == VT.Kvp)
        {
            r.Add(new NamedType("Key", t.Key!));
            r.Add(new NamedType("Value", t.Value!));
        }
        else if (t.Tag == VT.Utf8)
        {
            r.Add(new NamedType("S", VType.String));
            r.Add(new NamedType("O", VType.Int));
            r.Add(new NamedType("Length", VType.Int));
        }
        else Fail.Internal("fields of " + t.Display());
        return r;
    }

    private List<TypeTableField> Fields(List<NamedType> fields)
    {
        var r = new List<TypeTableField>();
        foreach (var f in fields) r.Add(new TypeTableField(f.Name, FieldInfo(f.Type)));
        return r;
    }

    private TypeTableEntry TypeEntry(VType t)
    {
        string name = t.Display();
        switch (t.Tag)
        {
            case VT.Class:
                {
                    var info = Classes[t.Name];
                    var e = TypeTable.ClassEntry(info, Labels, Fail);
                    var fields = new List<NamedType>();
                    foreach (var f in info.Fields)
                    {
                        if (!f.IsStatic) fields.Add(new NamedType(Labels.Name(f.Id), Map(f.Type)));
                    }
                    e.Fields = Fields(fields);
                    foreach (var i in Interfaces(t.Name)) e.Interfaces.Add(TypeIndex(VType.OfIface(i)));
                    foreach (var i in HostInterfaces(t.Name)) e.Interfaces.Add(TypeIndex(i));
                    List<TypeTableItable>? table;
                    if (_itables.TryGetValue(t.Name, out table))
                    {
                        // In selector index order (equal indexes in insertion order; C# OrderBy is stable)
                        var sorted = new List<TypeTableItable>();
                        foreach (var x in table) sorted.Add(x);
                        for (int a = 1; a < sorted.Count; a++)
                        {
                            var cur = sorted[a];
                            int b = a - 1;
                            while (b >= 0 && sorted[b].Selector > cur.Selector)
                            {
                                sorted[b + 1] = sorted[b];
                                b--;
                            }
                            sorted[b + 1] = cur;
                        }
                        e.Itable = sorted;
                    }
                    return e;
                }
            case VT.Cell:
                {
                    var e = new TypeTableEntry(TypeTable.Class, name);
                    var fields = new List<NamedType>();
                    fields.Add(new NamedType("value", t.Inner!));
                    e.Fields = Fields(fields);
                    return e;
                }
            case VT.Random:
                {
                    // 8 ints = 64-bit state × 4 (read and written by runtime random.*). A leading pad places the state
                    // from byte 8 of the payload (after the 4-byte type_id; aligns 64-bit reads and writes)
                    var e = new TypeTableEntry(TypeTable.Class, name);
                    var fields = new List<NamedType>();
                    for (int i = 0; i < 9; i++) fields.Add(new NamedType(i == 0 ? "pad" : "s" + (i - 1), VType.Int));
                    e.Fields = Fields(fields);
                    return e;
                }
            case VT.Array:
                {
                    var e = new TypeTableEntry(TypeTable.Array, name);
                    e.Element = FieldInfo(t.Elem!);
                    return e;
                }
            case VT.List:
                {
                    var e = new TypeTableEntry(TypeTable.List, name);
                    e.Element = FieldInfo(t.Elem!);
                    return e;
                }
            case VT.Queue:
                {
                    var e = new TypeTableEntry(TypeTable.Queue, name);
                    e.Element = FieldInfo(t.Elem!);
                    return e;
                }
            case VT.Set:
                {
                    // The element of a HashSet is its key (runtime/containers)
                    var e = new TypeTableEntry(TypeTable.Set, name);
                    e.Key = FieldInfo(t.Elem!);
                    return e;
                }
            case VT.Dict:
                {
                    var e = new TypeTableEntry(TypeTable.Dict, name);
                    e.Key = FieldInfo(t.Key!);
                    e.Element = FieldInfo(t.Value!);
                    return e;
                }
            case VT.Func:
                {
                    var e = new TypeTableEntry(TypeTable.Func, name);
                    foreach (var p in t.Params)
                    {
                        foreach (var l in Leaves(p)) e.Params.Add(FieldInfo(l.Type));
                    }
                    if (t.Ret!.Tag != VT.Void)
                    {
                        foreach (var l in Leaves(t.Ret)) e.Rets.Add(FieldInfo(l.Type));
                    }
                    return e;
                }
            case VT.String:
                return new TypeTableEntry(TypeTable.String, name);
            case VT.Iface:
                return new TypeTableEntry(TypeTable.Iface, name);
            case VT.Object:
            case VT.HostIface:
                return new TypeTableEntry(TypeTable.Object, name);
            case VT.Enum:
                return TypeTable.EnumEntry(_enums[t.Name], Labels);
            case VT.Box:
                {
                    var e = new TypeTableEntry(TypeTable.Box, name);
                    e.Element = new TypeTableInfo((int)t.PKind, NoType);
                    return e;
                }
        }
        if (t.IsAggregate)
        {
            // A struct of the program has its entry from the export. The other values of several parts (a tuple, T?, KeyValuePair) have only a name and fields
            var e = t.Tag == VT.Struct ? TypeTable.StructEntry(Structs[t.Name], Labels, Fail) : new TypeTableEntry(TypeTable.Struct, name);
            e.Fields = Fields(AggregateFields(t));
            return e;
        }
        Fail.Internal("no type entry for " + t.Display());
        return new TypeTableEntry(TypeTable.Object, name);
    }

    private static void WriteInfo(List<int> w, RegInfo info)
    {
        VBytes.U8(w, (int)info.Kind);
        VBytes.U16(w, info.Type);
    }
}

/// <summary>An entry of the functions CALLR calls: the runtime operation numbered Op, or the host function named Name.</summary>
public sealed record RuntimeCall(bool Host, int Op, string Name);
