using System.Collections.Generic;

namespace Tcs;

// IL names (IlName) of local bindings (local variables / parameters / foreach variables / pattern designations / lambda parameters).
// The binder gives them when everything is bound: locals maps the syntax of each declaration to the local it declares.
// A local keeps its C# name: IL names types by their paths and the receiver and the locals the compiler makes by names no identifier has (Names).
// Pattern designations of one name in one member are forward-declared together, so each after the first gets `_2`, `_3`, ... that no identifier of the member has
public static class LocalNames
{
    // Assigns local names for all members of the unit (including nested types) and for top-level statements
    public static void AssignUnit(Node unit, Dictionary<Node, LocalSym> locals)
    {
        if (unit.List != null)
        {
            foreach (var m in unit.List) AssignMember(m, locals);
        }
        if (unit.List2 != null && unit.List2.Count > 0)
        {
            // The scope of top-level statements is the whole compilation unit
            var decls = new List<Node>();
            foreach (var st in unit.List2) CollectDecls(st, decls, locals);
            Assign(unit, decls, locals);
        }
    }

    private static void AssignMember(Node m, Dictionary<Node, LocalSym> locals)
    {
        switch (m.Kind)
        {
            case NodeKind.Namespace:
            case NodeKind.TypeDecl:
                if (m.Kind == NodeKind.TypeDecl && m.A != null)
                {
                    // Positional parameters of a record are members (not handled here)
                }
                if (m.List != null)
                {
                    foreach (var x in m.List) AssignMember(x, locals);
                }
                return;
            case NodeKind.Using:
            case NodeKind.EnumMember:
                return;
        }
        var decls = new List<Node>();
        CollectDecls(m, decls, locals);
        if (decls.Count > 0) Assign(m, decls, locals);
    }

    // The declarations of a member that declare a local, in the order they are written in the tree
    private static void CollectDecls(Node n, List<Node> into, Dictionary<Node, LocalSym> locals)
    {
        switch (n.Kind)
        {
            case NodeKind.Param:
            case NodeKind.VarDeclarator:
            case NodeKind.Foreach:
            case NodeKind.PatDecl:
            case NodeKind.PatVar:
            case NodeKind.PatProp:
                if (locals.ContainsKey(n)) into.Add(n);
                break;
        }
        if (n.Kind == NodeKind.TypeDecl) return;
        if (n.A != null) CollectDecls(n.A, into, locals);
        if (n.B != null) CollectDecls(n.B, into, locals);
        if (n.C != null) CollectDecls(n.C, into, locals);
        if (n.D != null) CollectDecls(n.D, into, locals);
        if (n.List != null)
        {
            foreach (var x in n.List) CollectDecls(x, into, locals);
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2) CollectDecls(x, into, locals);
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3) CollectDecls(x, into, locals);
        }
    }

    private static void Assign(Node scope, List<Node> decls, Dictionary<Node, LocalSym> locals)
    {
        HashSet<string>? taken = null;
        foreach (var d in decls) locals[d].IlName = locals[d].Name;
        // Pattern designations are forward-declared before the switch or if, so designations with the same name in the same member
        // (`case A x: ... case B x:`) get different names (the C backend looks up locals by name; T283)
        var patternNames = new List<string>();
        foreach (var d in decls)
        {
            if (d.Kind != NodeKind.PatDecl && d.Kind != NodeKind.PatVar && d.Kind != NodeKind.PatProp) continue;
            var l = locals[d];
            if (!patternNames.Contains(l.IlName))
            {
                patternNames.Add(l.IlName);
                continue;
            }
            if (taken == null)
            {
                taken = new HashSet<string>();
                CollectIdentifiers(scope, taken);
            }
            int n = 2;
            var name = l.IlName + "_" + n;
            while (taken.Contains(name) || patternNames.Contains(name))
            {
                n++;
                name = l.IlName + "_" + n;
            }
            taken.Add(name);
            patternNames.Add(name);
            l.IlName = name;
        }
    }

    // Spellings of identifiers in scope
    private static void CollectIdentifiers(Node n, HashSet<string> into)
    {
        switch (n.Kind)
        {
            case NodeKind.StringLit:
            case NodeKind.CharLit:
            case NodeKind.IntLit:
            case NodeKind.FloatLit:
            case NodeKind.InterpString:
                break;
            case NodeKind.Binary:
            case NodeKind.Unary:
            case NodeKind.Assign:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
            case NodeKind.PatRel:
                break;
            default:
                if (n.Text != "")
                {
                    foreach (var part in n.Text.Split('.')) into.Add(part);
                }
                break;
        }
        if (n.A != null) CollectIdentifiers(n.A, into);
        if (n.B != null) CollectIdentifiers(n.B, into);
        if (n.C != null) CollectIdentifiers(n.C, into);
        if (n.D != null) CollectIdentifiers(n.D, into);
        if (n.List != null)
        {
            foreach (var x in n.List) CollectIdentifiers(x, into);
        }
        if (n.List2 != null)
        {
            foreach (var x in n.List2) CollectIdentifiers(x, into);
        }
        if (n.List3 != null)
        {
            foreach (var x in n.List3) CollectIdentifiers(x, into);
        }
        if (n.Kind == NodeKind.InterpString && n.List != null)
        {
            foreach (var x in n.List)
            {
                if (x.Kind == NodeKind.InterpHole && x.A != null) CollectIdentifiers(x.A, into);
            }
        }
    }
}
