using Il;
using Shapes;

namespace WriteC;

// What each type is in C (the table in tcs.h), and the same once more as data for the runtime.
class CTypes
{
    public required List<TypeInfo> Infos;
    // For each type whether a value of it can hold a pointer; empty until somebody asks.
    Dictionary<TypeId, bool> withPointers = [];
    // For each struct the bytes that it takes; empty until somebody asks.
    Dictionary<TypeId, int> sizes = [];

    public TypeInfo InfoOf(TypeId type) => Infos[type.Number];
    public Shape ShapeOf(TypeId type) => InfoOf(type).Shape;
    public bool IsNone(TypeId type) => type == Types.None;
    public bool IsBool(TypeId type) => type == Types.Bool;
    public bool IsString(TypeId type) => type == Types.String;

    public string Name(TypeId type) => ShapeOf(type) switch
    {
        Plain x => PlainName(x),
        EnumShape => "int32_t",
        ValueShape or UnionShape => $"T{type.Number}",
        MaybeShape x => IsPointer(x.Of) ? Name(x.Of) : $"T{type.Number}",
        ClassShape => $"T{type.Number} *",
        InterfaceShape => "void *",
        ListShape => "TcsList *",
        FuncShape => "TcsFunc *",
    };

    static string PlainName(Plain plain) => plain switch
    {
        Plain.None => "void",
        Plain.Bool => "bool",
        Plain.Byte => "uint8_t",
        Plain.Int => "int32_t",
        Plain.Long => "int64_t",
        Plain.Float => "float",
        Plain.Double => "double",
        Plain.String => "TcsString *",
    };

    public bool IsPointer(TypeId type) => ShapeOf(type) switch
    {
        Plain x => x == Plain.String,
        MaybeShape x => IsPointer(x.Of),
        ClassShape or InterfaceShape or ListShape or FuncShape => true,
        EnumShape or ValueShape or UnionShape => false,
    };

    // In C, a struct: it has a name of its own there, and a function of the runtime hands it back through a pointer.
    public bool IsStruct(TypeId type) => ShapeOf(type) switch
    {
        ValueShape or UnionShape => true,
        MaybeShape x => !IsPointer(x.Of),
        _ => false,
    };

    // A struct that takes more than two registers of a machine. Functions hand it to each other by its place.
    public bool IsLarge(TypeId type) => IsStruct(type) && SizeOf(type) > 16;

    // About as many bytes as it takes where a pointer has 8.
    int SizeOf(TypeId type)
    {
        if (sizes.GetOrNull(type) is { } known) return known;
        var size = ShapeOf(type) switch
        {
            Plain x => x switch
            {
                Plain.None => 0,
                Plain.Bool or Plain.Byte => 1,
                Plain.Int or Plain.Float => 4,
                Plain.Long or Plain.Double or Plain.String => 8,
            },
            EnumShape => 4,
            ClassShape or InterfaceShape or ListShape or FuncShape => 8,
            MaybeShape x => IsPointer(x.Of) ? 8 : SizeOf(x.Of) + 4,
            ValueShape x => x.Parts.Sum(part => SizeOf(part.Type)),
            UnionShape x => 8 + (x.Cases.Select(one => one.IsBoxed ? 8 : SizeOf(one.Type)).MaxByOrNull(bytes => bytes) ?? 0),
        };
        sizes[type] = size;
        return size;
    }

    // As a parameter, and as what stands in front of the name of a function.
    public string Handed(TypeId type) => IsLarge(type) ? $"const {Name(type)} *" : $"{Name(type)} ";
    public string Result(TypeId type) => IsLarge(type) ? "void" : Name(type);

    // Whether the collector finds something behind a value of the type.
    public bool HasPointers(TypeId type)
    {
        if (withPointers.GetOrNull(type) is { } known) return known;
        // A type that holds itself does so through a pointer, which is found on the way.
        withPointers[type] = false;
        var has = ShapeOf(type) switch
        {
            Plain x => x == Plain.String,
            EnumShape or FuncShape => false,
            ClassShape or InterfaceShape or ListShape => true,
            MaybeShape x => HasPointers(x.Of),
            ValueShape x => x.Parts.Any(part => HasPointers(part.Type)),
            UnionShape x => x.Cases.Any(one => one.IsBoxed || HasPointers(one.Type)),
        };
        withPointers[type] = has;
        return has;
    }

    // ---- The types themselves

    // All structs, each behind the ones that it holds by value.
    public List<string> Structs()
    {
        List<string> lines = [];
        for (var i = 0; i < Infos.Count; i++)
            if (IsStruct(new TypeId(i)) || Infos[i].Shape is ClassShape) lines.Add($"typedef struct T{i} T{i}; // {Infos[i].Name}");
        HashSet<TypeId> written = [];
        for (var i = 0; i < Infos.Count; i++) AddStruct(new TypeId(i), written, lines);
        for (var i = 0; i < Infos.Count; i++)
            if (Infos[i].Shape is ClassShape x) lines.Add($"struct T{i} {{ {Members(x.Fields.Select(field => field.Type), "f")} }};");
        return lines;
    }

