namespace TinyCs.Tests;

/// <summary>
/// Self-host incremental session (Compiler/Session.cs). The result (IL) after an edit is the same as compiling from scratch, and
/// only files whose content changed are parsed again. Compilation is split into Steps.
/// </summary>
public class SelfHostSessionTests
{
    private const string A = """
        public static class A
        {
            public static int Value() => 1;
        }
        """;

    private const string B = """
        public static class B
        {
            public static int Twice() => A.Value() * 2;
        }
        """;

    private static Tcs.Session NewSession() => new("") { ExportOnly = true };

    // IL text for diagnostics (same as tcs vm --dump-il)
    private static string Il(Tcs.CompileResult result)
    {
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return Tcs.TcsToVm.IlText(result.Export!);
    }

    private static string Fresh(params (string Path, string Text)[] files)
    {
        var session = NewSession();
        foreach (var (path, text) in files) session.SetSource(path, text);
        return Il(session.Compile());
    }

    // The parsed tree of an unchanged file is used again as it is: nothing a compile finds is left on it
    [Theory]
    [InlineData("public static int Wide() { var t = (1, 2, 3, 4, 5, 6, 7, 8); return A.Value(); }", "TupleArity")]
    [InlineData("public static int Name() { return missing + A.Value(); }", "CS0103")]
    [InlineData("public static int NoReturn(int x) { if (x > A.Value()) return 1; }", "CS0161")]
    [InlineData("public static int Unassigned() { int x; return x + A.Value(); }", "CS0165")]
    public void CompilingAgain_ReportsTheSameDiagnostics(string member, string expected)
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("c.cs", "public static class C\n{\n    " + member + "\n}\n");
        var first = string.Join("\n", session.Compile().Diagnostics);
        Assert.Contains(expected, first);
        Assert.Equal(first, string.Join("\n", session.Compile().Diagnostics));
        session.SetSource("a.cs", A.Replace("=> 1;", "=> 5;"));
        Assert.Equal(first, string.Join("\n", session.Compile().Diagnostics));
        Assert.Equal(1, session.ParsedFiles);
    }

    [Fact]
    public void Edit_ReparsesOnlyChangedFile_AndMatchesFreshCompile()
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("b.cs", B);
        var first = session.Compile();
        Assert.True(first.Ok, string.Join("\n", first.Diagnostics));
        Assert.Equal(2, session.ParsedFiles);
        Assert.Equal(Fresh(("a.cs", A), ("b.cs", B)), Il(first));

        // Body edit: only a.cs is parsed again
        var a2 = A.Replace("=> 1;", "=> 5;");
        session.SetSource("a.cs", a2);
        var second = session.Compile();
        Assert.Equal(1, session.ParsedFiles);
        Assert.Equal(Fresh(("a.cs", a2), ("b.cs", B)), Il(second));

        // Not parsed if unchanged
        var third = session.Compile();
        Assert.Equal(0, session.ParsedFiles);
        Assert.Equal(Il(second), Il(third));
        Assert.Equal(3, session.Revision);
    }

    [Fact]
    public void ShapeEdit_RebindsDependents()
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("b.cs", B);
        Assert.True(session.Compile().Ok);

        // Changing a declaration in a.cs makes binding of b.cs fail (binding is redone every time)
        session.SetSource("a.cs", A.Replace("Value()", "Other()"));
        var broken = session.Compile();
        Assert.False(broken.Ok);
        Assert.Contains(broken.Diagnostics, d => d.Path == "b.cs" && d.Message.Contains("Value"));

        // Reverting it makes it pass
        session.SetSource("a.cs", A);
        Assert.True(session.Compile().Ok);
    }

    [Fact]
    public void RemoveFile_DropsItsDeclarations()
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("b.cs", B);
        Assert.True(session.Compile().Ok);
        Assert.True(session.Remove("b.cs"));
        var result = session.Compile();
        Assert.True(result.Ok);
        Assert.Equal(Fresh(("a.cs", A)), Il(result));
    }

    [Fact]
    public void Step_SplitsCompileIntoUnits()
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("b.cs", B);
        session.Start();
        int steps = 1;
        while (!session.Step()) steps++;
        // Two parses + assemble + declare + constants + bind + emit
        Assert.Equal(7, steps);
        Assert.True(session.Result.Ok);
        Assert.False(session.Busy);

        // If an edit arrives midway, the restarted compile uses the new content
        session.SetSource("a.cs", A.Replace("=> 1;", "=> 7;"));
        session.Start();
        session.Step();
        session.SetSource("b.cs", B.Replace("* 2", "* 3"));
        session.Start();
        while (!session.Step())
        {
        }
        Assert.Equal(Fresh(("a.cs", A.Replace("=> 1;", "=> 7;")), ("b.cs", B.Replace("* 2", "* 3"))), Il(session.Result));
    }

    [Fact]
    public void ParseErrors_StayWithTheFileUntilItChanges()
    {
        var session = NewSession();
        session.SetSource("a.cs", A);
        session.SetSource("bad.cs", "public static class Bad { public static int F( }");
        var broken = session.Compile();
        Assert.False(broken.Ok);
        // Editing a.cs keeps the parse error of bad.cs (it is not parsed again, but the diagnostic is carried over)
        session.SetSource("a.cs", A.Replace("=> 1;", "=> 2;"));
        var still = session.Compile();
        Assert.Equal(1, session.ParsedFiles);
        Assert.False(still.Ok);
        Assert.Contains(still.Diagnostics, d => d.Path == "bad.cs");
        session.SetSource("bad.cs", "public static class Bad { public static int F() => 0; }");
        Assert.True(session.Compile().Ok);
    }
}
