using Tcs;

namespace TinyCs.Tests;

// The parts of the binder, each called through its entrance on an expression parsed on its own and bound in the body of P.Host:
// lookup gives every candidate, overload resolution chooses when one is best, a conversion is built or reported,
// a constant has its value next to the tree as written, and an expression is bound on its own (Synthesize) or for a type (Check).
public class BinderPartsTests
{
    private const string Program = """
        using System;
        public enum Color { Red, Green = 5, Blue }
        public class Box
        {
            public int F;
            public static int Count;
            public const int Limit = 3 + 4;
            public int Twice(int v) { return v * 2; }
        }
        public static class P
        {
            static int Pick(int x) { return 1; }
            static int Pick(float x) { return 2; }
            static int Pick(string x) { return 3; }
            static int Both(int a, float b) { return 1; }
            static int Both(float a, int b) { return 2; }
            static T Same<T>(T x) { return x; }
            static int Either(string s) { return 1; }
            static int Either(Box b) { return 2; }
            static int Gen<T>(T a, int b) { return 1; }
            static int Gen<T>(int a, T b) { return 2; }
            public static int Host(Box b, int n, string s, float f) { return 0; }
            public static void Main() { }
        }
        """;

    private sealed class Fixture
    {
        public readonly Compilation C;
        public readonly BinderState B;
        private int _files;

        public Fixture()
        {
            var inputs = new TcsInputs();
            inputs.Source("p.cs", Program);
            var session = TcsCompile.IlSession(inputs);
            session.KeepDeclarations = true;
            var result = session.Compile();
            Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
            C = session.Declarations!;
            Symbol? host = null;
            foreach (var t in C.Symbols.Types)
            {
                if (t.Name != "P") continue;
                foreach (var m in t.Members)
                {
                    if (m.Name == "Host") host = m;
                }
            }
            B = session.Binder!.Enter(host!);
        }

        // An expression parsed on its own, as a file of its own, which the binder binds from now on
        public ExprSyntax Parse(string text)
        {
            var file = new SourceFile("expr" + _files++ + ".cs", text, SourceRole.User);
            var diags = new Diagnostics();
            var tokens = Lexer.Tokens(file, diags);
            var e = new Parser(file, diags, tokens).Expression();
            Assert.Equal(0, diags.ErrorCount);
            B.File = new SyntaxFile(file, tokens, new CompilationUnitSyntax(0, tokens.Count - 1, null, null, null), diags.Items);
            return e;
        }

        // The codes of the diagnostics reported since mark
        public List<string> Codes(int mark)
        {
            var r = new List<string>();
            var reported = B.Out.Taken().Diags.Items;
            for (int i = mark; i < reported.Count; i++) r.Add(reported[i].Code);
            return r;
        }

        public int Mark() => B.Out.Taken().Diags.Items.Count;
    }

    // ---- lookup ----

    [Fact]
    public void LookupOfANameGivesWhatItNames()
    {
        var f = new Fixture();
        var local = f.B.Lookup.Name((NameSyntax)f.Parse("n"));
        Assert.Equal(RefKind.Local, local.Kind);
        Assert.Equal("n", local.Local!.Name);
        Assert.Equal(TypeKind.Int, local.Type.Kind);

        var type = f.B.Lookup.Name((NameSyntax)f.Parse("Box"));
        Assert.Equal(RefKind.Type, type.Kind);
        Assert.Equal("Box", type.Type.Name);

        var ns = f.B.Lookup.Name((NameSyntax)f.Parse("System"));
        Assert.Equal(RefKind.Namespace, ns.Kind);
    }

    [Fact]
    public void LookupOfAMethodNameGivesEveryCandidate()
    {
        var f = new Fixture();
        var found = f.B.Lookup.Name((NameSyntax)f.Parse("Pick"));
        Assert.Equal(RefKind.MethodGroup, found.Kind);
        Assert.Equal(3, found.Cands!.Count);
        foreach (var m in found.Cands) Assert.Equal("Pick", m.Name);
    }

