using Common;
using Shapes;
using Syntax;

namespace Bind;

// The door to the facts for one reading: everything that it asks is noted for it. And what a type holds, with the T's of its declaration filled
// in.
class Contents
{
    public required TypeTable Table;
    public required Facts Facts;
    public required Reading For;

    // ---- The questions

    public TypeByName TypeNamed(FileScope from, string name) => from.Find(name, For);
    public TypeHead? HeadOf(TypeNumber type) => Facts.Of(type).Head.For(For);
    public Content? ContentOf(TypeNumber type) => Facts.Of(type).Content.For(For);
    public List<string> RequiredOf(TypeNumber type) => Facts.Of(type).Required.For(For);
    // What the name means in the type.
    public Member? MemberOf(TypeNumber type, string name) => Facts.Of(type).Member(name).For(For);
    public bool IsAbove(TypeNumber type, StaticNumber one, StaticNumber other) => Facts.Of(type).Order.IsAbove(one, other, For);
    public List<TypeNumber> ExtensionsOf(string space, string name) => Facts.ExtensionsOf(space, name).For(For);

    public FixedValue ValueOf(ValueNumber value)
    {
        For.Values = Few.With(For.Values, value);
        return Facts.ValueOf(value).For(For);
    }

    public Span PlaceOf(ValueNumber value) => Facts.ValueOf(value).PlaceFor(For);

    // One that is there for certain.
    public Method MethodIn(TypeNumber type, string name) =>
        MemberOf(type, name) is { } member && member is MethodMember methods ? methods.Methods[0] : throw new Exception($"there is no {Table.WholeNameOf(type)}.{name}");

    // A function of the library that Bind writes calls to where the source has none.
    public Method Helper(string type, string name) => MethodIn(Table.Named(Known.Inside, type, 0), name);

    // ---- The same for a type with its arguments

    public TypeKind? KindOf(TypeId type) => Table.Of(type) is Declared x && HeadOf(x.Type) is { } head ? head.Kind : null;

    public Member? MemberIn(TypeId type, string name) => Table.Of(type) is Declared x ? MemberOf(x.Type, name) : null;

    public List<TypeId> ArgumentsOf(TypeId type) => Table.Of(type) is Declared x ? x.Arguments : [];

    // What a value of it holds. Whoever needs only the kind asks for that alone: the fields of a class change more often.
    public Content? ContentIn(TypeId type) => Table.Of(type) is Declared x ? ContentOf(x.Type) : null;

    public List<TypeId>? CasesOf(TypeId type) =>
        KindOf(type) == TypeKind.Union && ContentIn(type) is { } content && content is UnionContent held ? Table.FillAll(held.Cases, ArgumentsOf(type)) : null;

    public List<TypeId>? InterfacesOf(TypeId type) =>
        Table.Of(type) is Declared x && KindOf(type) == TypeKind.Class ? Table.FillAll(Facts.Of(x.Type).Interfaces.For(For), x.Arguments) : null;

    public EnumContent? EnumOf(TypeId type) =>
        KindOf(type) == TypeKind.Enum && ContentIn(type) is { } content && content is EnumContent held ? held : null;

    public bool IsEnum(TypeId type) => KindOf(type) == TypeKind.Enum;
    public bool IsInterface(TypeId type) => KindOf(type) == TypeKind.Interface;
    public bool IsClass(TypeId type) => KindOf(type) == TypeKind.Class;

    // Whether it is a value with methods. A T may stand for one.
    public bool CanHaveMethods(TypeId type) => KindOf(type) is { } kind && (kind == TypeKind.Value || kind == TypeKind.Union) || Table.Of(type) is Variable;

    // A record struct. A tuple has parts too, but no declaration.
    public ValueContent? ValueIn(TypeId type) =>
        KindOf(type) == TypeKind.Value && ContentIn(type) is { } content && content is ValueContent held ? held : null;

    // The parts of a record struct or a tuple.
    public List<TypeId>? PartsOf(TypeId type) => Table.Of(type) switch
    {
        Tuple x => x.Types,
        Declared x => ValueIn(type) is { } content ? content.Parts.Select(part => Table.Fill(part.Type, x.Arguments)) : null,
        _ => null,
    };

    // The types that the language treats in a way of its own.
    public ContainerKind ContainerOf(TypeId type)
    {
        if (Table.Of(type) is not Declared x) return ContainerKind.None;
        var library = Table.Library;
        if (x.Type == library.List) return ContainerKind.List;
        if (x.Type == library.Dictionary) return ContainerKind.Dictionary;
        if (x.Type == library.HashSet) return ContainerKind.HashSet;
        if (x.Type == library.Queue) return ContainerKind.Queue;
        if (x.Type == library.Grid) return ContainerKind.Grid;
        return ContainerKind.None;
    }

