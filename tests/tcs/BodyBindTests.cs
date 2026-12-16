using System.Text;
using Tcs;

namespace TinyCs.Tests;

// Binding one body (Binder.Bind) is a function of its site, the symbol table and the constants: it makes its own state, writes nothing but what it gives,
// and gives the same whatever was bound before it. So the bodies of a program bind in any order, a body binds alone to what it binds among the others,
// and binding it again gives it again. What it gives is compared as text: the hash of the tree, the names and the facts of its locals, its diagnostics,
// what it names of the host and of the libraries, what it refused, and what it gives the flow analysis
public class BodyBindTests
{
    private const string Valid = """
        using System;
        using System.Collections.Generic;
        using TinySystem.Linq;

        public enum Shade { Dark, Light = 4, Bright }

        public record Point(int X, int Y)
        {
            public int Sum { get; } = X + Y;
            public Func<int> Later { get; } = () => X * Y;
            public int Twice => Sum * 2;
        }

        public struct Cell
        {
            public int V;
            public void Bump() { V++; }
        }

        public class Store
        {
            public const int Limit = 3 * 4;
            public static int Count = Limit + Host.Size;
            private readonly List<int> _items = new List<int> { 1, 2, 3 };
            public int First = 1, Second = 2;
            private int _w;
            public int Wrapped
            {
                get { object o = _w; if (o is int a) return a; return 0; }
                set { object o = value; if (o is int a) _w = a; }
            }
            public Store(int seed) { _w = seed + Host.Width(); }
            public Store() : this(Limit) { }
            public int Total(int scale = Limit, Shade s = Shade.Light) => _items.Sum() * scale + (int)s;
            public static T Pick<T>(T a, T b, bool first) => first ? a : b;
            public bool TryHalf(int n, out int half) { half = n / 2; return n % 2 == 0; }
            public int Match(object o)
            {
                switch (o)
                {
                    case int a when a > 0: return a;
                    case string a: return a.Length;
                }
                return o is Point { X: var x } ? x : -1;
            }
            public int Closures()
            {
                int k = 0;
                Action bump = () => k++;
                bump();
                Func<int, int> add = x => x + k;
                var cell = new Cell();
                cell.Bump();
                if (TryHalf(10, out var h)) k += h;
                var pair = (k, "k");
                return add(cell.V) + _items.Where(i => i > pair.Item1).Count();
            }
        }

        public static class Program
        {
            public static void Main()
            {
                var s = new Store();
                Console.WriteLine(s.Total() + s.Match(new Point(1, 2)) + s.Closures() + Store.Pick(1, 2, true));
                Console.WriteLine($"{Shade.Bright} {s.Wrapped} {new Point(3, 4).Later()}");
            }
        }
        """;

    private const string Wrong = """
        using System;

        public class Bad
        {
            public int Field = Missing + 1;
            public int NoReturn(int x) { if (x > 0) return 1; }
            public int Unassigned() { int y; return y; }
            public int Mistyped() { string s = 1; return s; }
            public void NeverSet(out int x) { }
            public int Wide() { var t = (1, 2, 3, 4, 5, 6, 7, 8); return t.Item1; }
            public int Lambda() { Func<int, int> f = x => { if (x > 0) return 1; }; return f(1); }
            public void Twice(out int a, out int b) { a = 1; b = 2; }
            public void Aliased() { int z; Twice(out z, out z); }
        }

        int top = 1;
        Console.WriteLine(top);
        """;

    private const string Host = """
        public static class Host
        {
            public static int Size = 4;
            public static int Width() => 0;
        }
        """;

    // A compile of the program with the host's declarations, which keeps what it declared and the binder it bound with
    private static Session Compiled(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        inputs.Reference(Host);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        session.Compile();
        return session;
    }

    // The sites of the compile: the program's, those of the libraries it uses, those of the host
    private static List<BodySite> Sites(Binder binder, HashSet<SourceFile> usedLibraries)
    {
        var sites = binder.ProgramSites();
        sites.AddRange(binder.LibrarySites(usedLibraries));
        sites.AddRange(binder.HostSites());
        return sites;
    }

    // What names a site in any compile of the same files: its kind, and the identity of its member or the file of its top-level statements
    private static string Key(BodySite site) => site.Kind + " " + (site.Member != null ? site.Member.Id!.Hash.Key() + " " + site.Member.Name : "file " + site.File);

