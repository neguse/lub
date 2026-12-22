using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Whether the types that stand for the T's would go on growing without an end: F<T> that calls F<List<T>>. There is a node for each T of each
// declaration, and an edge from a T to the one that it is filled into. Such an edge on a circle that puts the T into another type never stops.
class Growth
{
    public required Declarations Declarations;
    public required Pieces Pieces;
    public required List<Error> Errors;
    List<int> firstOfMethod = [];
    List<int> firstOfType = [];
    List<List<int>> edges = [];
    List<GrowingEdge> growing = [];

    // Whether it ends. What does not is an error.
    public static bool Ask(Declarations declarations, Pieces pieces, List<Error> errors)
    {
        var growth = new Growth { Declarations = declarations, Pieces = pieces, Errors = errors };
        growth.AddNodes();
        growth.AddEdges();
        return growth.Report();
    }

    void AddNodes()
    {
        foreach (var method in Declarations.Methods) firstOfMethod.Add(AddFor(method.Variables.Count));
        foreach (var members in Declarations.Members) firstOfType.Add(AddFor(members.Variables.Count));
    }

    int AddFor(int variables)
    {
        var first = edges.Count;
        for (var i = 0; i < variables; i++) edges.Add([]);
        return first;
    }

    void AddEdges()
    {
        for (var i = 0; i < Declarations.Methods.Count; i++)
            if (Pieces.Methods[i] is { } written && Declarations.Methods[i].Variables.Count > 0) AddPiece(firstOfMethod[i], written, Declarations.Methods[i].Name.At);
        for (var i = 0; i < Declarations.Members.Count; i++)
        {
            var members = Declarations.Members[i];
            if (members.Variables.Count == 0) continue;
            var at = Declarations.Names.Types[i].Heading.Name.At;
            if (Pieces.Makers[i] is { } maker) AddPiece(firstOfType[i], maker, at);
            foreach (var type in TypesIn(members.Content)) AddType(firstOfType[i], Declarations.Table, type, at);
            // What a class does for an interface may run as soon as there is an object.
            if (members.Content is ClassContent content && content.Interfaces.Count > 0)
                foreach (var method in members.Methods)
                    for (var v = 0; v < members.Variables.Count; v++) edges[firstOfType[i] + v].Add(firstOfMethod[method.Number] + v);
        }
    }

    static List<TypeId> TypesIn(Content content) => content switch
    {
        ClassContent x => x.Fields.Select(field => field.Type),
        ValueContent x => x.Parts.Select(part => part.Type),
        UnionContent x => x.Cases,
        EnumContent or InterfaceContent => [],
    };

    void AddPiece(int from, Written written, Place at)
    {
        foreach (var use in written.Uses)
            if (use.Target is MethodNumber method)
                for (var i = 0; i < use.Arguments.Count; i++) AddInto(from, written.Table, use.Arguments[i], firstOfMethod[method.Number] + i, use.At);
        for (var i = written.Table.BaseCount; i < written.Table.Count(); i++) AddType(from, written.Table, new TypeId(i), at);
    }

    // For every type with arguments in here.
    void AddType(int from, TypeTable table, TypeId type, Place at)
    {
        if (!table.IsOpen(type)) return;
        switch (table.Of(type))
        {
            case Declared x:
                for (var i = 0; i < x.Arguments.Count; i++)
                {
                    AddInto(from, table, x.Arguments[i], firstOfType[x.Type.Number] + i, at);
                    AddType(from, table, x.Arguments[i], at);
                }
                break;
            case Maybe x: AddType(from, table, x.Of, at); break;
            case Tuple x:
                foreach (var part in x.Types) AddType(from, table, part, at);
                break;
            case Callable or Variable or Plain or Missing: break;
        }
    }

    void AddInto(int from, TypeTable table, TypeId type, int to, Place at)
    {
        List<int> found = [];
        AddVariables(found, table, type);
        foreach (var variable in found)
        {
            edges[from + variable].Add(to);
            if (table.Of(type) is not Variable) growing.Add(new GrowingEdge(from + variable, to, at));
        }
    }

    static void AddVariables(List<int> found, TypeTable table, TypeId type)
    {
        if (!table.IsOpen(type)) return;
        switch (table.Of(type))
        {
            case Variable x: found.Add(x.Index); break;
            case Declared x:
                foreach (var argument in x.Arguments) AddVariables(found, table, argument);
                break;
            case Maybe x: AddVariables(found, table, x.Of); break;
            case Tuple x:
                foreach (var part in x.Types) AddVariables(found, table, part);
                break;
            case Callable x:
                foreach (var parameter in x.Parameters) AddVariables(found, table, parameter);
                AddVariables(found, table, x.Result);
                break;
            case Plain or Missing: break;
        }
    }

    bool Report()
    {
        if (growing.Count == 0) return true;
        var components = Components.Find(edges);
        var isFinite = true;
        foreach (var edge in growing)
            if (components[edge.From] == components[edge.To])
            {
                isFinite = false;
                Errors.Add(new Error(edge.At, "this leads back here with ever larger types, without an end"));
            }
        return isFinite;
    }
}

record struct GrowingEdge(int From, int To, Place At);
