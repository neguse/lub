using System.Text;
using Tcs;

namespace TinyCs.Tests;

// A session keeps what Declare, the constants pass and the bind of each site gave, and a later compile reads them while the text they were made from is the same.
// What it gives is what a compile of the same files in a new session gives: the bound bodies, the diagnostics at their positions in the edited files, the IL and the
// VM module. The edits are of the kinds a host sends: a body that keeps its length, one that moves every body after it, whitespace in a body and between members,
// a signature, a file added and removed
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

    // A static field in the first class: a signature
    private static string Signature(string text)
    {
        int at = text.IndexOf("class ", StringComparison.Ordinal);
        int brace = text.IndexOf('{', at);
        return text.Substring(0, brace + 1) + " static int AddedField; " + text.Substring(brace + 1);
    }

    // What a compile gives, as text: the diagnostics where they are, every bound body (the hash of its tree, where it is, its locals) and the VM module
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
            var fail = new TcsC.CFail();
            var module = TcsVm.VmEmitter.Emit(result.Export, "", new List<string>(), new List<string>(), fail);
            sb.Append("module ").Append(fail.Failed ? "fail " + fail.Error : string.Join(",", module)).Append('\n');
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
        // The programs the VM tests run, each with every kind of edit, one after another
        foreach (var path in Directory.GetFiles(Path.Combine(TestRepo.Root, "tests/tcs-vm"), "*.cs").Order(StringComparer.Ordinal))
        {
            var program = new List<Input> { new Input("p.cs", File.ReadAllText(path), 0) };
            var one = Edited(program, "p.cs", DigitInABody);
            var two = Edited(one, "p.cs", LongerBody);
            var three = Edited(two, "p.cs", Whitespace);
            var four = Edited(three, "p.cs", BlankLine);
            Chain(program, one, two, three, four, Edited(four, "p.cs", Signature));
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
}
