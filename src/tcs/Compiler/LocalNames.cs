using System.Collections.Generic;

namespace Tcs;

// IL names (IlName) of local bindings (local variables / parameters / foreach variables / pattern designations / lambda parameters).
// The bind of a body gives them when the body is bound: locals maps each declaration of the body (by its first token) to the local it declares.
// A local keeps its C# name: IL names types by their paths and the receiver and the locals the compiler makes by names no identifier has (Names).
// Pattern designations of one name in one site are forward-declared together, so each after the first gets `_2`, `_3`, ... that no identifier written in the site has.
// The names are of the tokens of the site alone (SiteTokens): the session keeps a bind while those tokens are the same, and a name made of other text would differ
// from the one a fresh compile gives
public static class LocalNames
{
    // Assigns the names of the locals of the site written in site: the member, or the top-level statements of its file.
    // patterns are the declarations that are pattern designations. Most bodies have no two designations of one name: those keep every name, and only the others
    // are walked for the order of their designations
    public static void AssignBody(SiteTokens site, Dictionary<int, LocalSym> locals, HashSet<int> patterns)
    {
        var firsts = new List<int>();
        foreach (var kv in locals) firsts.Add(kv.Key);
        if (firsts.Count == 0 || !RenamesAny(firsts, locals, patterns)) return;
        var collector = new DeclCollector(locals);
        if (site.Member != null) collector.Collect(site.Member);
        else
        {
            foreach (var st in site.File.Root.Statements!) collector.Collect(st);
        }
        Assign(site, collector.Decls, locals);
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

    private static void Assign(SiteTokens site, List<Syntax> decls, Dictionary<int, LocalSym> locals)
    {
        HashSet<string>? taken = null;
        foreach (var d in decls) locals[d.First].IlName = locals[d.First].Name;
        // Pattern designations are forward-declared before the switch or if, so designations with the same name in the same body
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
                CollectIdentifiers(site, taken);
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

    // The spellings written in the site that a renamed designation avoids: the identifiers, the keywords, and the parts between dots of the format of an interpolation hole
    private static void CollectIdentifiers(SiteTokens site, HashSet<string> into)
    {
        var tokens = site.File.Tokens;
        for (int i = site.First; i <= site.Last; i++)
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
