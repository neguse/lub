namespace RandomTests;

enum Kind { Variable, Bool, Byte, Int, Long, Float, Double, String, Enum, Value, Union, Class, Interface, Maybe, List, Dictionary, HashSet, Queue, Grid, Tuple, Func }

// A type as a program writes it. Types makes each only once, so two types are the same when they are one object.
sealed class Type(Kind kind, string name, IReadOnlyList<Type> of, Declared? declared, IReadOnlyList<string> names)
{
    public Kind Kind => kind;
    public string Name => name;
    // What stands between < and >, what stands in front of a ?, the parts of a tuple.
    public IReadOnlyList<Type> Of => of;
    public Declared? Declared => declared;
    // Of the parts of a tuple.
    public IReadOnlyList<string> Names => names;

    public bool IsNumber => kind is >= Kind.Byte and <= Kind.Double;
    public bool IsWhole => kind is >= Kind.Byte and <= Kind.Long;
    public bool IsObject => kind is Kind.Class or Kind.Interface;
    public bool IsOpen { get; } = kind == Kind.Variable || of.Any(type => type.IsOpen);
    public override string ToString() => name;
}

// A part of a value or a field of a class. Without an initial value a field is required.
sealed record Part(string Name, Type Type, string? Initial = null, bool IsPublic = true);

// A type that the program declares. The types in it can have its variables in them.
sealed class Declared(Kind kind, string name, int order, IReadOnlyList<Type> variables, bool isStatic = false)
{
    // A static class: no type, only a place for methods and statics.
    public bool IsStatic => isStatic;
    public Kind Kind => kind;
    public string Name => name;
    // A value holds as itself only what was declared before, so that there is an end to making one.
    public int Order => order;
    public IReadOnlyList<Type> Variables => variables;
    public List<Part> Parts { get; } = [];
    public List<Type> Cases { get; } = [];
    public List<string> Names { get; } = [];
    public List<Type> Interfaces { get; } = [];
    public List<Method> Methods { get; } = [];
    // Consts and statics.
    public List<Static> Statics { get; } = [];
}

sealed record Static(string Name, Type Type, string Text, bool IsReadonly, bool IsPublic)
{
    public bool IsConst => IsReadonly && Type.Kind is >= Kind.Bool and <= Kind.Enum;
}

enum MethodKind { Static, Instance, Extension, Operator, Asked }

sealed class Method
{
    public required string Name;
    public required MethodKind Kind;
    public required Declared Owner;
    // Its own ones, without those of the type.
    public IReadOnlyList<Type> Variables = [];
    public List<Part> Parameters = [];
    public required Type? Result;
    // About how many statements a call runs. null until the body is written: before that nobody may call it.
    public double? Cost;
    // The first parameter says how deep it may still call itself.
    public bool IsRecursive;
    public bool IsPublic = true;
    // A static or a field of the owner that every call sets. Whoever reads the same one beside the call has to get the right one of two values.
    public Part? Sets;
    // The names of all statics and fields that its own statements set.
    public readonly HashSet<string> Assigned = [];
    public readonly HashSet<Method> Calls = [];
    public List<string> Lines = [];

    public bool HasThis => Kind is MethodKind.Instance or MethodKind.Asked;
    public IEnumerable<Type> AllVariables => Owner.Variables.Concat(Variables);
}

sealed class Types
{
    readonly Dictionary<string, Type> all = [];

    public Type Bool { get; }
    public Type Byte { get; }
    public Type Int { get; }
    public Type Long { get; }
    public Type Float { get; }
    public Type Double { get; }
    public Type String { get; }
    public IReadOnlyList<Type> Numbers { get; }

    public Types()
    {
        Bool = Make(Kind.Bool, "bool");
        Byte = Make(Kind.Byte, "byte");
        Int = Make(Kind.Int, "int");
        Long = Make(Kind.Long, "long");
        Float = Make(Kind.Float, "float");
        Double = Make(Kind.Double, "double");
        String = Make(Kind.String, "string");
        Numbers = [Byte, Int, Long, Float, Double];
    }

    Type Make(Kind kind, string name, IReadOnlyList<Type>? of = null, Declared? declared = null, IReadOnlyList<string>? names = null)
    {
        if (!all.TryGetValue(name, out var type)) all[name] = type = new Type(kind, name, of ?? [], declared, names ?? []);
        return type;
    }

    public Type Variable(string name) => Make(Kind.Variable, name);
    public Type Maybe(Type of) => Make(Kind.Maybe, $"{of}?", [of]);
    public Type List(Type of) => Make(Kind.List, $"List<{of}>", [of]);
    public Type Dictionary(Type key, Type value) => Make(Kind.Dictionary, $"Dictionary<{key}, {value}>", [key, value]);
    public Type HashSet(Type of) => Make(Kind.HashSet, $"HashSet<{of}>", [of]);
    public Type Queue(Type of) => Make(Kind.Queue, $"Queue<{of}>", [of]);
    public Type Grid(Type of) => Make(Kind.Grid, $"Grid<{of}>", [of]);
    public Type Func(IReadOnlyList<Type> of) => Make(Kind.Func, $"Func<{string.Join(", ", of)}>", of);
    public Type Tuple(IReadOnlyList<Type> of, IReadOnlyList<string> names) =>
        Make(Kind.Tuple, $"({string.Join(", ", of.Zip(names, (type, name) => $"{type} {name}"))})", of, null, names);
    public Type Of(Declared declared, IReadOnlyList<Type>? of = null)
    {
        of ??= declared.Variables;
        return Make(declared.Kind, of.Count == 0 ? declared.Name : $"{declared.Name}<{string.Join(", ", of)}>", of, declared);
    }