    [Fact]
    public void LookupOfAMemberGivesTheMemberOfTheType()
    {
        var f = new Fixture();
        var box = f.B.Lookup.Name((NameSyntax)f.Parse("Box")).Type;
        var at = f.Parse("b.F");
        var field = f.B.Lookup.Member(at, box, box, "F", false);
        Assert.Equal(RefKind.Field, field.Kind);
        Assert.Equal("F", field.Sym!.Name);
        Assert.Equal(TypeKind.Int, field.Type.Kind);

        var method = f.B.Lookup.Member(at, box, box, "Twice", false);
        Assert.Equal(RefKind.MethodGroup, method.Kind);
        Assert.Single(method.Cands!);

        var constant = f.B.Lookup.Member(at, box, box, "Limit", true);
        Assert.Equal(RefKind.Field, constant.Kind);
        Assert.Equal(7, constant.Const!.I);
    }

    // A name after `global::` is a type or a namespace of the global namespace, which a local of the name does not hide
    [Fact]
    public void LookupOfANameAfterGlobal_FindsOnlyWhatTheGlobalNamespaceHas()
    {
        var f = new Fixture();
        var type = f.B.Lookup.Name((NameSyntax)f.Parse("global::Box"));
        Assert.Equal(RefKind.Type, type.Kind);
        Assert.Equal("Box", type.Type.Name);

        int mark = f.Mark();
        var local = f.B.Lookup.Name((NameSyntax)f.Parse("global::n"));
        Assert.Equal(RefKind.Error, local.Kind);
        Assert.Equal(new List<string> { "CS0400" }, f.Codes(mark));
    }

    [Fact]
    public void LookupOfANameThatIsNotThereReports()
    {
        var f = new Fixture();
        int mark = f.Mark();
        var found = f.B.Lookup.Name((NameSyntax)f.Parse("nothing"));
        Assert.Equal(RefKind.Error, found.Kind);
        Assert.Equal(new List<string> { "CS0103" }, f.Codes(mark));
    }

    // ---- overload resolution ----

    private static Symbol? Chosen(Fixture f, string call)
    {
        var e = f.Parse(call);
        var cands = f.B.Lookup.Name((NameSyntax)((CallSyntax)e).Callee).Cands!;
        var args = new ArgList(e, null);
        f.B.Calls.PreBind(args);
        return f.B.Overloads.Choose(cands, args, null, e, null);
    }

    [Fact]
    public void OverloadResolutionChoosesTheBestCandidate()
    {
        var f = new Fixture();
        int mark = f.Mark();
        Assert.Equal(TypeKind.Int, Chosen(f, "Pick(n)")!.Params![0].Type.Kind);
        Assert.Equal(TypeKind.Float, Chosen(f, "Pick(f)")!.Params![0].Type.Kind);
        Assert.Equal(TypeKind.String, Chosen(f, "Pick(s)")!.Params![0].Type.Kind);
        Assert.Empty(f.Codes(mark));
    }

    // Each candidate is better for one argument and worse for another, null converts to either reference type, two generic methods each infer a type argument
    // that makes the call exact: no candidate is best, and C# reports CS0121
    [Theory]
    [InlineData("Both(n, n)")]
    [InlineData("Either(null)")]
    [InlineData("Gen(n, n)")]
    public void OverloadResolutionChoosesNothingWhenNoCandidateIsBest(string call)
    {
        var f = new Fixture();
        int mark = f.Mark();
        Assert.Null(Chosen(f, call));
        Assert.Equal(new List<string> { "CS0121" }, f.Codes(mark));
    }

    [Fact]
    public void OverloadResolutionReportsWhenNoCandidateApplies()
    {
        var f = new Fixture();
        int mark = f.Mark();
        Assert.Null(Chosen(f, "Pick(b)"));
        Assert.Equal(new List<string> { "CS1503" }, f.Codes(mark));
    }

    [Fact]
    public void OverloadResolutionInfersTheTypeArguments()
    {
        var f = new Fixture();
        var e = f.Parse("Same(s)");
        var args = new ArgList(e, null);
        f.B.Calls.PreBind(args);
        var m = f.B.Overloads.Choose(f.B.Lookup.Name((NameSyntax)((CallSyntax)e).Callee).Cands!, args, null, e, null);
        Assert.NotNull(m);
        Assert.Single(args.TypeArgs!);
        Assert.Equal(TypeKind.String, args.TypeArgs![0].Kind);
    }

