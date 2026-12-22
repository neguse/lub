using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// What only the whole table of declarations can say: whether a class does what its interfaces ask, and whether a value would hold itself.
class DeclarationChecks
{
    public required Declarations Declarations;
    public required List<Error> Errors;
    // For each type the T's of it that a value of it holds itself, not behind a reference.
    List<List<int>> held = [];

    public static void Ask(Declarations declarations, List<Error> errors)
    {
        var checks = new DeclarationChecks { Declarations = declarations, Errors = errors };
        for (var i = 0; i < declarations.Members.Count; i++) checks.AskInterfaces(declarations.Names.Types[i], declarations.Members[i]);
        checks.AskSize();
    }

    void Wrong(Place at, string text) => Errors.Add(new Error(at, text));

    void AskInterfaces(DeclaredType declared, TypeMembers members)
    {
        if (members.Content is not ClassContent content) return;
        var table = Declarations.Table;
        var at = declared.Heading.Name.At;
        foreach (var one in content.Interfaces)
        {
            if (table.Of(one) is not Declared asked || Declarations.Members[asked.Type.Number].Content is not InterfaceContent wanted) continue;
            foreach (var number in wanted.Methods)
            {
                var method = Declarations.Methods[number.Number];
                var name = method.Name.Text;
                if (members.ByName.GetOrNull(name) is not { } member || member is not MethodMember own)
                {
                    Wrong(at, $"{declared.Name} has no method {name}, which {table.Show(one)} asks for");
                    continue;
                }
                var there = Declarations.Methods[own.Methods[0].Number];
                if (there.Kind != MethodKind.Instance) Wrong(there.Name.At, $"{table.Show(one)} asks for {Words.A(name)} without static");
                else if (there.Access != Access.Public) Wrong(there.Name.At, $"{name} does what {table.Show(one)} asks for, so it is public");
                else if (there.OwnVariables > 0 || !IsSame(method, there, asked.Arguments)) Wrong(there.Name.At, $"{table.Show(one)} asks for {Signed(method, asked.Arguments)}");
            }
        }
    }

    bool IsSame(Method asked, Method own, List<TypeId> arguments)
    {
        var table = Declarations.Table;
        if (asked.Parameters.Count != own.Parameters.Count || !IsType(table.Fill(asked.Result, arguments), own.Result)) return false;
        for (var i = 0; i < own.Parameters.Count; i++)
            if (!IsType(table.Fill(asked.Parameters[i].Type, arguments), own.Parameters[i].Type)) return false;
        return true;
    }

    static bool IsType(TypeId one, TypeId other) => one == other || one == TypeTable.Unknown || other == TypeTable.Unknown;

    string Signed(Method method, List<TypeId> arguments)
    {
        var table = Declarations.Table;
        var parameters = method.Parameters.Select(parameter => $"{table.Show(table.Fill(parameter.Type, arguments))} {parameter.Name.Text}");
        return $"{table.Show(table.Fill(method.Result, arguments))} {method.Name.Text}({parameters.Join(", ")})";
    }

    // ---- A record struct has its parts in it, so none of them can have the record struct in it again. A union keeps such a case elsewhere.

    void AskSize()
    {
        foreach (var members in Declarations.Members) held.Add([]);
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
        for (var i = 0; i < edges.Count; i++)
            if (edges[i].Any(other => components[other] == components[i]))
                Wrong(Declarations.Names.Types[i].Heading.Name.At, $"{Words.A(Declarations.Names.Types[i].Name)} would have {Words.A(Declarations.Names.Types[i].Name)} in it, and so on without an end; put a List or a union between");
    }

    Held Holds(TypeNumber type)
    {
        var all = new Held { };
        if (Declarations.Members[type.Number].Content is ValueContent content)
            foreach (var part in content.Parts) AddHeld(all, part.Type);
        return all;
    }

    void AddHeld(Held all, TypeId type)
    {
        switch (Declarations.Table.Of(type))
        {
            case Variable x:
                if (!all.Variables.Contains(x.Index)) all.Variables.Add(x.Index);
                break;
            case Maybe x: AddHeld(all, x.Of); break;
            case Tuple x:
                foreach (var part in x.Types) AddHeld(all, part);
                break;
            case Declared x:
                if (Declarations.Members[x.Type.Number].Content is not ValueContent) break;
                all.Types.Add(x.Type.Number);
                foreach (var variable in held[x.Type.Number]) AddHeld(all, x.Arguments[variable]);
                break;
            case Plain or Callable or Missing: break;
        }
    }
}

class Held
{
    public List<int> Types = [];
    public List<int> Variables = [];
}