    // A binder of the same files that has bound no body: the files as parsed, declared again in a symbol table of their own, and their constants worked out again
    private static Binder Fresh(Compilation compiled)
    {
        var symbols = new SymbolTable();
        var types = new TypeTable();
        types.Reset(symbols.TypesByFullName);
        var c = new Compilation(new List<SyntaxFile>(compiled.Syntax), symbols, types, new Identity());
        var reports = new CompileReports();
        var declare = Reports.Of(c);
        new Declarer(c, declare).DeclareAll();
        reports.Add(c, declare.Taken());
        var bodies = new Bodies();
        var consts = Session.Constants(c, bodies, reports);
        return new Binder(c, consts, bodies.Defaults);
    }

    private static string Print(BodyBind bound)
    {
        var sb = new StringBuilder();
        sb.Append(Key(bound.Site)).Append('\n');
        var body = bound.Body;
        if (body == null) sb.Append("no body\n");
        else
        {
            sb.Append("tree ").Append(body.Block != null ? body.Bound().Key() : "none").Append(" temps ").Append(body.Temps).Append(" at ").Append(body.Where).Append('+').Append(body.Start)
                .Append(" const ").Append(body.Const?.ToString() ?? "-").Append(" collects ").Append(body.Collects).Append('\n');
            foreach (var l in body.Locals) Local(sb, l);
            foreach (var f in body.Lambdas)
            {
                sb.Append(" lambda ").Append(f.Ordinal).Append(" in ").Append(f.Outer?.Ordinal ?? -1).Append('\n');
                foreach (var l in f.Locals) Local(sb, l);
            }
            foreach (var e in body.EntryReferences) sb.Append(" entry ").Append(e.Main.Name).Append('@').Append(e.Pos).Append('\n');
            if (body.Reads != null)
            {
                foreach (var s in body.Reads) sb.Append(" reads ").Append(s.Name).Append('\n');
            }
        }
        if (bound.Params != null)
        {
            foreach (var p in bound.Params) Local(sb, p);
        }
        foreach (var d in bound.Reports.Diags.Items) sb.Append(" diag ").Append(d).Append('\n');
        foreach (var u in bound.Reports.HostUses)
        {
            sb.Append(" host ").Append(u.At).Append('+').Append(u.Offset).Append('/').Append(u.Depth).Append(' ')
                .Append(u.Sym != null ? u.Sym.Name : u.Type!.FullDisplay()).Append('\n');
        }
        foreach (var f in bound.Reports.Libraries.Order()) sb.Append(" library ").Append(f).Append('\n');
        foreach (var r in bound.Refused) sb.Append(" refused ").Append(r.Remark).Append(' ').Append(r.At).Append('+').Append(r.Start).Append('-').Append(r.End).Append(r.Failed ? " failed" : "").Append('\n');
        if (bound.Analyzed != null) sb.Append(" flow ").Append(bound.Analyzed.Giving).Append(" of ").Append(bound.Analyzed.At).Append('+').Append(bound.Analyzed.Offset).Append('\n');
        if (bound.Returns != null) sb.Append(" returns ").Append(bound.Returns.FullDisplay()).Append('\n');
        return sb.ToString();
    }

    private static void Local(StringBuilder sb, LocalSym l)
    {
        sb.Append("  local ").Append(l.Name).Append('/').Append(l.IlName).Append(' ').Append(l.Type.FullDisplay()).Append(" #").Append(l.Ordinal)
            .Append(l.IsParam ? " param" : "").Append(l.Captured ? " captured" : "").Append(l.CapturedAndWritten ? " captured-written" : "")
            .Append(l.WrittenAfterInit ? " written" : "").Append(l.Tracked ? " tracked" : "").Append('\n');
    }

    private static List<T> Shuffled<T>(List<T> items, int seed)
    {
        var r = new List<T>(items);
        var random = new Random(seed);
        for (int i = r.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (r[i], r[j]) = (r[j], r[i]);
        }
        return r;
    }