    // The type with these in the places of its variables.
    public Type With(Type type, IReadOnlyDictionary<Type, Type> meanings)
    {
        if (!type.IsOpen) return type;
        if (type.Kind == Kind.Variable) return meanings.GetValueOrDefault(type, type);
        IReadOnlyList<Type> of = [.. type.Of.Select(one => With(one, meanings))];
        return type.Kind switch
        {
            Kind.Maybe => Maybe(of[0]),
            Kind.List => List(of[0]),
            Kind.Dictionary => Dictionary(of[0], of[1]),
            Kind.HashSet => HashSet(of[0]),
            Kind.Queue => Queue(of[0]),
            Kind.Grid => Grid(of[0]),
            Kind.Func => Func(of),
            Kind.Tuple => Tuple(of, type.Names),
            _ => Of(type.Declared!, of),
        };
    }

    public static Dictionary<Type, Type> Meanings(IReadOnlyList<Type> variables, IReadOnlyList<Type> of) => variables.Zip(of).ToDictionary(pair => pair.First, pair => pair.Second);

    // Finds what the variables have to mean for `open` to be `wanted`.
    public static bool Fits(Type open, Type wanted, Dictionary<Type, Type> meanings, IReadOnlyCollection<Type> variables)
    {
        if (variables.Contains(open)) return wanted.Kind is not (Kind.Tuple or Kind.Func) && (meanings.TryAdd(open, wanted) || meanings[open] == wanted);
        if (open == wanted && !open.IsOpen) return true;
        if (!open.IsOpen || open.Kind != wanted.Kind || open.Declared != wanted.Declared || open.Of.Count != wanted.Of.Count) return false;
        for (var i = 0; i < open.Of.Count; i++)
            if (!Fits(open.Of[i], wanted.Of[i], meanings, variables)) return false;
        return open.Kind != Kind.Tuple || open.Names.SequenceEqual(wanted.Names);
    }

    public IReadOnlyList<Part> PartsOf(Type type)
    {
        if (type.Kind == Kind.Tuple) return [.. type.Of.Zip(type.Names, (part, name) => new Part(name, part))];
        if (type.Declared is not { } declared) return [];
        if (type.Of.Count == 0) return declared.Parts;
        var meanings = Meanings(declared.Variables, type.Of);
        return [.. declared.Parts.Select(part => part with { Type = With(part.Type, meanings) })];
    }

    public IReadOnlyList<Type> CasesOf(Type type)
    {
        var declared = type.Declared!;
        return type.Of.Count == 0 ? declared.Cases : [.. declared.Cases.Select(one => With(one, Meanings(declared.Variables, type.Of)))];
    }

    // ---- Chapter 14 of the language

    public bool IsKey(Type type) => HasAll(type, [], (one, inside) => one.Kind switch
    {
        Kind.Value => PartsOf(one).All(part => inside(part.Type)),
        Kind.Union => CasesOf(one).All(inside),
        Kind.Maybe => inside(one.Of[0]),
        Kind.Enum or Kind.Class or Kind.Interface => true,
        >= Kind.Bool and <= Kind.String => true,
        _ => false,
    });

    public bool HasEquals(Type type) => HasAll(type, [], (one, inside) => one.Kind switch
    {
        Kind.Value => PartsOf(one).All(part => inside(part.Type) || IsKey(part.Type)),
        Kind.Union => false,
        Kind.Maybe => inside(one.Of[0]),
        Kind.Enum or Kind.Class or Kind.Interface => true,
        >= Kind.Bool and <= Kind.String => true,
        _ => false,
    });

    public bool IsShown(Type type) => HasAll(type, [], (one, inside) => one.Kind switch
    {
        Kind.Value => PartsOf(one).All(part => inside(part.Type)),
        Kind.Enum => true,
        >= Kind.Bool and <= Kind.String => true,
        _ => false,
    });

    // Whether a union stands in a value of the type.
    public bool HoldsUnion(Type type) => !HasAll(type, [], (one, inside) => one.Kind switch
    {
        Kind.Union => false,
        Kind.Value => PartsOf(one).All(part => inside(part.Type)),
        Kind.Maybe => inside(one.Of[0]),
        _ => true,
    });

    public bool HasOrder(Type type) => type.Kind is Kind.Enum or (>= Kind.Bool and <= Kind.String);

    static bool HasAll(Type type, HashSet<Type> open, Func<Type, Func<Type, bool>, bool> ask) =>
        !open.Add(type) || ask(type, one => HasAll(one, open, ask));
}
