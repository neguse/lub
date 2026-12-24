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

// A declared type, by the number that its whole name has got when it first came up. It says nothing about whether the type is there now. How many
// T's it has belongs to its name, so what was made of a Box fits no Box<T>.
record struct TypeNumber(int Number);
record struct TypeName(string Name, string Whole);
record struct NameKey(string Space, string Name, int Variables);
// How many types stand in the name of a type, itself too, and how deep in each other. Count goes no further than to one too many.
record struct NameSize(int Count, int Depth);

// All types that have come up while the program is being edited. Two types are the same exactly when they have the same number, and a number
// always means the same type, so what was made of a piece of source fits for as long as that piece says the same.
class TypeTable
{
    // Types share what stands in them, but a name has all of it written out. A few declarations that each put a type into the next one twice would fill the
    // memory with names. So there may be this many types in a name, and they stand as deep in each other as in a file.
    public const int MostInName = 4096;
    public const int DeepestInName = 200;

    List<Structure> structures = [];
    List<List<int>> variables = []; // see VariablesIn
    List<NameSize> sizes = [];
    Dictionary<TypeKey, TypeId> numbers = [];
    // Lists of types as numbers, so that a key needs no list in it.
    Dictionary<RowKey, int> rows = [];
    // Declared types, by their TypeNumber, and their numbers.
    List<TypeName> names = [];
    Dictionary<NameKey, TypeNumber> declared = [];
    public required LibraryTypes Library;

    // Behind the types of Plain, which have the numbers of Il.Types.
    public static readonly TypeId Unknown = new TypeId(8);

    public static TypeTable Make()
    {
        var none = new TypeNumber(-1);
        var table = new TypeTable { Library = new LibraryTypes(none, none, none, none, none) };
        foreach (var plain in Enum.GetValues<Plain>()) _ = table.Add(plain);
        _ = table.Add(new Missing());
        table.Library = new LibraryTypes(
            table.Named(Known.Library, "List", 1), table.Named(Known.Library, "Dictionary", 2), table.Named(Known.Library, "HashSet", 1),
            table.Named(Known.Library, "Queue", 1), table.Named(Known.Library, "Grid", 1));
        return table;
    }

    // ---- Declared types

    public TypeNumber Named(string space, string name, int variables)
    {
        var key = new NameKey(space, name, variables);
        if (declared.GetOrNull(key) is { } known) return known;
        var number = new TypeNumber(names.Count);
        declared[key] = number;
        names.Add(new TypeName(name, space == "" ? name : $"{space}.{name}"));
        return number;
    }

    public string NameOf(TypeNumber type) => names[type.Number].Name;
    public string WholeNameOf(TypeNumber type) => names[type.Number].Whole;

    // ---- Types

    public Structure Of(TypeId type) => structures[type.Number];

    // The T's that stand in it, each once, by their Index.
    public List<int> VariablesIn(TypeId type) => variables[type.Number];
    public bool IsOpen(TypeId type) => VariablesIn(type).Count > 0;

    // Whether its name is too long for a type, which TypeChecks says where one is used. Whoever goes through all that stands in a type asks this first.
    public bool IsTooLong(TypeId type) => sizes[type.Number].Count > MostInName || sizes[type.Number].Depth > DeepestInName;
    public string WhyTooLong(TypeId type) => $"no {Show(type)}: it would have more than {MostInName} types in its name, or types more than {DeepestInName} deep in each other";

    // How many there are. Their numbers are those below it.
    public int Count() => structures.Count;

    // ---- Making types

    public TypeId MakeDeclared(TypeNumber type, List<TypeId> arguments) =>
        arguments.Any(argument => IsUnknown(argument))
            ? Unknown
            : Find(new TypeKey(Kind.Declared, type.Number, Row(arguments)), new Declared(type, arguments));

    public TypeId MakeList(TypeId item) => MakeDeclared(Library.List, [item]);

    public TypeId MakeMaybe(TypeId of) => IsUnknown(of) ? Unknown : Find(new TypeKey(Kind.Maybe, of.Number, 0), new Maybe(of));

    public TypeId MakeTuple(List<TypeId> types, List<string> names)
    {
        if (types.Any(type => IsUnknown(type))) return Unknown;
        var row = 0;
        for (var i = 0; i < types.Count; i++) row = Longer(new RowKey(row, types[i].Number, names[i]));
        return Find(new TypeKey(Kind.Tuple, row, 0), new Tuple(types, names));
    }

    public TypeId MakeCallable(List<TypeId> parameters, TypeId result) =>
        IsUnknown(result) || parameters.Any(type => IsUnknown(type))
            ? Unknown
            : Find(new TypeKey(Kind.Callable, result.Number, Row(parameters)), new Callable(parameters, result));

    public TypeId MakeVariable(int index, string name, Constraint constraint)
    {
        var constrained = constraint switch { Constraint.None => 0, Constraint.Class => 1, Constraint.Struct => 2 };
        return Find(new TypeKey(Kind.Variable, index, Longer(new RowKey(0, constrained, name))), new Variable(index, name, constraint));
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
        if (rows.GetOrNull(key) is { } known) return known;
        var row = rows.Count + 1;
        rows[key] = row;
        return row;
    }