    // ---- conversion ----

    [Fact]
    public void ConversionToTheSameTypeIsTheValue()
    {
        var f = new Fixture();
        var at = f.Parse("n");
        var value = f.B.Exprs.Synthesize(at);
        var same = f.B.Conv.Coerce(value, TypeSym.IntType, at);
        Assert.Same(value.E, same.E);
    }

    [Fact]
    public void ImplicitConversionIsANodeOfTheTargetType()
    {
        var f = new Fixture();
        var at = f.Parse("n");
        int mark = f.Mark();
        var widened = f.B.Conv.Coerce(f.B.Exprs.Synthesize(at), TypeSym.FloatType, at);
        Assert.Equal(TypeKind.Float, widened.Type.Kind);
        Assert.IsType<BoundConversion>(widened.E);
        Assert.Equal(TypeKind.Float, widened.E.Type.Kind);
        Assert.Empty(f.Codes(mark));
    }

    [Fact]
    public void ConversionThatDoesNotExistReports()
    {
        var f = new Fixture();
        var at = f.Parse("s");
        int mark = f.Mark();
        f.B.Conv.Coerce(f.B.Exprs.Synthesize(at), TypeSym.IntType, at);
        Assert.Equal(new List<string> { "CS0029" }, f.Codes(mark));
        // float to int is explicit only
        at = f.Parse("f");
        mark = f.Mark();
        f.B.Conv.Coerce(f.B.Exprs.Synthesize(at), TypeSym.IntType, at);
        Assert.Equal(new List<string> { "CS0266" }, f.Codes(mark));
    }

    [Fact]
    public void ConstantThatFitsConvertsToANarrowerType()
    {
        var f = new Fixture();
        int mark = f.Mark();
        var at = f.Parse("200");
        f.B.Conv.Coerce(f.B.Exprs.Synthesize(at), TypeSym.ByteType, at);
        Assert.Empty(f.Codes(mark));
        at = f.Parse("300");
        f.B.Conv.Coerce(f.B.Exprs.Synthesize(at), TypeSym.ByteType, at);
        Assert.Single(f.Codes(mark));
    }

    // ---- constant folding ----

    [Fact]
    public void FoldingGivesTheValueOfAnOperatorOnConstants()
    {
        var f = new Fixture();
        var at = f.Parse("0");
        TypeSym I = TypeSym.IntType, F = TypeSym.FloatType, B = TypeSym.BoolType, S = TypeSym.StringType;
        Assert.Equal(1.5f, Constants.Fold("+", ConstValue.OfFloat(1f), F, ConstValue.OfFloat(0.5f), F, F, f.B, at)!.F);
        Assert.True(Constants.Fold("<", ConstValue.OfInt(1), I, ConstValue.OfInt(2), I, B, f.B, at)!.B);
        Assert.False(Constants.Fold("!", ConstValue.OfBool(true), B, B, f.B, at)!.B);
        Assert.Equal(-6, Constants.Fold("~", ConstValue.OfInt(5), I, I, f.B, at)!.I);
        Assert.False(Constants.Fold("&&", ConstValue.OfBool(true), B, ConstValue.OfBool(false), B, B, f.B, at)!.B);
        Assert.True(Constants.Fold("||", ConstValue.OfBool(true), B, ConstValue.OfBool(false), B, B, f.B, at)!.B);
        Assert.Equal("ab", Constants.Fold("+", ConstValue.OfString("a"), S, ConstValue.OfString("b"), S, S, f.B, at)!.S);
        Assert.True(Constants.Fold("==", ConstValue.OfString("a"), S, ConstValue.OfString("a"), S, B, f.B, at)!.B);
        Assert.True(Constants.Fold("!=", ConstValue.OfInt(1), I, ConstValue.OfInt(2), I, B, f.B, at)!.B);
        Assert.Equal(2f, Constants.Fold(Constants.Implicit, ConstValue.OfInt(2), I, F, null, null)!.F);
        Assert.Equal(2f, Constants.Fold(Constants.Explicit, ConstValue.OfInt(2), I, F, null, null)!.F);
    }

