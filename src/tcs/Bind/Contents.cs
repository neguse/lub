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
    public Caret? Caret = null;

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

    // What stands in the values of one, without what stands in those in turn. Of an object there is only what points to it, also behind a ?.
    public List<Inner> HeldBy(TypeId type) => Table.Of(type) switch
    {
        Maybe x => IsObject(x.Of) ? [] : [new Inner(x.Of, true)],
        Tuple x => x.Types.Select(part => new Inner(part, true)),
        Declared x => KindOf(type) is { } kind && (kind == TypeKind.Value || kind == TypeKind.Union) ? HeldByDeclared(x) : [],
        Plain or Callable or Variable or Missing => [],
    };

    List<Inner> HeldByDeclared(Declared type) => ContentOf(type.Type) switch
    {
        ValueContent x => x.Parts.Select(part => Held(type, part.Type)),
        UnionContent x => x.Cases.Select(one => Held(type, one)),
        ClassContent or EnumContent or InterfaceContent or null => [],
    };

    Inner Held(Declared by, TypeId written) => new Inner(Table.Fill(written, by.Arguments), !Table.IsOpen(written));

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
    public TypeId Bare(TypeId type) => Table.IsTooLong(type) ? type : Table.Of(type) switch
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
    public bool IsOnlyValues(TypeId type) => AllIn(type).All(one => Table.Of(one) switch
    {
        Plain or Tuple => true,
        Maybe x => !IsObject(x.Of) || Table.Of(x.Of) is Plain,
        Declared => KindOf(one) is { } kind && (kind == TypeKind.Enum || kind == TypeKind.Value || kind == TypeKind.Union),
        Callable or Variable or Missing => false,
    });

    // The types that stand in the values of one, as they are written, and itself first. When there are more than there may be, TypeChecks says that of the
    // type, and the rest is not asked for: one that holds ever larger types has no end.
    List<TypeId> AllIn(TypeId type)
    {
        List<TypeId> all = [type];
        HashSet<TypeId> seen = [type];
        for (var i = 0; i < all.Count && all.Count <= Bulk.Most; i++)
            foreach (var held in HeldBy(all[i]))
            {
                if (seen.Contains(held.Type)) continue;
                seen.Add(held.Type);
                all.Add(held.Type);
            }
        return all;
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

    // Because of any type that stands in it.
    public string? NoAnswer(Ability ability, TypeId type)
    {
        foreach (var one in AllIn(type))
            if (NoOwnAnswer(ability, one) is { } why) return why;
        return null;
    }

    // Because of the type itself, whatever stands in it.
    public string? NoOwnAnswer(Ability ability, TypeId type) => ability switch
    {
        Ability.Same or Ability.Hash => NoKey(type),
        Ability.Order => NoOrder(type),
        Ability.Text => NoText(type),
    };

    // Whether two of them can be the same inside of a value, a dictionary or `Contains`.
    string? NoKey(TypeId type) => Table.Of(type) switch
    {
        Tuple => "a tuple can not be compared; declare a record struct",
        Callable => "a Func can not be compared",
        Variable x => $"{x.Name} can be a type that can not be compared",
        Declared => ContainerOf(type) != ContainerKind.None ? $"{Table.A(type)} can not be compared" : null,
        Maybe x => IsObject(x.Of) ? NoKey(x.Of) : null, // nobody else asks for that object, see HeldBy
        Plain or Missing => null,
    };

    string? NoOrder(TypeId type) =>
        Table.Of(type) is Plain or Missing || IsEnum(type) ? null : $"{Table.Show(type)} has no order; only numbers, bool, string and enums have one";

    string? NoText(TypeId type) =>
        Table.Of(type) is Plain or Missing || IsEnum(type) || KindOf(type) == TypeKind.Value ? null : $"{Table.Show(type)} has no text of its own; put its parts into the string";
}

enum ContainerKind { None, List, Dictionary, HashSet, Queue, Grid }

// IsAsked: whether somebody asks for it as well, so that what is wrong with it is said there: a declaration names it with no T in it, or it stands in a
// tuple or before a ?, which Walk goes into.
record struct Inner(TypeId Type, bool IsAsked);
