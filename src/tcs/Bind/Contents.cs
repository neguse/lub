using Shapes;
using Syntax;

namespace Bind;

// What a type holds, with the T's of its declaration filled in.
class Contents
{
    public required Declarations Declarations;
    public required TypeTable Table;

    public TypeMembers? MembersOf(TypeId type) => Table.Of(type) is Declared x ? Declarations.Members[x.Type.Number] : null;

    public List<TypeId> ArgumentsOf(TypeId type) => Table.Of(type) is Declared x ? x.Arguments : [];

    public List<TypeId>? CasesOf(TypeId type) =>
        MembersOf(type) is { } members && members.Content is UnionContent content ? Table.FillAll(content.Cases, ArgumentsOf(type)) : null;

    public List<TypeId>? InterfacesOf(TypeId type) =>
        MembersOf(type) is { } members && members.Content is ClassContent content ? Table.FillAll(content.Interfaces, ArgumentsOf(type)) : null;

    public EnumContent? EnumOf(TypeId type) => MembersOf(type) is { } members && members.Content is EnumContent content ? content : null;

    public bool IsInterface(TypeId type) => MembersOf(type) is { } members && members.Content is InterfaceContent;
    public bool IsClass(TypeId type) => MembersOf(type) is { } members && members.Content is ClassContent;
    // A record struct. A tuple has parts too, but no declaration.
    public ValueContent? ValueOf(TypeId type) => MembersOf(type) is { } members && members.Content is ValueContent content ? content : null;

    // The parts of a record struct or a tuple.
    public List<TypeId>? PartsOf(TypeId type) => Table.Of(type) switch
    {
        Tuple x => x.Types,
        Declared x => Declarations.Members[x.Type.Number].Content is ValueContent content
            ? content.Parts.Select(part => Table.Fill(part.Type, x.Arguments))
            : null,
        _ => null,
    };

    // The types that the language treats in a way of its own.
    public ContainerKind ContainerOf(TypeId type)
    {
        if (Table.Of(type) is not Declared x) return ContainerKind.None;
        var library = Declarations.Names.Library;
        if (x.Type == library.List) return ContainerKind.List;
        if (x.Type == library.Dictionary) return ContainerKind.Dictionary;
        if (x.Type == library.HashSet) return ContainerKind.HashSet;
        if (x.Type == library.Queue) return ContainerKind.Queue;
        if (x.Type == library.Grid) return ContainerKind.Grid;
        return ContainerKind.None;
    }

    // Whether it is made of values alone, with no object and no list in it that could change.
    public bool IsOnlyValues(TypeId type) => Table.Of(type) switch
    {
        Plain => true,
        Maybe x => IsOnlyValues(x.Of),
        Tuple x => x.Types.All(part => IsOnlyValues(part)),
        Declared x => Declarations.Members[x.Type.Number].Content switch
        {
            EnumContent => true,
            ValueContent content => content.Parts.All(part => IsOnlyValues(Table.Fill(part.Type, x.Arguments))),
            UnionContent => HasOnlyValues(type, []),
            _ => false,
        },
        _ => false,
    };

    // A union can hold itself, so this one remembers where it has been.
    bool HasOnlyValues(TypeId type, List<TypeId> before)
    {
        if (before.Contains(type)) return true;
        List<TypeId> now = [.. before, type];
        if (CasesOf(type) is { } cases) return cases.All(one => HasOnlyValues(one, now));
        if (PartsOf(type) is { } parts) return parts.All(part => HasOnlyValues(part, now));
        if (Table.InMaybe(type) is { } inside) return HasOnlyValues(inside, now);
        return Table.Of(type) is Plain || EnumOf(type) != null;
    }

    // ---- What may be asked about the values of a type. Each says why not.

    public string? NoAnswer(Ability ability, TypeId type) => ability switch
    {
        Ability.Same or Ability.Hash => NoKey(type, []),
        Ability.Order => NoOrder(type),
        Ability.Text => NoText(type),
    };

    // Whether two of them can be the same inside of a value, a dictionary or `Contains`.
    string? NoKey(TypeId type, List<TypeId> before)
    {
        if (before.Contains(type)) return null;
        switch (Table.Of(type))
        {
            case Plain or Missing: return null;
            case Maybe x: return NoKey(x.Of, before);
            case Tuple: return "a tuple can not be compared; declare a record struct";
            case Callable: return "a Func can not be compared";
            case Variable x: return $"{x.Name} can be a type that can not be compared";
            case Declared: break;
        }
        if (ContainerOf(type) != ContainerKind.None) return $"a {Table.Show(type)} can not be compared";
        List<TypeId> now = [.. before, type];
        foreach (var part in PartsOf(type) ?? CasesOf(type) ?? [])
            if (NoKey(part, now) is { } why) return why;
        return null;
    }

    string? NoOrder(TypeId type) =>
        Table.Of(type) is Plain or Missing || EnumOf(type) != null ? null : $"{Table.Show(type)} has no order; only numbers, bool, string and enums have one";

    string? NoText(TypeId type)
    {
        if (Table.Of(type) is Plain or Missing || EnumOf(type) != null) return null;
        if (ValueOf(type) == null) return $"{Table.Show(type)} has no text of its own; put its parts into the string";
        foreach (var part in PartsOf(type) ?? [])
            if (NoText(part) is { } why) return why;
        return null;
    }
}

enum ContainerKind { None, List, Dictionary, HashSet, Queue, Grid }
