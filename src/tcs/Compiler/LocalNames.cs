using System.Collections.Generic;

namespace Tcs;

// IL names (IlName) of local bindings (local variables / parameters / foreach variables / pattern designations / lambda parameters).
// The binder gives them when everything is bound: locals maps each declaration (by its first token) to the local it declares.
// A local keeps its C# name: IL names types by their paths and the receiver and the locals the compiler makes by names no identifier has (Names).
// Pattern designations of one name in one member are forward-declared together, so each after the first gets `_2`, `_3`, ... that no identifier of the member has
public static class LocalNames
{
    // Assigns local names for all members of the file (including nested types) and for top-level statements.
    // patterns are the declarations that are pattern designations. Most members have no two designations of one name: those keep every name, and only the others
    // are walked for the order of their designations
    public static void AssignUnit(SyntaxFile file, Dictionary<int, LocalSym> locals, HashSet<int> patterns)
    {
        var firsts = new List<int>();
        foreach (var kv in locals) firsts.Add(kv.Key);
        firsts.Sort((x, y) => x - y);
        var root = file.Root;
        if (root.Members != null)
        {
            foreach (var m in root.Members) AssignMember(file, m, locals, patterns, firsts);
        }
        if (root.Statements != null && root.Statements.Count > 0)
        {
            // The scope of top-level statements is the whole compilation unit
            var inScope = new List<int>();
            foreach (var st in root.Statements) Within(firsts, st, inScope);
            if (inScope.Count == 0) return;
            if (!RenamesAny(inScope, locals, patterns)) return;
            var collector = new DeclCollector(locals);
            foreach (var st in root.Statements) collector.Collect(st);
            Assign(file, root, collector.Decls, locals);
        }
    }

    private static void AssignMember(SyntaxFile file, MemberSyntax m, Dictionary<int, LocalSym> locals, HashSet<int> patterns, List<int> firsts)
    {
        if (m is NamespaceSyntax ns)
        {
            if (ns.Members != null)
            {
                foreach (var x in ns.Members) AssignMember(file, x, locals, patterns, firsts);
            }
            return;
        }
        if (m is TypeDeclSyntax t)
        {
            // Positional parameters of a record are members (not handled here)
            if (t.Members != null)
            {
                foreach (var x in t.Members) AssignMember(file, x, locals, patterns, firsts);
            }
            return;
        }
        if (m is EnumMemberSyntax) return;
        var inScope = new List<int>();
        Within(firsts, m, inScope);
        if (inScope.Count == 0 || !RenamesAny(inScope, locals, patterns)) return;
        var collector = new DeclCollector(locals);
        collector.Collect(m);
        Assign(file, m, collector.Decls, locals);
    }

