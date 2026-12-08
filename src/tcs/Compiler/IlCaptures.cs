using System.Collections.Generic;

namespace Tcs;

/// <summary>closure が外から捕捉する変数の名前 (il-spec §7)。closure を作るときに 1 度だけ決め、node (`IlClosure.Free`) が持つ。
/// 名前で数えるので、同じ名前の別の変数も捕捉された扱いになり得る (cell が増えるだけで意味は変わらない)。</summary>
public static class IlCaptures
{
    /// <summary>closure を、外から捕捉する変数の名前 (初めて現れる順) を付けて作る。</summary>
    public static IlClosure Closure(List<string> parameters, IlBlock? body, IlExpr? exprBody, IlType? type, IlPos? origin)
    {
        var free = new List<string>();
        var scopes = new List<List<string>>();
        scopes.Add(new List<string>(parameters));
        if (body != null) VisitBlock(body, null, null, scopes, free);
        if (exprBody != null) Visit(exprBody, scopes, free);
        return new IlClosure(parameters, body, exprBody, free, type, origin);
    }

    /// <summary>node (関数の本体) の中の closure が捕捉する変数の名前。その関数の変数のうち、cell に置くもの。</summary>
    public static List<string> CapturedIn(object? node)
    {
        var captured = new List<string>();
        if (node != null) Collect(node, captured);
        return captured;
    }

    // The free names of a nested closure are in its own Free, so the walk stops at a closure
    private static void Collect(object node, List<string> captured)
    {
        if (node is IlClosure closure)
        {
            foreach (var name in closure.Free)
            {
                if (!captured.Contains(name)) captured.Add(name);
            }
            return;
        }
        foreach (var child in IlNodes.Children(node)) Collect(child, captured);
    }

    private static bool IsDeclared(List<List<string>> scopes, string name)
    {
        foreach (var scope in scopes)
        {
            if (scope.Contains(name)) return true;
        }
        return false;
    }

    private static void Use(string name, List<List<string>> scopes, List<string> free)
    {
        if (!IsDeclared(scopes, name) && !free.Contains(name)) free.Add(name);
    }

    // The block is a scope. A loop declares its variables (one or two) in the scope of its body
    private static void VisitBlock(IlBlock block, string? declared1, string? declared2, List<List<string>> scopes, List<string> free)
    {
        var scope = new List<string>();
        if (declared1 != null) scope.Add(declared1);
        if (declared2 != null) scope.Add(declared2);
        scopes.Add(scope);
        foreach (var stat in block.Stats) Visit(stat, scopes, free);
        scopes.RemoveAt(scopes.Count - 1);
    }

    private static void Visit(object node, List<List<string>> scopes, List<string> free)
    {
        switch (node)
        {
            case IlVar variable:
                Use(variable.Name, scopes, free);
                return;
            case IlBlock block:
                VisitBlock(block, null, null, scopes, free);
                return;
            // A local is declared after its initial value is evaluated
            case IlLocal local:
                if (local.Init != null) Visit(local.Init, scopes, free);
                scopes[scopes.Count - 1].Add(local.Name);
                return;
            case IlMultiAssign multi:
                if (!multi.Declare) break;
                foreach (var value in multi.Values) Visit(value, scopes, free);
                foreach (var target in multi.Targets)
                {
                    if (target is IlVar declared) scopes[scopes.Count - 1].Add(declared.Name);
                    else Visit(target, scopes, free);
                }
                return;
            // Of the free names of a nested closure, those not declared here go outward
            case IlClosure nested:
                foreach (var name in nested.Free) Use(name, scopes, free);
                return;
            case IlNumericFor loop:
                Visit(loop.Start, scopes, free);
                Visit(loop.Limit, scopes, free);
                VisitBlock(loop.Body, loop.Var, null, scopes, free);
                return;
            case IlForeachList each:
                Visit(each.Coll, scopes, free);
                VisitBlock(each.Body, each.Var, null, scopes, free);
                return;
            case IlForeachDict each:
                Visit(each.Coll, scopes, free);
                VisitBlock(each.Body, each.Var, null, scopes, free);
                return;
            case IlForeachRunes each:
                Visit(each.Str, scopes, free);
                VisitBlock(each.Body, each.Var, null, scopes, free);
                return;
            case IlForPairs pairs:
                Visit(pairs.Coll, scopes, free);
                VisitBlock(pairs.Body, pairs.KVar, pairs.VVar, scopes, free);
                return;
            case IlIife iife:
                scopes.Add(new List<string>());
                foreach (var stat in iife.Stats) Visit(stat, scopes, free);
                scopes.RemoveAt(scopes.Count - 1);
                return;
        }
        foreach (var child in IlNodes.Children(node)) Visit(child, scopes, free);
    }
}