    [Theory]
    [InlineData(Valid)]
    [InlineData(Wrong)]
    public void EveryBody_BindsTheSame_InAnyOrder_AgainAndAlone(string program)
    {
        var session = Compiled(program);
        var c = session.Declarations!;
        var reported = session.Gathered!;
        var binder = session.Binder!;
        var sites = Sites(binder, reported.UsedLibraries);
        Assert.True(sites.Count > 8, "sites: " + sites.Count);
        int diags = reported.Diags.Items.Count, uses = reported.HostUses.Count, libraries = reported.UsedLibraries.Count;
        var inOrder = new Dictionary<string, string>();
        foreach (var site in sites)
        {
            var bound = binder.Bind(site);
            inOrder[Key(site)] = Print(bound);
            // The compile kept the body this site gave
            var kept = Kept(session.Bodies!, site);
            Assert.Equal(kept?.Block != null ? kept.Bound().Key() : null, bound.Body?.Block != null ? bound.Body.Bound().Key() : null);
        }
        // Binding wrote nothing of the compile
        Assert.Equal(diags, reported.Diags.Items.Count);
        Assert.Equal(uses, reported.HostUses.Count);
        Assert.Equal(libraries, reported.UsedLibraries.Count);
        // In another order, and each site again
        foreach (var site in Shuffled(sites, 1168)) Assert.Equal(inOrder[Key(site)], Print(binder.Bind(site)));
        // Each site alone: a binder of the same files that has bound nothing before it
        foreach (var site in sites)
        {
            var fresh = Fresh(c);
            var same = Sites(fresh, reported.UsedLibraries).Single(s => Key(s) == Key(site));
            Assert.Equal(inOrder[Key(site)], Print(fresh.Bind(same)));
        }
    }

    // tcs itself: every body in order, in another order and again, and a spread of them (one in every 300, of each kind of site) each alone,
    // by a binder of the same files that has bound nothing before it
    [Fact]
    public void EveryBodyOfTcs_BindsTheSame_InAnyOrder_AndAgain_AndASpreadOfThemAlone()
    {
        var inputs = new TcsInputs();
        inputs.ReferenceFile(Path.Combine(TestRepo.Root, "src/tcs/Api/TcsFiles.cs"));
        inputs.ReferenceFile(Path.Combine(TestRepo.Root, "src/tcs/Cli/CliProcess.cs"));
        foreach (var dir in new[] { "Compiler", "CBackend", "VmBackend", "Api", "Cli" })
        {
            foreach (var f in Directory.GetFiles(Path.Combine(TestRepo.Root, "src/tcs", dir), "*.cs").Order(StringComparer.Ordinal))
            {
                if (f.EndsWith("TcsFiles.cs") || f.EndsWith("CliProcess.cs")) continue;
                inputs.SourceFile(f);
            }
        }
        var session = TcsCompile.IlSession(inputs);
        session.KeepDeclarations = true;
        Assert.True(session.Compile().Ok);
        var c = session.Declarations!;
        var reported = session.Gathered!;
        var binder = session.Binder!;
        var sites = Sites(binder, reported.UsedLibraries);
        Assert.True(sites.Count > 3000, "sites: " + sites.Count);
        var inOrder = new Dictionary<string, string>();
        foreach (var site in sites) inOrder[Key(site)] = Print(binder.Bind(site));
        foreach (var site in Shuffled(sites, 24)) Assert.Equal(inOrder[Key(site)], Print(binder.Bind(site)));
        var alone = sites.Where((s, i) => i % 300 == 0).ToList();
        foreach (var kind in sites.Select(s => s.Kind).Distinct().Order()) alone.Add(sites.Last(s => s.Kind == kind));
        foreach (var site in alone)
        {
            var fresh = Fresh(c);
            var same = Sites(fresh, reported.UsedLibraries).Single(s => Key(s) == Key(site));
            Assert.Equal(inOrder[Key(site)], Print(fresh.Bind(same)));
        }
    }

    // The body the compile kept for a site
    private static BoundBody? Kept(Bodies bodies, BodySite site)
    {
        var m = site.Member;
        switch (site.Kind)
        {
            case SiteKind.Initial:
            case SiteKind.HostInitial:
                return bodies.Initial(m!);
            case SiteKind.Getter:
                return bodies.Getter(m!);
            case SiteKind.Setter:
                return bodies.Setter(m!);
            case SiteKind.TopLevel:
                return bodies.TopLevel;
        }
        return bodies.Body(m!);
    }
}
