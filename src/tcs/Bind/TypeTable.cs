using Shapes;
using Syntax;

namespace Bind;

// What a type is made of. Unlike a Shape it can still name the T's of a declaration, and it knows the declaration it comes from.
union Structure(Plain, Declared, Maybe, Tuple, Callable, Variable, Missing);
record struct Declared(TypeNumber Type, List<TypeId> Arguments); // Enemy, List<Cell>
record struct Maybe(TypeId Of); // Cell?
record struct Tuple(List<TypeId> Types, List<string> Names); // (int Low, int High); the names are "" when the type comes from (a, b)
record struct Callable(List<TypeId> Parameters, TypeId Result); // Func<Cell, bool>
record struct Variable(int Index, string Name, Constraint Constraint); // a T: those of the type come first, then those of the method
record struct Missing(); // what was wrong before. Nothing more is said about it

// The types that the declarations speak of, or that one body speaks of: the table of a body stands on that of the declarations and adds its own
// types behind it. Two types are the same exactly when they have the same number in one table.
class TypeTable
{
    public required Names Names;
    public required TypeTable? Base;
    public required int BaseCount;
    public required int BaseRows;
    List<Structure> structures = [];
    List<bool> opens = [];
    Dictionary<TypeKey, TypeId> numbers = [];
    // Lists of types as numbers, so that a key needs no list in it.
    Dictionary<RowKey, int> rows = [];

    // Behind the types of Plain, which have the numbers of Il.Types.
    public static readonly TypeId Unknown = new TypeId(8);

    public static TypeTable Make(Names names)
    {
        var table = new TypeTable { Names = names, Base = null, BaseCount = 0, BaseRows = 0 };
        foreach (var plain in Enum.GetValues<Plain>()) _ = table.Add(plain, false);
        _ = table.Add(new Missing(), false);
        return table;
    }

    public static TypeTable Over(TypeTable of) =>
        new TypeTable { Names = of.Names, Base = of, BaseCount = of.Count(), BaseRows = of.BaseRows + of.rows.Count };

    public int Count() => BaseCount + structures.Count;

    public Structure Of(TypeId type) =>
        Base is { } below && type.Number < BaseCount ? below.Of(type) : structures[type.Number - BaseCount];

    // Whether a T stands in it.
    public bool IsOpen(TypeId type) => Base is { } below && type.Number < BaseCount ? below.IsOpen(type) : opens[type.Number - BaseCount];

    // ---- Making types

    public TypeId MakeDeclared(TypeNumber type, List<TypeId> arguments) =>
        arguments.Any(argument => IsUnknown(argument))
            ? Unknown
            : Find(new TypeKey(Kind.Declared, type.Number, Row(arguments)), new Declared(type, arguments), arguments.Any(argument => IsOpen(argument)));

    public TypeId MakeList(TypeId item) => Names.Library.List is { } list ? MakeDeclared(list, [item]) : throw new Exception("the library has no List");

    public TypeId MakeMaybe(TypeId of) => IsUnknown(of) ? Unknown : Find(new TypeKey(Kind.Maybe, of.Number, 0), new Maybe(of), IsOpen(of));

    public TypeId MakeTuple(List<TypeId> types, List<string> names)
    {
        if (types.Any(type => IsUnknown(type))) return Unknown;
        var row = 0;
        for (var i = 0; i < types.Count; i++) row = Longer(new RowKey(row, types[i].Number, names[i]));
        return Find(new TypeKey(Kind.Tuple, row, 0), new Tuple(types, names), types.Any(type => IsOpen(type)));
    }

    public TypeId MakeCallable(List<TypeId> parameters, TypeId result) =>
        IsUnknown(result) || parameters.Any(type => IsUnknown(type))
            ? Unknown
            : Find(new TypeKey(Kind.Callable, result.Number, Row(parameters)), new Callable(parameters, result), IsOpen(result) || parameters.Any(type => IsOpen(type)));

    public TypeId MakeVariable(int index, string name, Constraint constraint)
    {
        var constrained = constraint switch { Constraint.None => 0, Constraint.Class => 1, Constraint.Struct => 2 };
        return Find(new TypeKey(Kind.Variable, index, Longer(new RowKey(0, constrained, name))), new Variable(index, name, constraint), true);
    }

    static bool IsUnknown(TypeId type) => type == Unknown;

    // A list of types as one number.
    public int Row(List<TypeId> types)
    {
        var row = 0;
        foreach (var type in types) row = Longer(new RowKey(row, type.Number, ""));
        return row;
    }

    int Longer(RowKey key)
    {
        if (Base is { } below && below.rows.GetOrNull(key) is { } known) return known;
        if (rows.GetOrNull(key) is { } own) return own;
        var row = BaseRows + rows.Count + 1;
        rows[key] = row;
        return row;
    }

