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
        foreach (var held in TypesIn(type.Content)) AddTypes(from, held, at);
        // What a class does for an interface may run as soon as there is an object.
        if (type.Interfaces.Count == 0) return;
        foreach (var one in type.Interfaces) AddTypes(from, one, at);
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
        foreach (var type in OpenTypes.In(Declared.Table, written)) AddTypes(from, type, name);
    }

    // For every type with arguments in here.
    void AddTypes(int from, TypeId type, Place at)
    {
        var table = Declared.Table;
        if (!table.IsOpen(type) || table.IsTooLong(type)) return;
        switch (table.Of(type))
        {
            case Declared x:
                for (var i = 0; i < x.Arguments.Count; i++)
                {
                    AddInto(from, x.Arguments[i], firstOfType[x.Type.Number] + i, at);
                    AddTypes(from, x.Arguments[i], at);
                }
                break;
            case Maybe x: AddTypes(from, x.Of, at); break;
            case Tuple x:
                foreach (var part in x.Types) AddTypes(from, part, at);
                break;
            case Callable x:
                foreach (var parameter in x.Parameters) AddTypes(from, parameter, at);
                AddTypes(from, x.Result, at);
                break;
            case Variable or Plain or Missing: break;
        }
    }

    void AddInto(int from, TypeId type, int to, Place at)
    {
        List<int> found = [];
        AddVariables(found, type);
        foreach (var variable in found)
        {
            edges[from + variable].Add(to);
            if (Declared.Table.Of(type) is not Variable) growing.Add(new GrowingEdge(from + variable, to, at));
        }
    }

    void AddVariables(List<int> found, TypeId type)
    {
        var table = Declared.Table;
        if (!table.IsOpen(type) || table.IsTooLong(type)) return;
        switch (table.Of(type))
        {
            case Variable x: found.Add(x.Index); break;
            case Declared x:
                foreach (var argument in x.Arguments) AddVariables(found, argument);
                break;
            case Maybe x: AddVariables(found, x.Of); break;
            case Tuple x:
                foreach (var part in x.Types) AddVariables(found, part);
                break;
            case Callable x:
                foreach (var parameter in x.Parameters) AddVariables(found, parameter);
                AddVariables(found, x.Result);
                break;
            case Plain or Missing: break;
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