    TypeId Find(TypeKey key, Structure structure)
    {
        if (numbers.GetOrNull(key) is { } known) return known;
        var type = Add(structure);
        numbers[key] = type;
        return type;
    }

    TypeId Add(Structure structure)
    {
        List<int> open = structure is Variable own ? [own.Index] : [];
        var count = 0;
        var depth = 0;
        foreach (var part in NamedIn(structure))
        {
            open = open.Count == 0 ? VariablesIn(part) : [.. open, .. VariablesIn(part).Where(variable => !open.Contains(variable))];
            count = Math.Min(count + sizes[part.Number].Count, MostInName);
            depth = Math.Max(depth, sizes[part.Number].Depth);
        }
        structures.Add(structure);
        variables.Add(open);
        // A ? is no type of its own.
        sizes.Add(structure is Maybe x ? sizes[x.Of.Number] : new NameSize(count + 1, depth + 1));
        return new TypeId(structures.Count - 1);
    }

    // The types that stand in the name of one.
    public static List<TypeId> NamedIn(Structure structure) => structure switch
    {
        Declared x => x.Arguments,
        Maybe x => [x.Of],
        Tuple x => x.Types,
        Callable x => [.. x.Parameters, x.Result],
        Plain or Variable or Missing => [],
    };

    // The type with these types in the place of its T's. One with a name that is too long only gets a longer one.
    public TypeId Fill(TypeId type, List<TypeId> variables) => !IsOpen(type) || IsTooLong(type) ? type : Of(type) switch
    {
        Declared x => MakeDeclared(x.Type, FillAll(x.Arguments, variables)),
        Maybe x => MakeMaybe(Fill(x.Of, variables)),
        Tuple x => MakeTuple(FillAll(x.Types, variables), x.Names),
        Callable x => MakeCallable(FillAll(x.Parameters, variables), Fill(x.Result, variables)),
        Variable x => variables[x.Index],
        Plain or Missing => type,
    };

    public List<TypeId> FillAll(List<TypeId> types, List<TypeId> variables) => types.Select(type => Fill(type, variables));

    // ---- Asking

    // T for a T?
    public TypeId? InMaybe(TypeId type) => Of(type) is Maybe maybe ? maybe.Of : null;
    // T for a List<T>
    public TypeId? InList(TypeId type) => Of(type) is Declared x && x.Type == Library.List ? x.Arguments[0] : null;

    // As it stands in an error, see Words.Finished.
    public string Show(TypeId type) => Name(type, Naming.InError);
    public string A(TypeId type) => Words.A(Show(type));
    // With the namespaces: the name by which a program goes on after a reload.
    public string Whole(TypeId type) => Name(type, Naming.Whole);
    public string Short(TypeId type) => Name(type, Naming.Short);

    string Name(TypeId type, Naming naming) => IsTooLong(type) ? CutName(type, naming) : Of(type) switch
    {
        Plain x => PlainName(x),
        Declared x => $"{DeclaredName(x.Type, naming)}{InBrackets(x.Arguments, naming)}",
        Maybe x => $"{Name(x.Of, naming)}?",
        Tuple x => TupleName(x, naming),
        Callable x => $"Func{InBrackets([.. x.Parameters, x.Result], naming)}",
        Variable x => x.Name,
        Missing => "?",
    };

    string CutName(TypeId type, Naming naming) => Of(type) switch
    {
        Declared x => x.Arguments.Count == 0 ? DeclaredName(x.Type, naming) : $"{DeclaredName(x.Type, naming)}<...>",
        Maybe x => $"{CutName(x.Of, naming)}?",
        Tuple => "(...)",
        Callable => "Func<...>",
        Plain or Variable or Missing => Name(type, naming),
    };

    string DeclaredName(TypeNumber type, Naming naming) => naming switch
    {
        Naming.Short => NameOf(type),
        Naming.Whole => WholeNameOf(type),
        Naming.InError => Words.Name(type),
    };

    public string InBrackets(List<TypeId> types, Naming naming) => types.Count == 0 ? "" : $"<{types.Select(type => Name(type, naming)).Join(", ")}>";

    string TupleName(Tuple tuple, Naming naming)
    {
        List<string> parts = [];
        for (var i = 0; i < tuple.Types.Count; i++)
        {
            var type = Name(tuple.Types[i], naming);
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

enum Naming { Short, Whole, InError }

enum Kind { Declared, Maybe, Tuple, Callable, Variable }
record struct TypeKey(Kind Kind, int First, int Second);
record struct RowKey(int Before, int Item, string Name);
// The types of the library that the language treats in a way of its own.
record struct LibraryTypes(TypeNumber List, TypeNumber Dictionary, TypeNumber HashSet, TypeNumber Queue, TypeNumber Grid);
