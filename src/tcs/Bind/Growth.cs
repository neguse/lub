using Common;
using Il;
using Shapes;

namespace Bind;

// Whether the types that stand for the T's would go on growing without an end: F<T> that calls F<List<T>>. There is a node for each T of each
// declaration, and an edge from a T to the one that it is filled into. Such an edge on a circle that puts the T into another type never stops.
class Growth
{
    public required DeclarationReader Declared;
    List<int> firstOfMethod = [];
    List<int> firstOfType = [];
    List<List<int>> edges = [];
    List<GrowingEdge> growing = [];

    // What does not end, as errors.
    public static List<Error> Find(DeclarationReader declared)
    {
        var growth = new Growth { Declared = declared };
        foreach (var method in declared.Methods) growth.firstOfMethod.Add(growth.AddFor(method.IsThere && method.Method is { } own ? own.Variables.Count : 0));
        foreach (var type in declared.Names.Types) growth.firstOfType.Add(growth.AddFor(type is { } one && one.Head is { } head ? head.Variables.Count : 0));
        foreach (var type in declared.Names.InOrder)
            if (type.Head is { } head) growth.AddType(type, head);
        return growth.Errors();
    }

    int AddFor(int variables)
    {
        var first = edges.Count;
        for (var i = 0; i < variables; i++) edges.Add([]);
        return first;
    }

    void AddType(DeclaredType type, TypeHead head)
    {
        foreach (var method in type.Methods)
            if (method.Method is { } own && own.Variables.Count > 0 && method.Body is { } body) AddPiece(firstOfMethod[own.Number.Number], body, method.Syntax.Signature.Name.At);
        if (head.Variables.Count == 0) return;
        var from = firstOfType[type.Number.Number];
        var at = Names.HeadingOf(Declared.Names.DeclarationOf(type.Sources[0])).Name.At;
        if (type.Maker is { } maker) AddPiece(from, maker, at);
        AddTypes(from, TypesIn(type.Content), at);
        // What a class does for an interface may run as soon as there is an object.
        if (type.Interfaces.Count == 0) return;
        AddTypes(from, type.Interfaces, at);
        foreach (var method in type.Methods)
            for (var i = 0; i < head.Variables.Count; i++) edges[from + i].Add(firstOfMethod[method.Number.Number] + i);
    }

    static List<TypeId> TypesIn(Content? content) => content switch
    {
        ClassContent x => x.Fields.Select(field => field.Type),
        ValueContent x => x.Parts.Select(part => part.Type),
        UnionContent x => x.Cases,
        InterfaceContent x => TypesOf(x.Methods),
        EnumContent or null => [],
    };

    static List<TypeId> TypesOf(List<Method> methods)
    {
        List<TypeId> types = [];
        foreach (var method in methods)
        {
            types.Add(method.Result);
            foreach (var parameter in method.Parameters) types.Add(parameter.Type);
        }
        return types;
    }

    // `name` is where the name of the piece stands.
    void AddPiece(int from, Piece piece, Place name)
    {
        if (piece.Written is not { } written || piece.Reading is not { } reading) return;
        foreach (var use in written.Uses)
            if (use.Target is Method method)
                for (var i = 0; i < use.Arguments.Count; i++) AddInto(from, use.Arguments[i], firstOfMethod[method.Number.Number] + i, reading.Placed(use.At));
        AddTypes(from, OpenTypes.In(Declared.Table, written), name);
    }

    // For every type with arguments in the names of these. Each is looked at once: there can be far fewer of them than places where they stand.
    void AddTypes(int from, List<TypeId> types, Place at)
    {
        HashSet<TypeId> seen = [];
        List<TypeId> all = [.. types];
        for (var i = 0; i < all.Count; i++)
        {
            if (!Declared.Table.IsOpen(all[i]) || seen.Contains(all[i])) continue;
            seen.Add(all[i]);
            var structure = Declared.Table.Of(all[i]);
            foreach (var named in TypeTable.NamedIn(structure)) all.Add(named);
            if (structure is Declared x)
                for (var j = 0; j < x.Arguments.Count; j++) AddInto(from, x.Arguments[j], firstOfType[x.Type.Number] + j, at);
        }
    }

    void AddInto(int from, TypeId type, int to, Place at)
    {
        foreach (var variable in Declared.Table.VariablesIn(type))
        {
            edges[from + variable].Add(to);
            if (Declared.Table.Of(type) is not Variable) growing.Add(new GrowingEdge(from + variable, to, at));
        }
    }

    List<Error> Errors()
    {
        if (growing.Count == 0) return [];
        var components = Components.Find(edges);
        List<Error> errors = [];
        foreach (var edge in growing)
            if (components[edge.From] == components[edge.To]) errors.Add(new Error(edge.At, "this leads back here with ever larger types, without an end"));
        return errors;
    }
}

record struct GrowingEdge(int From, int To, Place At);