    [Fact]
    public void FoldingGivesNoValueWhenAnOperandIsNotAConstant()
    {
        var f = new Fixture();
        var at = f.Parse("0");
        TypeSym I = TypeSym.IntType, F = TypeSym.FloatType, B = TypeSym.BoolType, S = TypeSym.StringType;
        Assert.Null(Constants.Fold("+", null, F, ConstValue.OfFloat(1f), F, F, f.B, at));
        Assert.Null(Constants.Fold("<", ConstValue.OfInt(1), I, null, I, B, f.B, at));
        Assert.Null(Constants.Fold("!", null, B, B, f.B, at));
        Assert.Null(Constants.Fold("&&", ConstValue.OfBool(true), B, null, B, B, f.B, at));
        Assert.Null(Constants.Fold("+", ConstValue.OfString("a"), S, null, S, S, f.B, at));
        Assert.Null(Constants.Fold("==", null, S, null, S, B, f.B, at));
        Assert.Null(Constants.Fold(Constants.Implicit, null, I, F, null, null));
    }

    [Fact]
    public void FoldingGivesNoValueToAnOperatorOnAnEnumOrALiftedOperator()
    {
        var f = new Fixture();
        var at = f.Parse("0");
        var nullable = f.B.C.Interner.NullableOf(TypeSym.IntType);
        Assert.Null(Constants.Fold("+", ConstValue.OfInt(1), nullable, ConstValue.OfInt(2), nullable, nullable, f.B, at));
        Assert.Null(Constants.Fold("-", ConstValue.OfInt(1), nullable, nullable, f.B, at));
    }

    [Fact]
    public void ConstantExpressionHasItsValueAndTheTreeAsWritten()
    {
        var f = new Fixture();
        var sum = f.B.Exprs.Synthesize(f.Parse("1 + 2 * 3"));
        Assert.Equal(7, sum.Const!.I);
        Assert.IsType<BoundBinary>(sum.E);

        var text = f.B.Exprs.Synthesize(f.Parse("\"a\" + \"b\""));
        Assert.Equal("ab", text.Const!.S);

        var limit = f.B.Exprs.Synthesize(f.Parse("Box.Limit + 1"));
        Assert.Equal(8, limit.Const!.I);

        var member = f.B.Exprs.Synthesize(f.Parse("Color.Blue"));
        Assert.Equal(6, member.Const!.I);
        Assert.Equal(TypeKind.Enum, member.Type.Kind);

        Assert.Null(f.B.Exprs.Synthesize(f.Parse("n + 1")).Const);
    }

    [Fact]
    public void ConstantOverflowReportsWhereChecked()
    {
        var f = new Fixture();
        int mark = f.Mark();
        f.B.Exprs.Synthesize(f.Parse("2147483647 + 1"));
        Assert.Equal(new List<string> { "CS0220" }, f.Codes(mark));
        mark = f.Mark();
        var wrapped = f.B.Exprs.Synthesize(f.Parse("unchecked(2147483647 + 1)"));
        Assert.Empty(f.Codes(mark));
        Assert.Equal(int.MinValue, wrapped.Const!.I);
    }

    // ---- synthesize and check ----

    [Fact]
    public void SynthesizeGivesTheTypeAnExpressionHasOnItsOwn()
    {
        var f = new Fixture();
        Assert.Equal(TypeKind.Int, f.B.Exprs.Synthesize(f.Parse("b.F + n")).Type.Kind);
        Assert.Equal(TypeKind.Float, f.B.Exprs.Synthesize(f.Parse("n + f")).Type.Kind);
        Assert.Equal(TypeKind.String, f.B.Exprs.Synthesize(f.Parse("s + n")).Type.Kind);
        Assert.Equal(TypeKind.Bool, f.B.Exprs.Synthesize(f.Parse("n < 3 && b != null")).Type.Kind);
        var call = f.B.Exprs.Synthesize(f.Parse("b.Twice(n)"));
        Assert.Equal(TypeKind.Int, call.Type.Kind);
        Assert.IsType<BoundCall>(call.E);
    }