    // The declarations (by first token, of the sorted firsts) inside the tokens of scope
    private static void Within(List<int> firsts, Syntax scope, List<int> into)
    {
        int lo = 0;
        int hi = firsts.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (firsts[mid] < scope.First) lo = mid + 1;
            else hi = mid;
        }
        for (int i = lo; i < firsts.Count && firsts[i] <= scope.Last; i++) into.Add(firsts[i]);
    }

    // Gives each declaration of a scope its own name, and whether two of its pattern designations have one name (then Assign renames them, in the order of the tree)
    private static bool RenamesAny(List<int> inScope, Dictionary<int, LocalSym> locals, HashSet<int> patterns)
    {
        var names = new HashSet<string>();
        bool twice = false;
        foreach (var first in inScope)
        {
            var l = locals[first];
            l.IlName = l.Name;
            if (patterns.Contains(first) && !names.Add(l.Name)) twice = true;
        }
        return twice;
    }

    // The declarations whose locals are named here (a target of a foreach deconstruction keeps the name its local is made with)
    private static bool IsDeclaration(Syntax n) => n is ParamSyntax || n is VarDeclaratorSyntax || n is ForeachSyntax || IsPattern(n);

    private static bool IsPattern(Syntax n) => n is DeclPatternSyntax || n is VarPatternSyntax || n is PropertyPatternSyntax;

    // What a walk of a member collects. The walk gives each child to one delegate made once, so it makes no object per node
    private sealed class DeclCollector
    {
        public readonly List<Syntax> Decls = new List<Syntax>();
        private readonly Dictionary<int, LocalSym> _locals;
        private readonly System.Action<Syntax> _collect;

        public DeclCollector(Dictionary<int, LocalSym> locals)
        {
            _locals = locals;
            _collect = c => Collect(c);
        }

        // The declarations of a member that declare a local, each before what it contains.
        // Of two pattern designations of one name the one found first keeps the name (Assign), so this order is part of the output, and it does not follow the source everywhere:
        // a do loop gives its condition before its body, a for loop its condition and body before its initializers and updates, a deconstruction its value before its targets,
        // an object creation its initializer before its arguments, and a constructor its body before its initializer.
        // Every other node gives its children in the order of its fields
        public void Collect(Syntax n)
        {
            if (IsDeclaration(n) && _locals.ContainsKey(n.First)) Decls.Add(n);
            if (n is TypeDeclSyntax) return;
            switch (n)
            {
                case DoSyntax loop:
                    Collect(loop.Cond);
                    Collect(loop.Body);
                    return;
                case ForSyntax forLoop:
                    if (forLoop.Cond != null) Collect(forLoop.Cond);
                    Collect(forLoop.Body);
                    if (forLoop.Init != null)
                    {
                        foreach (var x in forLoop.Init) Collect(x);
                    }
                    if (forLoop.Updates != null)
                    {
                        foreach (var x in forLoop.Updates) Collect(x);
                    }
                    return;
                case DeconstructSyntax deconstruct:
                    if (deconstruct.Value != null) Collect(deconstruct.Value);
                    if (deconstruct.Targets != null)
                    {
                        foreach (var x in deconstruct.Targets) Collect(x);
                    }
                    return;
                case NewSyntax creation:
                    if (creation.Type != null) Collect(creation.Type);
                    if (creation.Init != null) Collect(creation.Init);
                    if (creation.Args != null)
                    {
                        foreach (var x in creation.Args) Collect(x);
                    }
                    return;
                case CtorSyntax ctor:
                    if (ctor.Body != null) Collect(ctor.Body);
                    if (ctor.Init != null) Collect(ctor.Init);
                    if (ctor.Params != null)
                    {
                        foreach (var x in ctor.Params) Collect(x);
                    }
                    return;
            }
            SyntaxNodes.Each(n, _collect);
        }
    }

    private static void Assign(SyntaxFile file, Syntax scope, List<Syntax> decls, Dictionary<int, LocalSym> locals)
    {
        HashSet<string>? taken = null;
        foreach (var d in decls) locals[d.First].IlName = locals[d.First].Name;
        // Pattern designations are forward-declared before the switch or if, so designations with the same name in the same member
        // (`case A x: ... case B x:`) get different names (the C backend looks up locals by name; T283)
        var patternNames = new List<string>();
        foreach (var d in decls)
        {
            if (!IsPattern(d)) continue;
            var l = locals[d.First];
            if (!patternNames.Contains(l.IlName))
            {
                patternNames.Add(l.IlName);
                continue;
            }
            if (taken == null)
            {
                taken = new HashSet<string>();
                CollectIdentifiers(file, scope, taken);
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

    // The spellings written in scope that a renamed designation avoids: the identifiers, the keywords, and the parts between dots of the format of an interpolation hole
    private static void CollectIdentifiers(SyntaxFile file, Syntax scope, HashSet<string> into)
    {
        var tokens = file.Tokens;
        for (int i = scope.First; i <= scope.Last; i++)
        {
            var kind = tokens.Kind[i];
            if (kind == TokenKind.Ident || kind == TokenKind.Keyword) into.Add(tokens.Text[i]);
            else if (kind == TokenKind.InterpFormat)
            {
                foreach (var part in tokens.Text[i].Split('.')) into.Add(part);
            }
        }
    }
}
