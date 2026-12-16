using Tcs;

namespace TinyCs.Tests;

// What the binder writes on the locals and the function values of a body when its bind ends (Compiler/LocalFacts.cs), which the order pass reads
public class LocalFactsTests
{
    private const string Program = """
        using System;
        public struct S { public int X; public void Bump() { X++; } public int Next() { X++; return X; } public readonly int Get() => X; }
        public static class P
        {
            static int F() => 1;
            public static int Statement(int a) { int b = a; b = b + 1; int c = b + F(); return c; }
            public static int InExpression(int a) { int b = a; int c = (b = 2) + b; return c; }
            public static int OutArgument(string t) { int n = 0; int c = n + (int.TryParse(t, out n) ? n : 0); return c; }
            public static int Lambda(int a) { int b = a; int r = 0; Action w = () => { b = 3; }; Func<int> rd = () => r; w(); return b + rd(); }
            public static int Nested(int a) { Func<int, int> f = x => { Func<int> g = () => x + a; Func<int> h = () => x; return g() + h(); }; Func<int> k = () => a; return f(1) + k(); }
            public static bool Pattern(object o) { if (o is string s && s != "") return true; return false; }
            public static int Struct(S s) { int c = s.Get() + F(); s.Bump(); return c; }
            public static int Changing(S s) { int c = s.X + s.Next(); return c; }
            public static int Mutating(S s) { int c = s.X + Call(s); return c; }
            static int Call(S s) { s.Bump(); return s.X; }
            public static string Generic<T>(T x) => x.ToString() + x;
            public static void Main() { }
        }
        """;

    private static Session Bound(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        return session;
    }

    private static BoundBody Body(Session c, string name) => c.Bodies!.Body(c.Declarations!.Symbols.Types.Single(t => t.Name == "P").Members.Single(m => m.Name == name))!;

    private static LocalSym Local(BoundBody body, string name) => body.Locals.Concat(body.Lambdas.SelectMany(f => f.Locals)).Single(l => l.Name == name);

    [Fact]
    public void ALocalOnlyItsDeclarationWrites_IsNotWrittenAfterInit()
    {
        var body = Body(Bound(Program), "Statement");
        Assert.False(Local(body, "c").WrittenAfterInit);
        Assert.False(Local(body, "a").WrittenAfterInit);
        Assert.False(Local(body, "c").CapturedAndWritten);
    }

    [Theory]
    [InlineData("Statement", "b")]
    [InlineData("InExpression", "b")]
    [InlineData("OutArgument", "n")]
    [InlineData("Pattern", "s")]
    public void ALocalAStatementOrAnExpressionWrites_IsWrittenAfterInit(string method, string local)
    {
        Assert.True(Local(Body(Bound(Program), method), local).WrittenAfterInit);
    }

    [Fact]
    public void ALocalAFunctionValueWrites_IsCapturedAndWritten_AndOneItOnlyReadsIsNot()
    {
        var body = Body(Bound(Program), "Lambda");
        Assert.True(Local(body, "b").CapturedAndWritten);
        Assert.True(Local(body, "b").WrittenAfterInit);
        Assert.False(Local(body, "r").CapturedAndWritten);
        Assert.False(Local(body, "r").WrittenAfterInit);
        Assert.True(Local(body, "r").Captured);
    }

    [Fact]
    public void AMethodThatCanChangeAStruct_WritesTheVariableItIsCalledOn()
    {
        var c = Bound(Program);
        // Bump can change s: it writes s, though as a statement
        Assert.True(Local(Body(c, "Struct"), "s").WrittenAfterInit);
        // A value passed to a parameter is a copy: the call does not write s
        Assert.False(Local(Body(c, "Mutating"), "s").WrittenAfterInit);
        // Next can change s
        Assert.True(Local(Body(c, "Changing"), "s").WrittenAfterInit);
        // x.ToString() of a struct argument may change it: a generic body counts it, whatever it is closed with
        Assert.True(Local(Body(c, "Generic"), "x").WrittenAfterInit);
    }

    [Fact]
    public void LocalsAreNumberedInTheFunctionThatDeclaresThem_ParametersFirst()
    {
        var body = Body(Bound(Program), "Nested");
        Assert.Equal(["a", "f", "k"], body.Locals.Select(l => l.Name));
        Assert.Equal([0, 1, 2], body.Locals.Select(l => l.Ordinal));
        var f = body.Lambdas[0];
        Assert.Equal(["x", "g", "h"], f.Locals.Select(l => l.Name));
        Assert.Equal([0, 1, 2], f.Locals.Select(l => l.Ordinal));
        Assert.All(f.Locals, l => Assert.Same(f, l.Function));
        Assert.All(body.Locals, l => Assert.Null(l.Function));
    }

    [Fact]
    public void FunctionValuesAreNumberedInTheFunctionTheyAreWrittenIn()
    {
        var body = Body(Bound(Program), "Nested");
        // f, then g and h inside f, then k: f and k are 0 and 1 of the body, g and h are 0 and 1 of f
        Assert.Equal(4, body.Lambdas.Count);
        var f = body.Lambdas[0];
        Assert.Equal(0, f.Ordinal);
        Assert.Null(f.Outer);
        Assert.Equal([0, 1], body.Lambdas.Where(l => l.Outer == f).Select(l => l.Ordinal));
        Assert.Equal(1, body.Lambdas.Single(l => l.Outer == null && l != f).Ordinal);
    }
}