    [Fact]
    public void BoundExpressionPointsToSymbols()
    {
        var f = new Fixture();
        var read = f.B.Exprs.Synthesize(f.Parse("b.F"));
        var field = Assert.IsType<FieldPlace>(read.E);
        Assert.Equal("F", field.Field.Name);
        var local = Assert.IsType<LocalPlace>(field.Recv);
        Assert.Equal("b", local.Local.Name);
        // Parentheses leave no node
        Assert.IsType<LocalPlace>(f.B.Exprs.Synthesize(f.Parse("((n))")).E);
    }

    [Fact]
    public void CheckConvertsToTheTypeOfThePlace()
    {
        var f = new Fixture();
        int mark = f.Mark();
        var value = f.B.Exprs.Check(f.Parse("n"), TypeSym.FloatType);
        Assert.Equal(TypeKind.Float, value.Type.Kind);
        Assert.Equal(TypeKind.Float, value.E.Type.Kind);
        Assert.Empty(f.Codes(mark));
        f.B.Exprs.Check(f.Parse("s"), TypeSym.FloatType);
        Assert.Equal(new List<string> { "CS0029" }, f.Codes(mark));
    }

    [Fact]
    public void SynthesizeTowardAType_GivesItToWhatHasNoTypeOfItsOwn_AndConvertsNothing()
    {
        var f = new Fixture();
        int mark = f.Mark();
        // `default` takes the type of where it goes
        var zero = f.B.Exprs.Synthesize(f.Parse("default"), TypeSym.IntType);
        Assert.Equal(TypeKind.Int, zero.Type.Kind);
        Assert.Equal(0, zero.Const!.I);
        // A value that has a type keeps it: the caller converts it its own way (a cast, an operator, a pattern)
        var n = f.B.Exprs.Synthesize(f.Parse("n"), TypeSym.FloatType);
        Assert.Equal(TypeKind.Int, n.Type.Kind);
        Assert.IsType<LocalPlace>(n.E);
        // Check is that, then the implicit conversion
        Assert.Equal(TypeKind.Float, f.B.Exprs.Check(f.Parse("n"), TypeSym.FloatType).E.Type.Kind);
        Assert.Empty(f.Codes(mark));
    }

    [Fact]
    public void SynthesizeOfAReceiver_LeavesItsConditionalAccessOpenForWhatGoesOn()
    {
        var f = new Fixture();
        int mark = f.Mark();
        // `b?.F` as a value is closed: null when b is null, and an int? (the int the field holds) otherwise
        var closed = f.B.Exprs.Synthesize(f.Parse("b?.F"));
        Assert.IsType<BoundConditionalAccess>(closed.E);
        Assert.Equal(TypeKind.Nullable, closed.Type.Kind);
        // As the receiver of `.F.ToString()` and the like, what follows goes on inside the `?.`
        Assert.IsType<BoundChain>(f.B.Exprs.Synthesize(f.Parse("b?.F"), true).E);
        Assert.Empty(f.Codes(mark));
    }

    [Fact]
    public void CheckGivesATargetTypedExpressionItsType()
    {
        var f = new Fixture();
        var box = f.B.Lookup.Name((NameSyntax)f.Parse("Box")).Type;
        int mark = f.Mark();
        var none = f.B.Exprs.Check(f.Parse("null"), box);
        Assert.Equal("Box", none.E.Type.Name);
        var made = f.B.Exprs.Check(f.Parse("new()"), box);
        Assert.IsType<BoundNew>(made.E);
        Assert.Equal("Box", made.Type.Name);
        Assert.Empty(f.Codes(mark));
    }

    [Fact]
    public void SynthesizeOfWhatHasNoTypeOfItsOwnIsNotAValue()
    {
        var f = new Fixture();
        var group = f.B.Exprs.Synthesize(f.Parse("Pick"));
        Assert.True(group.E is BoundNonValue);
        var lambda = f.B.Exprs.Synthesize(f.Parse("x => x"));
        Assert.True(lambda.E is BoundNonValue);
    }
}
