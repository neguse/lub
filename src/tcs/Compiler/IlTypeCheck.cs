using System.Collections.Generic;

namespace Tcs;

/// <summary>export した IL の値の式と local がすべて型を持つことの検査。型を持たなくてよい式は、行き先が型を決める null の literal (と、それを包む括弧) だけ。local の型は宣言か初期値が持つ。</summary>
public static class IlTypeCheck
{
    /// <summary>型を持たない式と local の説明。全部が型を持てば空。</summary>
    public static List<string> Untyped(ExportResult program)
    {
        var found = new List<string>();
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) Walk(f.Init, c.Name + "." + f.Name, found);
            foreach (var m in c.Methods) WalkMethod(m, c.Name, found);
            foreach (var ctor in c.Ctors) WalkCtor(ctor, c.Name, found);
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) Walk(f.Init, s.Name + "." + f.Name, found);
            foreach (var f in s.StaticFields) Walk(f.Init, s.Name + "." + f.Name, found);
            foreach (var m in s.Methods) WalkMethod(m, s.Name, found);
            foreach (var ctor in s.Ctors) WalkCtor(ctor, s.Name, found);
        }
        Walk(program.TopLevel, "top level", found);
        return found;
    }

    private static void WalkMethod(ExMethod m, string owner, List<string> found)
    {
        string where = owner + "." + m.Name;
        Walk(m.Body, where, found);
        foreach (var d in m.ParameterDefaults) Walk(d, where, found);
    }

    private static void WalkCtor(ExCtor ctor, string owner, List<string> found)
    {
        string where = owner + "." + ctor.Name;
        Walk(ctor.Body, where, found);
        foreach (var a in ctor.BaseArgs) Walk(a, where, found);
        foreach (var d in ctor.ParameterDefaults) Walk(d, where, found);
    }

    private static void Walk(object? node, string where, List<string> found)
    {
        if (node == null) return;
        if (node is IlExpr e && e.Ty == null && !TakesItsTypeFromItsPlace(e))
            found.Add(where + ": " + IlNodes.Name(e) + " has no type: " + IlNodes.Dump(e));
        // A local takes its type from its declaration or from its initial value. `_` with neither is a discard
        if (node is IlLocal local && local.Type == null && (local.Init == null ? local.Name != "_" : local.Init.Ty == null))
            found.Add(where + ": local " + local.Name + " has no type");
        foreach (var child in IlNodes.Children(node)) Walk(child, where, found);
    }

    // null has no type of its own: the place it goes to gives it one
    private static bool TakesItsTypeFromItsPlace(IlExpr e)
    {
        if (e is IlParen p) return TakesItsTypeFromItsPlace(p.E);
        return IlLiterals.IsNull(e);
    }
}
