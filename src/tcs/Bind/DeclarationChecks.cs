using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What several declarations say only together: whether a class does what its interfaces ask, whether a value would hold itself, whether two methods
// have one name in C, and where the program begins.
class DeclarationChecks
{
    public required DeclarationReader Declared;
    // Those that would hold themselves, and those that come back to themselves in a way that .NET does not load.
    List<DeclaredType> endless = [];
    List<DeclaredType> unloadable = [];
    List<SameInC> doubled = [];
    List<DeclaredType> games = [];

    // `touched`: what stands in a file that was read again. The errors are at names that may have moved.
    public void Update(List<DeclaredType> touched)
    {
        foreach (var type in touched)
            if (type.Checked is not { } known || known.IsStale || known.Errors != null) AskInterfaces(type);
        var stale = Declared.Backlog.Interfaces;
        Declared.Backlog.Interfaces = [];
        foreach (var type in stale)
            if (type.Checked is { } reading && reading.IsStale) AskInterfaces(type);
        if (Declared.Names.HasOtherTypes || touched.Any(type => type.Head is { } head && head.IsLibrary)) doubled = FindDoubled();
        if (!Declared.HasOtherSizes) return;
        endless = new Sizes { Declared = Declared, LooksIntoArguments = false }.Endless();
        unloadable = new Sizes { Declared = Declared, LooksIntoArguments = true }.Endless();
        Declared.HasOtherSizes = false;
    }

    public void AddErrors(List<Error> errors)
    {
        foreach (var type in endless)
        {
            var name = Words.A(Words.Name(type.Number));
            if (type.Head != null) errors.Add(new Error(NameOf(type).At, $"{name} would have {name} in it, and so on without an end; put a List or a union between"));
        }
        foreach (var type in unloadable)
            if (type.Head != null && !endless.Contains(type)) errors.Add(new Error(NameOf(type).At, $"the < > of a value in {Words.Name(type.Number)} names a type that has {Words.A(Words.Name(type.Number))} in it, and .NET does not load that; put a class between"));
        foreach (var one in doubled)
            errors.Add(new Error(one.Second.Syntax.Signature.Name.At, $"in C, {Listed(one.Second)} and {Listed(one.First)} are both {one.Name}; give one of them another name"));
    }

    Name NameOf(DeclaredType type) => Names.HeadingOf(Declared.Names.DeclarationOf(type.Sources[0])).Name;

    void AskInterfaces(DeclaredType type)
    {
        Declared.Backlog.Drop(type.Checked);
        type.Checked = null;
        if (type.Interfaces.Count == 0) return;
        var reading = Declared.Backlog.Begin(new InterfaceCheck(type), 0);
        type.Checked = reading;
        var contents = new Contents { Table = Declared.Table, Facts = Declared.Facts, For = reading };
        foreach (var one in contents.InterfacesOf(contents.HeadOf(type.Number) is { } head ? head.Self : TypeTable.Unknown) ?? [])
            if (contents.ContentIn(one) is { } content && content is InterfaceContent wanted)
                foreach (var method in wanted.Methods) AskMethod(contents, type, one, method);
        Declared.Backlog.End(reading);
    }

    void AskMethod(Contents contents, DeclaredType type, TypeId asked, Method method)
    {
        // That it has type parameters is wrong where it is declared.
        if (method.OwnVariables > 0) return;
        var table = Declared.Table;
        var reading = contents.For;
        var name = method.Name;
        if (contents.MemberOf(type.Number, name) is not { } member || member is not MethodMember own)
        {
            reading.Wrong(NameOf(type).At, $"{Words.Name(type.Number)} has no method {name}, which {table.Show(asked)} asks for");
            return;
        }
        var there = own.Methods[0];
        var at = Declared.Methods[there.Number.Number].Syntax.Signature.Name.At;
        var arguments = contents.ArgumentsOf(asked);
        if (there.Kind != MethodKind.Instance) reading.Wrong(at, $"{table.Show(asked)} asks for {Words.A(name)} without static");
        else if (there.Access != Access.Public) reading.Wrong(at, $"{name} does what {table.Show(asked)} asks for, so it is public");
        else if (there.OwnVariables > 0 || !IsSame(method, there, arguments)) reading.Wrong(at, $"{table.Show(asked)} asks for {Signed(method, arguments)}");
    }