    TypeId Find(TypeKey key, Structure structure, bool isOpen)
    {
        if (Base is { } below && below.numbers.GetOrNull(key) is { } known) return known;
        if (numbers.GetOrNull(key) is { } own) return own;
        var type = Add(structure, isOpen);
        numbers[key] = type;
        return type;
    }

    TypeId Add(Structure structure, bool isOpen)
    {
        structures.Add(structure);
        opens.Add(isOpen);
        return new TypeId(BaseCount + structures.Count - 1);
    }

    // The type with these types in the place of its T's.
    public TypeId Fill(TypeId type, List<TypeId> variables) => IsOpen(type) ? Rebuild(this, type, variables) : type;

    // The type of another table in this one, with these types of this table in the place of its T's.
    public TypeId Rebuild(TypeTable from, TypeId type, List<TypeId> variables) => from.Of(type) switch
    {
        Plain => type,
        Missing => type,
        Declared x => MakeDeclared(x.Type, RebuildAll(from, x.Arguments, variables)),
        Maybe x => MakeMaybe(Rebuild(from, x.Of, variables)),
        Tuple x => MakeTuple(RebuildAll(from, x.Types, variables), x.Names),
        Callable x => MakeCallable(RebuildAll(from, x.Parameters, variables), Rebuild(from, x.Result, variables)),
        Variable x => variables[x.Index],
    };

    public List<TypeId> RebuildAll(TypeTable from, List<TypeId> types, List<TypeId> variables) => types.Select(type => Rebuild(from, type, variables));
    public List<TypeId> FillAll(List<TypeId> types, List<TypeId> variables) => types.Select(type => Fill(type, variables));

    // ---- Asking

    // T for a T?
    public TypeId? InMaybe(TypeId type) => Of(type) is Maybe maybe ? maybe.Of : null;
    // T for a List<T>
    public TypeId? InList(TypeId type) => Of(type) is Declared x && x.Type == Names.Library.List ? x.Arguments[0] : null;

    // The type as C# tells it from the others: without the ? of an object and without the names in a tuple.
    public TypeId Bare(TypeId type) => Of(type) switch
    {
        Maybe x => IsObject(x.Of) ? Bare(x.Of) : MakeMaybe(Bare(x.Of)),
        Tuple x => MakeTuple(BareAll(x.Types), x.Names.Select(name => "")),
        Declared x => x.Arguments.Count == 0 ? type : MakeDeclared(x.Type, BareAll(x.Arguments)),
        Callable x => MakeCallable(BareAll(x.Parameters), Bare(x.Result)),
        Plain or Variable or Missing => type,
    };

    List<TypeId> BareAll(List<TypeId> types) => types.Select(type => Bare(type));

    // What is an object in .NET, where null is one more value of the type itself.
    bool IsObject(TypeId type) => Of(type) switch
    {
        Plain x => x == Plain.String,
        Declared x => Names.Types[x.Type.Number].Declaration is ClassDeclaration or InterfaceDeclaration,
        Callable => true,
        Variable x => x.Constraint == Constraint.Class,
        Maybe or Tuple or Missing => false,
    };

    public string Show(TypeId type) => Name(type, false);
    public string A(TypeId type) => Words.A(Show(type));
    // With the namespaces: the name by which a program goes on after a reload.
    public string Whole(TypeId type) => Name(type, true);

    string Name(TypeId type, bool isWhole) => Of(type) switch
    {
        Plain x => PlainName(x),
        Declared x => $"{DeclaredName(x.Type, isWhole)}{InBrackets(x.Arguments, isWhole)}",
        Maybe x => $"{Name(x.Of, isWhole)}?",
        Tuple x => TupleName(x, isWhole),
        Callable x => $"Func{InBrackets([.. x.Parameters, x.Result], isWhole)}",
        Variable x => x.Name,
        Missing => "?",
    };

    string DeclaredName(TypeNumber type, bool isWhole) => isWhole ? Names.Types[type.Number].WholeName : Names.Types[type.Number].Name;

    public string InBrackets(List<TypeId> types, bool isWhole) => types.Count == 0 ? "" : $"<{types.Select(type => Name(type, isWhole)).Join(", ")}>";

    string TupleName(Tuple tuple, bool isWhole)
    {
        List<string> parts = [];
        for (var i = 0; i < tuple.Types.Count; i++)
        {
            var type = Name(tuple.Types[i], isWhole);
            parts.Add(tuple.Names[i] == "" ? type : $"{type} {tuple.Names[i]}");
        }
        return $"({parts.Join(", ")})";
    }

    static string PlainName(Plain plain) => plain switch
    {
        Plain.None => "void",
        Plain.Bool => "bool",
        Plain.Byte => "byte",
        Plain.Int => "int",
        Plain.Long => "long",
        Plain.Float => "float",
        Plain.Double => "double",
        Plain.String => "string",
    };
}

enum Kind { Declared, Maybe, Tuple, Callable, Variable }
record struct TypeKey(Kind Kind, int First, int Second);
record struct RowKey(int Before, int Item, string Name);
