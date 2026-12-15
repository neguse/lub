using System.Reflection;
using Tcs;

namespace TinyCs.Tests;

// A body is a list of statements, each with one operation, and the value of an operation that is an operand is in a temporary (IlTemp).
// A test that looks at the shape of one expression reads it with its temporaries put back where they are read
public static class IlShape
{
    /// <summary>The value the body returns, with each temporary replaced by the expression it has.</summary>
    public static IlExpr Returned(IlBlock body)
    {
        var temps = new Dictionary<string, IlExpr>();
        foreach (var s in body.Stats)
        {
            if (s is IlTemp temp) temps[temp.Name] = Inlined(temp.Init, temps);
        }
        return Inlined(Assert.IsType<IlReturn>(body.Stats.Last()).Value!, temps);
    }

    private static IlExpr Inlined(IlExpr e, Dictionary<string, IlExpr> temps)
    {
        if (e is IlVar v) return temps.TryGetValue(v.Name, out var init) ? init : e;
        if (e is IlMakeClosure) return e;
        var ctor = e.GetType().GetConstructors().Single();
        var args = new List<object?>();
        bool changed = false;
        foreach (var p in ctor.GetParameters())
        {
            var value = e.GetType().GetProperty(p.Name!, BindingFlags.Public | BindingFlags.Instance)!.GetValue(e);
            object? replaced = value;
            if (value is IlExpr child) replaced = Inlined(child, temps);
            else if (value is List<IlExpr> list) replaced = list.Select(x => Inlined(x, temps)).ToList();
            if (!ReferenceEquals(replaced, value) && !(value is List<IlExpr> old && old.SequenceEqual((List<IlExpr>)replaced!))) changed = true;
            args.Add(replaced);
        }
        return changed ? (IlExpr)ctor.Invoke(args.ToArray()) : e;
    }

    /// <summary>The text of IL (IlNodes.Dump) with each closure written with the function it makes in its place: `IlMakeClosure(IlLifted(parameters, body))`.
    /// A lifted function is a function of its own in the export; a test of what a body does with a function value reads both together.</summary>
    public static string InPlace(ExportResult export, string dump)
    {
        var l = export.Labels;
        while (true)
        {
            var before = dump;
            foreach (var f in export.Lambdas)
            {
                var named = "IlMakeClosure(\"" + l.Name(f.Id) + "\")";
                if (!dump.Contains(named)) continue;
                var parameters = "[" + string.Join(", ", f.Params.Select(p => "\"" + p + "\"")) + "]";
                dump = dump.Replace(named, "IlMakeClosure(IlLifted(" + parameters + ", " + IlNodes.Dump(f.Body, l) + "))");
            }
            if (dump == before) return dump;
        }
    }
}