    // The type as C# tells it from the others: without the ? of an object and without the names in a tuple.
    public TypeId Bare(TypeId type) => Table.Of(type) switch
    {
        Maybe x => IsObject(x.Of) ? Bare(x.Of) : Table.MakeMaybe(Bare(x.Of)),
        Tuple x => Table.MakeTuple(BareAll(x.Types), x.Names.Select(name => "")),
        Declared x => x.Arguments.Count == 0 ? type : Table.MakeDeclared(x.Type, BareAll(x.Arguments)),
        Callable x => Table.MakeCallable(BareAll(x.Parameters), Bare(x.Result)),
        Plain or Variable or Missing => type,
    };

    List<TypeId> BareAll(List<TypeId> types) => types.Select(type => Bare(type));

    // What is an object in .NET, where null is one more value of the type itself.
    public bool IsObject(TypeId type) => Table.Of(type) switch
    {
        Plain x => x == Plain.String,
        Declared => IsClass(type) || IsInterface(type),
        Callable => true,
        Variable x => x.Constraint == Constraint.Class,
        Maybe or Tuple or Missing => false,
    };

    // Whether it is made of values alone, with no object and no list in it that could change.
    public bool IsOnlyValues(TypeId type) => HasOnlyValues(type, []);

    bool HasOnlyValues(TypeId type, List<TypeId> seen)
    {
        if (!IsNew(type, seen)) return true;
        if (Table.InMaybe(type) is { } inside) return HasOnlyValues(inside, seen);
        if ((PartsOf(type) ?? CasesOf(type)) is { } held) return held.All(one => HasOnlyValues(one, seen));
        return Table.Of(type) is Plain || IsEnum(type);
    }

    // Whether this case can hold a value of its union again. Such a one is only pointed to.
    public bool LeadsBack(TypeId one, TypeId whole) => Holds(one, whole, []);

    bool Holds(TypeId type, TypeId other, List<TypeId> seen)
    {
        if (type == other) return true;
        if (!IsNew(type, seen)) return false;
        if (Table.InMaybe(type) is { } inside) return Holds(inside, other, seen);
        return (PartsOf(type) ?? CasesOf(type) ?? []).Any(one => Holds(one, other, seen));
    }

    // A union can hold itself, and a wrong record struct too, so whoever goes into a type remembers where it has been. One that holds ever larger
    // types has no end; Growth refuses it.
    static bool IsNew(TypeId type, List<TypeId> seen)
    {
        if (seen.Count == 1000 || seen.Contains(type)) return false;
        seen.Add(type);
        return true;
    }

    // Why a union can not have this case. A T says it only when it is known what it stands for.
    public string? NoCase(TypeId type) => Table.Of(type) switch
    {
        Maybe => $"{Table.Show(type)} is no case; put the ? behind the union",
        Tuple => "a tuple is no case; declare a record struct",
        Declared => IsInterface(type) ? $"the interface {Table.Show(type)} is no case; name the classes" : null,
        _ => null,
    };

    // ---- What may be asked about the values of a type. Each says why not.

    public string? NoAnswer(Ability ability, TypeId type) => ability switch
    {
        Ability.Same or Ability.Hash => NoKey(type, []),
        Ability.Order => NoOrder(type),
        Ability.Text => NoText(type, []),
    };

    // Whether two of them can be the same inside of a value, a dictionary or `Contains`.
    string? NoKey(TypeId type, List<TypeId> seen)
    {
        if (!IsNew(type, seen)) return null;
        switch (Table.Of(type))
        {
            case Plain or Missing: return null;
            case Maybe x: return NoKey(x.Of, seen);
            case Tuple: return "a tuple can not be compared; declare a record struct";
            case Callable: return "a Func can not be compared";
            case Variable x: return $"{x.Name} can be a type that can not be compared";
            case Declared: break;
        }
        if (ContainerOf(type) != ContainerKind.None) return $"{Table.A(type)} can not be compared";
        foreach (var part in PartsOf(type) ?? CasesOf(type) ?? [])
            if (NoKey(part, seen) is { } why) return why;
        return null;
    }

    string? NoOrder(TypeId type) =>
        Table.Of(type) is Plain or Missing || IsEnum(type) ? null : $"{Table.Show(type)} has no order; only numbers, bool, string and enums have one";

    string? NoText(TypeId type, List<TypeId> seen)
    {
        if (!IsNew(type, seen) || Table.Of(type) is Plain or Missing || IsEnum(type)) return null;
        if (ValueIn(type) == null) return $"{Table.Show(type)} has no text of its own; put its parts into the string";
        foreach (var part in PartsOf(type) ?? [])
            if (NoText(part, seen) is { } why) return why;
        return null;
    }
}

enum ContainerKind { None, List, Dictionary, HashSet, Queue, Grid }