    bool IsSame(Method asked, Method own, List<TypeId> arguments)
    {
        var table = Declared.Table;
        return IsType(table.Fill(asked.Result, arguments), own.Result)
            && Alike.All(asked.Parameters, own.Parameters, (one, other) => IsType(table.Fill(one.Type, arguments), other.Type));
    }

    static bool IsType(TypeId one, TypeId other) => one == other || one == TypeTable.Unknown || other == TypeTable.Unknown;

    string Signed(Method method, List<TypeId> arguments)
    {
        var table = Declared.Table;
        var parameters = method.Parameters.Select(parameter => $"{table.Show(table.Fill(parameter.Type, arguments))} {parameter.Name}");
        return $"{table.Show(table.Fill(method.Result, arguments))} {method.Name}({parameters.Join(", ")})";
    }

    // ---- What is written in C

    // A `_` in a name looks like the one that Bind puts between the names. Only one of the two could be written, and whoever calls the other would
    // get that one.
    List<SameInC> FindDoubled()
    {
        List<SameInC> found = [];
        Dictionary<string, DeclaredMethod> names = [];
        foreach (var type in Declared.Names.InOrder)
            foreach (var declared in type.Methods)
            {
                if (declared.Method is not { } method || method.HasBody || method.Asked != null) continue;
                var name = Declared.NameInC(method, method.Variables);
                if (names.GetOrNull(name) is { } first) found.Add(new SameInC(name, first, declared));
                else names[name] = declared;
            }
        return found;
    }

    string Listed(DeclaredMethod declared)
    {
        var types = declared.Method is { } method ? method.Parameters.Select(parameter => Declared.Table.Show(parameter.Type)) : [];
        return $"{Words.Name(declared.In)}.{declared.Syntax.Signature.Name.Text}({types.Join(", ")})";
    }

    // ---- Where a program begins

    // `static void Main()`; an error when there are two, when one looks like it and is not, and in a game, which begins otherwise.
    public DeclaredMethod? FindMain(bool isGame, List<Error> errors)
    {
        DeclaredMethod? found = null;
        foreach (var one in Declared.Mains.Where(one => one.IsThere).OrderBy(one => one.Syntax.Signature.Name.At.Start).OrderBy(one => one.Syntax.Signature.Name.At.File))
        {
            if (Declared.Names.Types[one.In.Number] is not { } type || type.Head is not { } head || one.Method is not { } method) continue;
            var at = one.Syntax.Signature.Name.At;
            if (method.Kind != MethodKind.Static || head.Kind != TypeKind.Class || head.IsLibrary)
                errors.Add(new Error(at, "Main is where a program begins: `static void Main()` in a class; give this method another name"));
            else if (method.Variables.Count > 0 || method.Parameters.Count > 0 || method.Result != Types.None)
                errors.Add(new Error(at, "a program begins with `static void Main()`: it takes nothing, gives nothing and has no type parameters"));
            else if (isGame) errors.Add(new Error(at, "a game begins with its class : IGame, which the engine makes; it has no Main"));
            else if (found != null) errors.Add(new Error(at, "there is already a Main, and a program begins in one place"));
            else found = one;
        }
        return found;
    }

    // Every class that is a game.
    public List<DeclaredType> FindGames(List<Error> errors)
    {
        if (Declared.HasOtherInterfaces) games = Games();
        Declared.HasOtherInterfaces = false;
        foreach (var type in games)
        {
            if (type.Head is { } head && head.Variables.Count > 0) errors.Add(new Error(NameOf(type).At, "the class of a game has no type parameters"));
            foreach (var field in type.Fields)
                if (field.Syntax.Kind == FieldKind.Instance && field.Syntax.Initial == null)
                    errors.Add(new Error(field.Syntax.Name.At, "the engine makes the game with new and nothing in it, so no field is required"));
        }
        return games;
    }

