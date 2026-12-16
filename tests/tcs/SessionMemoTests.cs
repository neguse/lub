using System.Text;
using Tcs;

namespace TinyCs.Tests;

// A session keeps what Declare, the constants pass, the bind of each site and the lowering of each body gave, and a later compile reads them while the tokens they were
// made from are the same.
// What it gives is what a compile of the same files in a new session gives: the bound bodies, the diagnostics at their positions in the edited files, the IL, the
// VM module and the C. The edits are of the kinds a host sends: a body that keeps its length, one that moves every body after it, whitespace in a body and between members,
// a preprocessor directive, a signature, a file added and removed
public class SessionMemoTests
{
    // An edit of the inputs: the files a compile reads after it, as (path, text, role)
    private sealed record Input(string Path, string Text, int Role);

    // ---- tcs itself ----

    private static List<Input> Tcs()
    {
        var r = new List<Input>
        {
            new Input("src/tcs/Api/TcsFiles.cs", File.ReadAllText(Path.Combine(TestRepo.Root, "src/tcs/Api/TcsFiles.cs")), 1),
            new Input("src/tcs/Cli/CliProcess.cs", File.ReadAllText(Path.Combine(TestRepo.Root, "src/tcs/Cli/CliProcess.cs")), 1),
        };
        foreach (var dir in new[] { "Compiler", "CBackend", "VmBackend", "Api", "Cli" })
        {
            foreach (var f in Directory.GetFiles(Path.Combine(TestRepo.Root, "src/tcs", dir), "*.cs").Order(StringComparer.Ordinal))
            {
                if (f.EndsWith("TcsFiles.cs") || f.EndsWith("CliProcess.cs")) continue;
                r.Add(new Input(Path.GetRelativePath(TestRepo.Root, f).Replace('\\', '/'), File.ReadAllText(f), 0));
            }
        }
        return r;
    }

    // The files with the text of the file path edited by edit
    private static List<Input> Edited(List<Input> files, string path, Func<string, string> edit)
    {
        var r = new List<Input>();
        foreach (var f in files) r.Add(f.Path == path ? f with { Text = edit(f.Text) } : f);
        Assert.NotEqual(files.Single(f => f.Path == path).Text, r.Single(f => f.Path == path).Text);
        return r;
    }

    // The index in text of the character at a byte offset of its UTF-8 (where a token is)
    private static int Chars(string text, int offset) => Encoding.UTF8.GetCharCount(Encoding.UTF8.GetBytes(text), 0, offset);

    // The first body of a method of the file (skip: how many to pass over): where its block starts, and where it ends (after the closing brace)
    private static (int Start, int End) FirstBody(string text, int skip = 0)
    {
        var file = Parser.Parse(new SourceFile("x.cs", text, SourceRole.User));
        int seen = 0;
        foreach (var d in file.Decls)
        {
            if (d is MethodSyntax m && m.Body != null && m.Body.Block != null && m.Body.Block.Stmts != null && m.Body.Block.Stmts.Count > 0)
            {
                if (seen++ < skip) continue;
                return (Chars(text, file.Tokens.Start[m.Body.Block.First]), Chars(text, file.Tokens.End[m.Body.Block.Last]));
            }
        }
        throw new InvalidOperationException("no body");
    }