    void AddStruct(TypeId type, HashSet<TypeId> written, List<string> lines)
    {
        if (!IsStruct(type) || written.Contains(type)) return;
        written.Add(type);
        switch (ShapeOf(type))
        {
            case ValueShape x:
                foreach (var part in x.Parts) AddStruct(part.Type, written, lines);
                lines.Add($"struct T{type.Number} {{ {Members(x.Parts.Select(part => part.Type), "p")} }};");
                break;
            case MaybeShape x:
                AddStruct(x.Of, written, lines);
                lines.Add($"struct T{type.Number} {{ int32_t has; {Name(x.Of)} value; }};");
                break;
            case UnionShape x:
                List<string> cases = [];
                foreach (var one in x.Cases)
                {
                    if (!one.IsBoxed) AddStruct(one.Type, written, lines);
                    cases.Add($"{Name(one.Type)} {(one.IsBoxed ? "*" : "")}c{cases.Count};");
                }
                lines.Add($"struct T{type.Number} {{ int32_t which; union {{ {cases.Join(" ")} }} of; }};");
                break;
            default: break;
        }
    }

    // A struct in C has at least one member.
    public string Members(List<TypeId> types, string letter)
    {
        List<string> members = [];
        foreach (var type in types) members.Add($"{Name(type)} {letter}{members.Count};");
        return members.Count == 0 ? "char unused;" : members.Join(" ");
    }

    // ---- The types as data

    public List<string> Tables()
    {
        List<string> lines = [];
        for (var i = 0; i < Infos.Count; i++)
        {
            var members = MembersOf(new TypeId(i));
            if (members.Count > 0) lines.Add($"static const TcsMember m{i}[] = {{\n{members.Join(",\n")}}};");
        }
        List<string> all = [];
        for (var i = 0; i < Infos.Count; i++) all.Add(Table(new TypeId(i)));
        lines.Add($"static const TcsType types[{Infos.Count}] = {{\n{all.Join(",\n")}}};");
        return lines;
    }

    string Table(TypeId type)
    {
        var inC = IsNone(type) ? "char" : Name(type);
        var ownSize = ShapeOf(type) is ClassShape ? $"sizeof(T{type.Number})" : "0";
        var of = ShapeOf(type) switch
        {
            ListShape x => $"&types[{x.Item.Number}]",
            MaybeShape x => $"&types[{x.Of.Number}]",
            _ => "NULL",
        };
        var count = MembersOf(type).Count;
        var members = count == 0 ? "NULL" : $"m{type.Number}";
        return $"  {{{CText.Quoted(InfoOf(type).Name)}, {Kind(type)}, sizeof({inC}), _Alignof({inC}), {ownSize}, {(HasPointers(type) ? "true" : "false")}, {of}, {members}, {count}}}";
    }

    string Kind(TypeId type) => ShapeOf(type) switch
    {
        Plain x => x switch
        {
            Plain.None => "TCS_NONE",
            Plain.Bool => "TCS_BOOL",
            Plain.Byte => "TCS_BYTE",
            Plain.Int => "TCS_INT",
            Plain.Long => "TCS_LONG",
            Plain.Float => "TCS_FLOAT",
            Plain.Double => "TCS_DOUBLE",
            Plain.String => "TCS_STRING",
        },
        EnumShape => "TCS_ENUM",
        ValueShape => "TCS_VALUE",
        MaybeShape => "TCS_MAYBE",
        UnionShape => "TCS_UNION",
        ClassShape => "TCS_CLASS",
        InterfaceShape => "TCS_INTERFACE",
        ListShape => "TCS_LIST",
        FuncShape => "TCS_FUNC",
    };

    List<string> MembersOf(TypeId type)
    {
        List<string> members = [];
        switch (ShapeOf(type))
        {
            case EnumShape x:
                foreach (var name in x.Names) members.Add($"  {{{CText.Quoted(name.Name)}, NULL, 0, {name.Number}, false}}");
                break;
            case ValueShape x:
                foreach (var part in x.Parts) members.Add(Member(part.Name, part.Type, $"offsetof(T{type.Number}, p{members.Count})", false));
                break;
            case MaybeShape x:
                members.Add(Member("", x.Of, IsPointer(x.Of) ? "0" : $"offsetof(T{type.Number}, value)", false));
                break;
            case UnionShape x:
                foreach (var one in x.Cases) members.Add(Member(InfoOf(one.Type).Name, one.Type, $"offsetof(T{type.Number}, of)", one.IsBoxed));
                break;
            case ClassShape x:
                foreach (var field in x.Fields) members.Add(Member(field.Name, field.Type, $"offsetof(T{type.Number}, f{members.Count})", false));
                break;
            case InterfaceShape:
                for (var i = 0; i < Infos.Count; i++)
                    if (Infos[i].Shape is ClassShape x && x.Implements.Any(one => one.Interface == type)) members.Add(Member(Infos[i].Name, new TypeId(i), "0", false));
                break;
            default: break;
        }
        return members;
    }

    static string Member(string name, TypeId type, string offset, bool isBoxed) =>
        $"  {{{CText.Quoted(name)}, &types[{type.Number}], {offset}, 0, {(isBoxed ? "true" : "false")}}}";
}