    List<DeclaredType> Games()
    {
        if (Declared.Names.InNamespace(Known.Engine, Known.Game) is not { } game) return [];
        if (Declared.Names.Types[game.Number] is not { } asked || asked.Head is not { } head || !head.IsLibrary) return [];
        return Declared.Names.InOrder.Where(type => type.Interfaces.Any(one => Declared.Table.Of(one) is Declared x && x.Type == game));
    }
}

record struct SameInC(string Name, DeclaredMethod First, DeclaredMethod Second);

// A record struct has its parts in it, so none of them can have the record struct in it again. A union keeps such a case elsewhere.
class Sizes
{
    public required DeclarationReader Declared;
    // .NET puts a type together only after the types between the < > of the values in it, though none of those has to be held.
    // The type itself, alone between the < >, is no matter.
    public required bool LooksIntoArguments;
    // For each type, by its number, the T's of it that a value of it holds itself, not behind a reference.
    List<List<int>> held = [];

    public List<DeclaredType> Endless()
    {
        var types = Declared.Names.Types;
        foreach (var type in types) held.Add([]);
        var hasGrown = true;
        while (hasGrown)
        {
            hasGrown = false;
            for (var i = 0; i < held.Count; i++)
            {
                var found = Holds(new TypeNumber(i)).Variables;
                if (found.Count == held[i].Count) continue;
                held[i] = found;
                hasGrown = true;
            }
        }
        List<List<int>> edges = [];
        for (var i = 0; i < held.Count; i++) edges.Add(Holds(new TypeNumber(i)).Types);
        var components = Components.Find(edges);
        List<DeclaredType> endless = [];
        for (var i = 0; i < edges.Count; i++)
            if (types[i] is { } type && edges[i].Any(other => components[other] == components[i])) endless.Add(type);
        return endless;
    }

    ValueContent? ContentOf(TypeNumber type) => Declared.Names.Types[type.Number] is { } declared && declared.Content is ValueContent content ? content : null;

    bool IsUnion(TypeNumber type) => Declared.Names.Types[type.Number] is { } declared && declared.Content is UnionContent;

    Held Holds(TypeNumber type)
    {
        var all = new Held { Self = Declared.Names.Types[type.Number] is { } declared && declared.Head is { } head ? head.Self : TypeTable.Unknown };
        if (ContentOf(type) is { } content)
            foreach (var part in content.Parts) AddHeld(all, part.Type);
        return all;
    }

    void AddHeld(Held all, TypeId type)
    {
        if (all.Seen.Contains(type)) return;
        all.Seen.Add(type);
        switch (Declared.Table.Of(type))
        {
            case Variable x:
                if (!all.Variables.Contains(x.Index)) all.Variables.Add(x.Index);
                break;
            case Maybe x: AddHeld(all, x.Of); break;
            case Tuple x:
                foreach (var part in x.Types) AddHeld(all, part);
                break;
            case Declared x:
                var isValue = ContentOf(x.Type) != null;
                if (isValue) all.Types.Add(x.Type.Number);
                foreach (var variable in held[x.Type.Number])
                    if (variable < x.Arguments.Count) AddHeld(all, x.Arguments[variable]);
                if (!LooksIntoArguments || !isValue && !IsUnion(x.Type)) break;
                foreach (var argument in x.Arguments)
                    if (argument != all.Self && Declared.Table.Of(argument) is not Variable) AddHeld(all, argument);
                break;
            case Plain or Callable or Missing: break;
        }
    }
}

class Held
{
    public required TypeId Self;
    public HashSet<TypeId> Seen = [];
    public List<int> Types = [];
    public List<int> Variables = [];
}