    // The first digit of a number in the first body that has one, made another digit: the body keeps its length
    private static string DigitInABody(string text)
    {
        for (int skip = 0; ; skip++)
        {
            var (start, end) = FirstBody(text, skip);
            for (int i = start; i < end; i++)
            {
                if (!char.IsAsciiDigit(text[i]) || char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_' || text[i - 1] == '.' || char.IsLetter(text[i + 1])) continue;
                return text.Substring(0, i) + (text[i] == '1' ? "2" : "1") + text.Substring(i + 1);
            }
        }
    }

    // An empty statement at the start of the first body, which moves every body after it
    private static string LongerBody(string text)
    {
        var (start, _) = FirstBody(text);
        return text.Substring(0, start + 1) + " { } " + text.Substring(start + 1);
    }

    // A blank line and a comment in the first body, and a blank line before the first member after it
    private static string Whitespace(string text)
    {
        var (start, end) = FirstBody(text);
        return text.Substring(0, start + 1) + "\n        // a note\n" + text.Substring(start + 1, end - start - 1) + "\n" + text.Substring(end);
    }

    // A local declared at the start of the first body, written in a branch of `#if TCS_EDIT`, which nothing defines: trivia
    private static string Inactive(string text)
    {
        var (start, _) = FirstBody(text);
        return text.Substring(0, start + 1) + "\n#if TCS_EDIT\n        int tcsEdit = 0;\n#endif\n" + text.Substring(start + 1);
    }

    // `#define TCS_EDIT` where the file starts: the branch Inactive wrote is read, and the body it is in declares one more local
    private static string Defined(string text) => (text.StartsWith('\uFEFF') ? "\uFEFF" : "") + "#define TCS_EDIT\n" + text.TrimStart('\uFEFF');

    // The define taken back with `#undef`: the branch is trivia again
    private static string Undefined(string text) => text.Replace("#define TCS_EDIT\n", "#undef TCS_EDIT\n");

    // A static field in the first class: a signature
    private static string Signature(string text)
    {
        int at = text.IndexOf("class ", StringComparison.Ordinal);
        int brace = text.IndexOf('{', at);
        return text.Substring(0, brace + 1) + " static int AddedField; " + text.Substring(brace + 1);
    }

    // The C of an export, in the form of a library (every class, no entry)
    private static string CText(ExportResult export)
    {
        var runtime = new Dictionary<string, string>();
        foreach (var name in TcsC.CEmitter.RuntimeFileNames()) runtime[name] = TcsFiles.Shipped("runtime/" + name)!;
        var c = new TcsC.CEmitter(export, false, runtime);
        if (!c.Begin("", true)) return "fail " + c.Fail.Error;
        while (!c.StepMethods())
        {
        }
        var text = c.Finish();
        return c.Fail.Failed ? "fail " + c.Fail.Error : text;
    }

    // What a compile gives, as text: the diagnostics where they are, every bound body (the hash of its tree, where it is, its locals), the IL, the VM module and the C
    private static string Compiled(Session session)
    {
        var result = session.Compile();
        var sb = new StringBuilder();
        foreach (var d in result.Diagnostics) sb.Append(d).Append('\n');
        var bodies = session.Bodies!;
        foreach (var kv in bodies.Of.Concat(bodies.Getters).Concat(bodies.Setters).Concat(bodies.Initials).OrderBy(kv => kv.Key.Id?.Hash.Key() ?? kv.Key.Name, StringComparer.Ordinal))
        {
            var b = kv.Value;
            var at = session.Declarations!.File(b.Where);
            sb.Append(kv.Key.Id?.Hash.Key()).Append(' ').Append(kv.Key.Name).Append(' ').Append(b.Block != null ? b.Bound().Key() : "none").Append(" at ")
                .Append(at?.Path).Append(':').Append(at != null ? session.Declarations.Pos(b.Where, b.Start, 0) : 0)
                .Append(' ').Append(string.Join(",", b.Locals.Select(l => l.IlName + ":" + l.Type.Id.Key()))).Append('\n');
        }
        if (bodies.TopLevel != null) sb.Append("top level ").Append(bodies.TopLevel.Block != null ? bodies.TopLevel.Bound().Key() : "none").Append('\n');
        if (result.Export != null && result.Ok)
        {
            sb.Append("il ").Append(TcsToVm.IlText(result.Export)).Append('\n');
            var fail = new TcsC.CFail();
            var module = TcsVm.VmEmitter.Emit(result.Export, "", new List<string>(), new List<string>(), fail);
            sb.Append("module ").Append(fail.Failed ? "fail " + fail.Error : string.Join(",", module)).Append('\n');
            sb.Append("c ").Append(CText(result.Export)).Append('\n');
        }
        return sb.ToString();
    }

    // A session with the library shipped with tcs; the files set into it come after the library, so a session that adds a file has it where a new one has it
    private static Session NewSession()
    {
        var session = new Session("") { ExportOnly = true, KeepDeclarations = true };
        TcsInputs.AddReferences(session, new List<string>());
        return session;
    }

    // The files set into a session: those not in files are removed
    private static void Set(Session session, List<Input> before, List<Input> files)
    {
        foreach (var f in before)
        {
            if (!files.Any(x => x.Path == f.Path)) session.Remove(f.Path);
        }
        foreach (var f in files)
        {
            if (f.Role == 1) session.SetReference(f.Path, f.Text);
            else session.SetSource(f.Path, f.Text);
        }
    }

    // Each step compiled in turn in one session gives what a compile of the step in a new session gives
    private static Session Chain(params List<Input>[] steps)
    {
        var warm = NewSession();
        Set(warm, new List<Input>(), steps[0]);
        Compiled(warm);
        for (int i = 1; i < steps.Length; i++)
        {
            Set(warm, steps[i - 1], steps[i]);
            var again = Compiled(warm);
            var cold = NewSession();
            Set(cold, new List<Input>(), steps[i]);
            Assert.Equal(Compiled(cold), again);
        }
        return warm;
    }

    // A blank line after the first body: no text of a site changes, and every site after it moves
    private static string BlankLine(string text)
    {
        var (_, end) = FirstBody(text);
        return text.Substring(0, end) + "\n" + text.Substring(end);
    }

    [Fact]
    public void CompilingAfterEdits_GivesWhatAFreshCompileGives()
    {
        // tcs itself, with one edit after another: a file added with a broken body whose error is where it is, with whitespace in another file;
        // then the file removed, the whitespace taken back, and a signature edited
        var tcs = Tcs();
        var digit = Edited(tcs, "src/tcs/Compiler/Order.cs", DigitInABody);
        var longer = Edited(digit, "src/tcs/Compiler/Parser.cs", LongerBody);
        var added = new List<Input>(Edited(longer, "src/tcs/Compiler/Lexer.cs", Whitespace))
        {
            new Input("src/tcs/Added.cs", "public static class Added\n{\n    public static int Run() { int x = \"s\"; return x; }\n}\n", 0)
        };
        var signature = Edited(longer, "src/tcs/Compiler/Hash.cs", Signature);
        Chain(tcs, digit, longer, added, signature);
        // The value of a constant, of a field's initializer and of a parameter's default, each read by a body that is not edited
        const string values = """
            public static class K
            {
                public const int N = 3;
                public static int F = 5;
                public static int Add(int a, int b = 7) { return a + b; }
                public static int Run() { return N * 2 + F + Add(1); }
            }
            """;
        var valued = new List<Input> { new Input("k.cs", values, 0) };
        var n = Edited(valued, "k.cs", t => t.Replace("N = 3", "N = 4"));
        var f = Edited(n, "k.cs", t => t.Replace("F = 5", "F = 6"));
        Chain(valued, n, f, Edited(f, "k.cs", t => t.Replace("b = 7", "b = 8")));
        // The programs the VM tests run, each with every kind of edit, one after another: a branch of #if that nothing defines, then the define that makes it read
        // and the #undef that takes it back
        foreach (var path in Directory.GetFiles(Path.Combine(TestRepo.Root, "tests/tcs-vm"), "*.cs").Order(StringComparer.Ordinal))
        {
            var program = new List<Input> { new Input("p.cs", File.ReadAllText(path), 0) };
            var one = Edited(program, "p.cs", DigitInABody);
            var two = Edited(one, "p.cs", LongerBody);
            var three = Edited(two, "p.cs", Whitespace);
            var four = Edited(three, "p.cs", BlankLine);
            var five = Edited(four, "p.cs", Inactive);
            var six = Edited(five, "p.cs", Defined);
            var seven = Edited(six, "p.cs", Undefined);
            Chain(program, one, two, three, four, five, six, seven, Edited(seven, "p.cs", Signature));
        }
    }

    // A diagnostic of a body the session did not bind again is at the position its code has in the edited file
    [Fact]
    public void ADiagnosticOfAReusedBody_IsAtTheCurrentPositionOfItsCode()
    {
        const string text = """
            public static class P
            {
                public static int A() { return 1; }
                public static int B() { int x = "s"; return x; }
            }
            """;
        var before = new List<Input> { new Input("p.cs", text, 0) };
        var first = NewSession();
        Set(first, new List<Input>(), before);
        var error = Assert.Single(first.Compile().Diagnostics).ToString();
        Assert.StartsWith("p.cs(4,", error);
        var after = Edited(before, "p.cs", t => t.Replace("return 1;", "int y = 1;\n        return y;"));
        var session = Chain(before, after);
        Assert.Equal(1, session.Bound);
        Assert.Equal(["p.cs(5," + error.Substring("p.cs(4,".Length)], session.Result.Diagnostics.Select(d => d.ToString()));
    }

    // The bind of a site is done again only when the text of its site changed: one body edited binds that body, whether it keeps its length or moves every body
    // after it, a blank line between members binds none, and an edit of a signature declares the files again and binds every site
    [Fact]
    public void EditingOneBody_BindsOnlyThatBody()
    {
        var tcs = Tcs();
        var session = NewSession();
        Set(session, new List<Input>(), tcs);
        Assert.True(session.Compile().Ok);
        var all = session.Bound;
        Assert.True(all > 3000, "bound: " + all);
        Assert.Equal(0, session.Reused);
        var steps = new List<(List<Input> Files, int Bound)> { (tcs, all) };
        var digit = Edited(tcs, "src/tcs/Compiler/Order.cs", DigitInABody);
        var longer = Edited(digit, "src/tcs/Compiler/Parser.cs", LongerBody);
        var blank = Edited(longer, "src/tcs/Compiler/Lexer.cs", BlankLine);
        foreach (var (files, bound) in new[] { (digit, 1), (longer, 1), (blank, 0) })
        {
            Set(session, steps[^1].Files, files);
            Assert.True(session.Compile().Ok);
            Assert.False(session.Redeclared);
            Assert.Equal((bound, all - bound), (session.Bound, session.Reused));
            steps.Add((files, bound));
        }
        var signature = Edited(blank, "src/tcs/Compiler/Hash.cs", Signature);
        Set(session, blank, signature);
        Assert.True(session.Compile().Ok);
        Assert.True(session.Redeclared);
        Assert.Equal((all, 0), (session.Bound, session.Reused));
    }
    // The IL of each function of an export (methods, constructors, initial values, lifted functions), by the identity of the function
    private static Dictionary<string, (EntityId Id, IlBlock Body)> Functions(ExportResult export)
    {
        var r = new Dictionary<string, (EntityId, IlBlock)>();
        void Add(EntityId id, IlBlock? body)
        {
            if (body != null) r[id.Hash.Key()] = (id, body);
        }
        foreach (var c in export.Classes)
        {
            foreach (var f in c.Fields) Add(export.Ids.FieldInit(f.Id), f.Init);
            foreach (var m in c.Methods) Add(m.Id, m.Body);
            foreach (var k in c.Ctors) Add(k.Id, k.Body);
        }
        foreach (var st in export.Structs)
        {
            foreach (var f in st.Fields) Add(export.Ids.FieldInit(f.Id), f.Init);
            foreach (var f in st.StaticFields) Add(export.Ids.FieldInit(f.Id), f.Init);
            foreach (var m in st.Methods) Add(m.Id, m.Body);
            foreach (var k in st.Ctors) Add(k.Id, k.Body);
        }
        foreach (var f in export.Lambdas) Add(f.Id, f.Body);
        return r;
    }

    // The function a function value is written in (itself for any other function)
    private static EntityId Outermost(EntityId id)
    {
        while (id.Kind == EntityKind.Lambda) id = id.Owner!;
        return id;
    }

    // Lowering a body is done again only when its bind was: one body edited lowers that body, whether it keeps its length or moves every body after it,
    // a blank line between members lowers none, and an edit of a signature lowers every one, as a new session does. The IL of every function but the edited one
    // is the object the compile before gave, which the checks of the IL found right then and do not walk again
    [Fact]
    public void EditingOneBody_LowersOnlyThatBody()
    {
        var tcs = Tcs();
        var session = NewSession();
        Set(session, new List<Input>(), tcs);
        var first = session.Compile();
        Assert.True(first.Ok);
        var (lowered, reused) = (session.Lowered, session.LowerReused);
        var all = lowered + reused;
        Assert.True(lowered > 3000, "lowered: " + lowered);
        var before = Functions(first.Export!);
        var steps = new List<List<Input>> { tcs };
        var digit = Edited(tcs, "src/tcs/Compiler/Order.cs", DigitInABody);
        var longer = Edited(digit, "src/tcs/Compiler/Parser.cs", LongerBody);
        var blank = Edited(longer, "src/tcs/Compiler/Lexer.cs", BlankLine);
        foreach (var (files, units) in new[] { (digit, 1), (longer, 1), (blank, 0) })
        {
            Set(session, steps[^1], files);
            var result = session.Compile();
            Assert.True(result.Ok);
            Assert.Equal((units, all - units), (session.Lowered, session.LowerReused));
            var now = Functions(result.Export!);
            Assert.Equal(before.Keys.Order(StringComparer.Ordinal), now.Keys.Order(StringComparer.Ordinal));
            // The functions whose IL is another object are those lowered, and the function values written in them
            var other = now.Where(kv => !ReferenceEquals(before[kv.Key].Body, kv.Value.Body)).Select(kv => kv.Value.Id).ToList();
            Assert.Equal(units, other.Count(id => id.Kind != EntityKind.Lambda));
            Assert.All(other, id => Assert.Contains(Outermost(id), other));
            // The entry of an initial value is its field
            Assert.All(now.Values, f => Assert.Equal(!other.Contains(f.Id), result.Export!.Checked.Contains(f.Id.Kind == EntityKind.FieldInit ? f.Id.Owner! : f.Id)));
            before = now;
            steps.Add(files);
        }
        var signature = Edited(blank, "src/tcs/Compiler/Hash.cs", Signature);
        Set(session, blank, signature);
        var declared = session.Compile();
        Assert.True(declared.Ok);
        Assert.Equal((lowered, reused), (session.Lowered, session.LowerReused));
        Assert.Empty(declared.Export!.Checked);
    }

    // Lowering is a function of what it reads (LowerMemo): a body whose bound tree has the same hash (BoundBody.Bound: its nodes, locals and positions from its first
    // token, the identity and the signature of each symbol it names) gives the same IL, text and positions, in another program. tcs itself is compiled in two sessions,
    // the second with an unrelated declaration where a file's declarations start: another symbol table, every body bound and lowered again, every body of that
    // file moved. Each function of a body with the same tree in both has the same IL, and so do the functions lifted out of it
    [Fact]
    public void LoweringAnEqualInput_GivesAnEqualIlFunction()
    {
        (Session Session, ExportResult Export) Compile(List<Input> files)
        {
            var session = NewSession();
            Set(session, new List<Input>(), files);
            var result = session.Compile();
            Assert.True(result.Ok, string.Join("\n", result.Diagnostics.Take(5)));
            return (session, result.Export!);
        }
        // The hash of the bound tree of each body of a method, a constructor or an operator, by the identity of the method
        Dictionary<string, string> Trees(Session session)
        {
            var r = new Dictionary<string, string>();
            foreach (var kv in session.Bodies!.Of)
            {
                if (kv.Key.Id != null && kv.Value.Block != null) r[kv.Key.Id.Hash.Key()] = kv.Value.Bound().Key();
            }
            return r;
        }
        string Text(IlBlock block, Labels labels)
        {
            var h = new IlHash(true);
            h.Tree(block);
            return IlNodes.Dump(block, labels) + " " + h.Finish().Key();
        }
        var tcs = Tcs();
        var a = Compile(tcs);
        var b = Compile(Edited(tcs, "src/tcs/Compiler/Order.cs", t => t.Replace("namespace Tcs;\n", "namespace Tcs;\n\npublic static class UnrelatedToOrder { public static int X; }\n")));
        var treesA = Trees(a.Session);
        var treesB = Trees(b.Session);
        var ilA = Functions(a.Export);
        var ilB = Functions(b.Export);
        int compared = 0;
        int moved = 0;
        foreach (var kv in treesA)
        {
            if (!treesB.TryGetValue(kv.Key, out var tree) || tree != kv.Value || !ilA.ContainsKey(kv.Key)) continue;
            Assert.Equal(Text(ilA[kv.Key].Body, a.Export.Labels), Text(ilB[kv.Key].Body, b.Export.Labels));
            compared++;
        }
        foreach (var f in a.Export.Lambdas)
        {
            var outer = Outermost(f.Id).Hash.Key();
            if (!treesA.TryGetValue(outer, out var tree) || !treesB.TryGetValue(outer, out var other) || tree != other) continue;
            Assert.Equal(Text(f.Body, a.Export.Labels), Text(ilB[f.Id.Hash.Key()].Body, b.Export.Labels));
            compared++;
        }
        foreach (var kv in a.Session.Bodies!.Of)
        {
            if (kv.Key.Decl != null && a.Session.Declarations!.Files[kv.Key.Decl.Value.File].Path == "src/tcs/Compiler/Order.cs") moved++;
        }
        Assert.True(compared > 2000, "compared: " + compared);
        Assert.True(moved > 20, "moved: " + moved);
    }

    // What a body's lowering reads besides its bound body changes only with a signature, and what lowering it gives goes where lowering it would put it: a body
    // that names a new instance of a generic lowers that instance too; a function value written before another renumbers that body's function values only;
    // an initial value is a unit of its own; the equality members the IL names are named again by a kept body, in the order the bodies name them; a const,
    // a default, an interface implemented by one more class, a field of a struct and an enum value are signatures, which lower every unit
    [Fact]
    public void ALoweredUnit_IsKeptWhileWhatItsLoweringReadsIsTheSame()
    {
        const string program = """
            public interface IWarm { int W(); }
            public class WarmA : IWarm { public int W() => 1; }
            public record struct WarmP(int A, int B);
            public record struct WarmQ(int C);
            public struct WarmS { public int X; public WarmS(int x) { X = x; } }
            public enum WarmE { A = 1, B = 2 }
            public class WarmBox<T> { public T V; public WarmBox(T v) { V = v; } public T Get() => V; }
            public static class WarmAttack
            {
                public const int K = 2;
                public static int F = 3;
                public static T Id<T>(T x) => x;
                public static int Use(int n = 1)
                {
                    System.Func<int, int> f = x => x + n;
                    return f(n) + K + F + Id(n) + new WarmBox<int>(n).Get();
                }
                public static int Other(int n)
                {
                    System.Func<int, int> g = y => y * 2;
                    var p = new WarmP(n, 1);
                    return g(n) + p.A + (int)WarmE.B + new WarmA().W() + new WarmS(n).X;
                }
            }
            public class WarmC { public int G = 1; public WarmC() { } public int H() => G; }
            public static class Program { public static void Main() { System.Console.WriteLine(WarmAttack.Use() + WarmAttack.Other(2) + new WarmC().H()); } }
            """;
        var edits = new List<(Func<string, string> Edit, int Lowered)>
        {
            // Other names Id<float> and WarmBox<string>: Other, Id<float>, and the constructor and Get of WarmBox<string>
            (t => t.Replace("return g(n) + p.A", "return (int)Id(1f) + (new WarmBox<string>(\"s\").Get() == \"s\" ? 1 : 0) + g(n) + p.A"), 4),
            (t => t.Replace("        System.Func<int, int> f = x => x + n;", "        System.Func<int, int> e = z => z - 1;\n        n = e(n);\n        System.Func<int, int> f = x => x + n;"), 1),
            (t => t.Replace("        System.Func<int, int> g = y => y * 2;", "        System.Func<int, int> h = w => w + 3;\n        n = h(n);\n        System.Func<int, int> g = y => y * 2;"), 1),
            (t => t.Replace("public static int F = 3;", "public static int F = 4;"), 1),
            (t => t.Replace("public int G = 1;", "public int G = 5;"), 1),
            (t => t.Replace("        n = e(n);\n", "        n = e(n);\n        if (new WarmP(1, 2) == new WarmP(1, 2)) n++;\n"), 1),
            (t => t.Replace("        n = h(n);\n", "        n = h(n);\n        if (new WarmQ(1) == new WarmQ(2)) n--;\n"), 1),
            (t => t.Replace("        if (new WarmP(1, 2) == new WarmP(1, 2)) n++;\n", ""), 1),
            (t => t.Replace("        if (new WarmQ(1) == new WarmQ(2)) n--;\n", "        if (new WarmQ(1) == new WarmQ(2)) n--;\n        if (new WarmP(3, 4) != new WarmP(3, 5)) n--;\n"), 1),
            (t => t.Replace("        n = e(n);\n", "        n = e(n);\n        if (new WarmP(7, 8) == new WarmP(7, 8)) n++;\n"), 1),
            (t => t.Replace("public const int K = 2;", "public const int K = 3;"), -1),
            (t => t.Replace("public static int Use(int n = 1)", "public static int Use(int n = 2)"), -1),
            (t => t + "public class WarmB : IWarm { public int W() => 3; }\n", -1),
            (t => t.Replace("public struct WarmS { public int X;", "public struct WarmS { public int X; public int Y;"), -1),
            (t => t.Replace("public enum WarmE { A = 1, B = 2 }", "public enum WarmE { A = 1, B = 5 }"), -1),
        };
        var steps = new List<List<Input>> { new List<Input> { new Input("p.cs", program, 0) } };
        foreach (var (edit, _) in edits) steps.Add(Edited(steps[^1], "p.cs", edit));
        var warm = NewSession();
        Set(warm, new List<Input>(), steps[0]);
        Compiled(warm);
        for (int i = 1; i < steps.Count; i++)
        {
            Set(warm, steps[i - 1], steps[i]);
            var again = Compiled(warm);
            var cold = NewSession();
            Set(cold, new List<Input>(), steps[i]);
            Assert.Equal(Compiled(cold), again);
            Assert.True(cold.Lowered > 10, "lowered: " + cold.Lowered);
            int expected = edits[i - 1].Lowered;
            Assert.Equal(expected < 0 ? (cold.Lowered, cold.LowerReused) : (expected, cold.Lowered + cold.LowerReused - expected), (warm.Lowered, warm.LowerReused));
        }
    }

    // A preprocessor directive decides which tokens a file has, whatever bytes they are written in: a #define, an #undef or an #elif that changes the tokens of a body
    // binds that body again, one that changes the tokens of a signature declares the files again, and what the session gives is what a fresh compile gives
    [Fact]
    public void APreprocessorEdit_GivesWhatAFreshCompileGives()
    {
        // The branch #if A does not take returns a string: a fresh compile of #define B reports CS0029 there
        const string returned = """
            #define A
            public static class P
            {
                public static int F()
                {
            #if A
                    return 1;
            #else
                    return "x";
            #endif
                }
                public static void Main() { System.Console.WriteLine(F()); }
            }
            """;
        var a = new List<Input> { new Input("p.cs", returned, 0) };
        var b = Edited(a, "p.cs", t => t.Replace("#define A", "#define B"));
        var session = Chain(a, b);
        Assert.Equal((1, false), (session.Bound, session.Redeclared));
        Assert.Equal(["p.cs(9,16): error CS0029: Cannot implicitly convert type 'string' to 'int'"], session.Result.Diagnostics.Select(d => d.ToString()));
        Chain(a, b, a);
        // Both branches are valid, of the same length: the IL, the VM module and the C return what the branch taken returns.
        // #undef takes the define back, and #elif chooses among three
        const string valued = """
            #define A
            public static class P
            {
                public static int F()
                {
            #if A
                    return 1;
            #elif C
                    return 3;
            #else
                    return 2;
            #endif
                }
                public static void Main() { System.Console.WriteLine(F()); }
            }
            """;
        var one = new List<Input> { new Input("p.cs", valued, 0) };
        var two = Edited(one, "p.cs", t => t.Replace("#define A", "#define B"));
        var three = Edited(two, "p.cs", t => t.Replace("#define B", "#define C"));
        var four = Edited(three, "p.cs", t => t.Replace("#define C", "#define C\n#undef C"));
        Chain(one, two, three, four, one);
        Chain(one, Edited(one, "p.cs", t => t.Replace("#define A", "#define LONGER_NAME")));
        // A branch in a parameter list: the signature of F is F(string) after the edit, and the call F(1) has no method
        const string signature = """
            #define A
            public static class P
            {
                public static int F(
            #if A
                    int x
            #else
                    string x
            #endif
                ) { return 1; }
                public static void Main() { System.Console.WriteLine(F(1)); }
            }
            """;
        var s1 = new List<Input> { new Input("p.cs", signature, 0) };
        var s2 = Edited(s1, "p.cs", t => t.Replace("#define A", "#define B"));
        session = Chain(s1, s2, Edited(s2, "p.cs", t => t.Replace("System.Console.WriteLine(F(1));", "System.Console.WriteLine(F(1)); System.Console.WriteLine(2);")), s1);
        Assert.True(session.Redeclared);
        Chain(s1, s2);
        // The bodies of every VM test program, with a branch nothing defines, then defined
        foreach (var path in Directory.GetFiles(Path.Combine(TestRepo.Root, "tests/tcs-vm"), "*.cs").Order(StringComparer.Ordinal))
        {
            var program = new List<Input> { new Input("p.cs", Inactive(File.ReadAllText(path)), 0) };
            session = Chain(program, Edited(program, "p.cs", Defined));
            Assert.Equal((1, false), (session.Bound, session.Redeclared));
        }
    }

    // `#nullable enable` decides the annotation of what the binder gives every site of its file (the type a `var` local shows, a cast of null):
    // the sites of a file whose context changes are bound again, and the constants of its signatures made again
    [Fact]
    public void ANullableEdit_GivesWhatAFreshCompileGives()
    {
        const string text = """
            #nullable enable
            public class K { public int V; }
            public static class P
            {
                public static string Name(string? s = (string?)null) => s ?? "none";
                public static string F() { var s = "a"; var k = new K(); string? n = (string?)null; var t = (string?)s; var u = (K?)k; return s + n + t + u.V + Name(); }
                public static void Main() { System.Console.WriteLine(F()); }
            }
            """;
        var on = new List<Input> { new Input("p.cs", text, 0) };
        var off = Edited(on, "p.cs", t => t.Replace("#nullable enable", "#nullable disable"));
        Chain(on, off, on);
        Chain(on, Edited(on, "p.cs", t => t.Replace("#nullable enable", "// nullable on")));
    }

    // Two pattern designations of one name in one site are named apart from the identifiers written in the site, and from nothing else: an edit of another member
    // of the file that writes, renames or takes away an identifier those names would take binds only that member, and what the session gives is what a fresh compile gives.
    // Every kind of site that declares locals has two designations of `x`: the top-level statements, the initial value of a field (in its lambda), a constructor,
    // a method, a getter and a setter
    [Fact]
    public void TheNamesOfTheLocalsOfASite_AreOfTheTokensOfThatSite()
    {
        const string text = """
            object o = new A();
            switch (o)
            {
                case A x: System.Console.WriteLine(x.V + C.M()); break;
                case B x: System.Console.WriteLine(x.W); break;
            }
            public class A { public int V = 1; }
            public class B { public int W = 2; }
            public class S
            {
                public static object O = new B();
                public static System.Func<object, int> F = o => { switch (o) { case A x: return x.V; case B x: return x.W; } return 0; };
                public int G;
                public S(object o) { switch (o) { case A x: G = x.V; break; case B x: G = x.W; break; } }
                public static int M(object o) { switch (o) { case A x: return x.V; case B x: return x.W; } return 0; }
                public int P
                {
                    get { switch (O) { case A x: return x.V; case B x: return x.W; } return 0; }
                    set { switch (O) { case A x: G = x.V + value; break; case B x: G = x.W + value; break; } }
                }
            }
            public static class C
            {
                public static int M() { int y = 1; return y + S.M(new A()) + S.F(new B()) + new S(new B()).G + new S(new A()).P; }
            }
            """;
        var program = new List<Input> { new Input("p.cs", text, 0) };
        var written = Edited(program, "p.cs", t => t.Replace("int y = 1; return y +", "int x_2 = 1; int x_3 = x_2; return x_3 +"));
        var renamed = Edited(written, "p.cs", t => t.Replace("int x_2 = 1; int x_3 = x_2; return x_3 +", "int x_4 = 1; int x_2 = x_4; return x_2 +"));
        var session = Chain(program, written, renamed, program);
        Assert.Equal((1, false), (session.Bound, session.Redeclared));
    }

    // An edit of trivia only changes no token any layer reads: whitespace and a comment in a body, in a signature and in the value of a constant or a default,
    // a blank line and a #region between members, and a branch of #if that nothing defines. No site is bound again, nothing is declared again, and what the
    // session gives, the positions of its diagnostics and of its IL included, is what a fresh compile gives
    [Fact]
    public void ATriviaEdit_BindsNoSiteAndDeclaresNothing()
    {
        const string valid = """
            using System;
            public enum E { A = 1, B = A + 2 }
            public static class P
            {
                const int N = 3 + 4;
                static int Field = N * 2;
                static int Prop { get; set; } = 5;
                public static int Add(int a, int b = N + 1) { int s = a + b; return s; }
                public static void Main()
                {
                    Func<int, int> twice = x => x * 2;
                    Console.WriteLine(Add(1) + twice(Field) + Prop + (int)E.B);
                }
            }
            """;
        var program = new List<Input> { new Input("p.cs", valid, 0) };
        var edits = new List<Func<string, string>>
        {
            t => t.Replace("int s = a + b;", "int s = a /* sum */ +   b;"),
            t => t.Replace("public static int Add(int a, int b = N + 1)", "public static  int Add( int a,  int b = N  + 1 )"),
            t => t.Replace("const int N = 3 + 4;", "const int N = 3 +\n        4; // seven"),
            t => t.Replace("static int Field = N * 2;", "static int Field = N  *  2;"),
            t => t.Replace("B = A + 2 }", "B = A +  2 }"),
            t => t.Replace("Func<int, int> twice = x => x * 2;", "Func<int, int> twice = x =>\n            x * 2;"),
            t => t.Replace("    public static void Main()", "\n    #region Entry\n    public static void Main()").Replace("    }\n}", "    }\n    #endregion\n}"),
            t => t.Replace("        Console.WriteLine(", "#if NEVER\n        Console.WriteLine(0);\n#endif\n        Console.WriteLine("),
        };
        var steps = new List<List<Input>> { program };
        foreach (var edit in edits) steps.Add(Edited(steps[^1], "p.cs", edit));
        for (int i = 1; i < steps.Count; i++)
        {
            var session = Chain(steps[i - 1], steps[i]);
            Assert.Equal((0, false), (session.Bound, session.Redeclared));
        }
        var all = Chain(steps.ToArray());
        Assert.Equal((0, false), (all.Bound, all.Redeclared));
        // A diagnostic of a reused body, and one of a kept signature, moves with the trivia before it on its line
        const string broken = """
            public static class P
            {
                public static int F(int a) { int x = "s"; return x + a; }
                public static Missing G(int a) => null;
            }
            """;
        var b1 = new List<Input> { new Input("p.cs", broken, 0) };
        var b2 = Edited(b1, "p.cs", t => t.Replace("{ int x", "{ /* here */ int  x").Replace("(int a)", "( int  a )").Replace("static Missing", "static /* type */ Missing"));
        var reused = Chain(b1, b2);
        Assert.Equal((0, false), (reused.Bound, reused.Redeclared));
        Assert.Equal(
            [
                "p.cs(3,57): error CS0029: Cannot implicitly convert type 'string' to 'int'",
                "p.cs(4,30): error CS0246: The type or namespace name 'Missing' could not be found (are you missing a using directive or an assembly reference?)",
            ],
            reused.Result.Diagnostics.Select(d => d.ToString()));
    }
}
