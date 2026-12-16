using Tcs;

namespace TinyCs.Tests;

// What the generated code of the node families gives the passes that use it (Compiler/BoundNodes.cs from Bound.cs, Compiler/IlNodes.cs from Il.cs):
// the hash of a tree, the rewriter that keeps what it does not change, and the verifier of each stage.
public class NodeFamilyTests
{
    // Same is F's text at another place of the file, Moved is F with other trivia between its tokens, Shifted is F with parentheses that make no node,
    // and the bodies after it differ from F in one thing each
    private const string Program = """
        public static class P
        {
            public static int F(int a) { int b = a + 1; if (b > 5) return b; return a * 2; }
            public static int Same(int a) { int b = a + 1; if (b > 5) return b; return a * 2; }
            public static int Moved(int a) { int b = a + 1;  if (b > 5) return b; return a * 2; }
            public static int Shifted(int a) { int b = (a) + 1; if (b > 5) return b; return a * 2; }
            public static int Renamed(int a) { int c = a + 1; if (c > 5) return c; return a * 2; }
            public static int Constant(int a) { int b = a + 1; if (b > 6) return b; return a * 2; }
            public static int Operator(int a) { int b = a + 1; if (b >= 5) return b; return a * 2; }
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

    private static Symbol Method(Session c, string name) => c.Declarations!.Symbols.Types.Single(t => t.Name == "P").Members.Single(m => m.Name == name);

    private static BoundBlock Body(Session c, string name) => c.Bodies!.Body(Method(c, name))!.Block!;

    private static Hash128 HashOf(BoundBlock body)
    {
        var h = new BoundHash();
        h.Tree(body);
        return h.Finish();
    }

    private static Hash128 HashOf(Session c, string name) => HashOf(Body(c, name));

    [Fact]
    public void TheSameBodyAtAnotherPlace_HasTheSameHash()
    {
        var c = Bound(Program);
        Assert.Equal(HashOf(c, "F"), HashOf(c, "Same"));
    }

    // A position of the tree counts tokens, not bytes: other trivia between the tokens of a body gives the same tree
    [Fact]
    public void TheSameBodyWithOtherTrivia_HasTheSameHash()
    {
        var c = Bound(Program);
        Assert.Equal(HashOf(c, "F"), HashOf(c, "Moved"));
    }

    [Theory]
    [InlineData("Renamed")]
    [InlineData("Constant")]
    [InlineData("Operator")]
    public void ABodyThatDiffersInOneThing_HasAnotherHash(string other)
    {
        var c = Bound(Program);
        Assert.NotEqual(HashOf(c, "F"), HashOf(c, other));
    }

    [Fact]
    public void AWalkThatHashesEachNodeInTheOrderOfEach_GivesTheHashOfTheTree()
    {
        var c = Bound(Program);
        var body = Body(c, "F");
        var walked = new BoundHash();
        void Walk(object node)
        {
            walked.Members(node);
            BoundNodes.Each(node, Walk);
        }
        Walk(body);
        Assert.Equal(HashOf(c, "F"), walked.Finish());
    }

    // Gives every child back, or replaces the int literal From with To
    private sealed class Literals(int from, int to) : BoundRewriter
    {
        public BoundExpr Expr(BoundExpr e)
        {
            if (e is BoundConst lit && lit.Value.Kind == ConstKind.Int && lit.Value.I == from) return lit with { Value = ConstValue.OfInt(to) };
            return BoundRewrite.Expr(e, this);
        }

        public Place Place(Place p) => BoundRewrite.Place(p, this);
        public BoundStat Stat(BoundStat s) => BoundRewrite.Stat(s, this);
        public BoundBlock Block(BoundBlock b) => BoundRewrite.Block(b, this);
        public BoundPattern Pattern(BoundPattern p) => BoundRewrite.Pattern(p, this);
    }

    [Fact]
    public void ARewriterThatChangesNothing_GivesTheTreeItself()
    {
        var c = Bound(Program);
        var body = Body(c, "F");
        Assert.Same(body, new Literals(7, 8).Block(body));
    }

    [Fact]
    public void ARewriterThatChangesOneNode_KeepsTheStatementsAroundIt_AndGivesTheTreeOfThatChange()
    {
        var c = Bound(Program);
        var body = Body(c, "F");
        var changed = new Literals(5, 6).Block(body);
        Assert.NotSame(body, changed);
        // `int b = a + 1;` and `return a * 2;` have no 5 in them
        // `int b = a + 1;` and `return a * 2;` have no 2 in them
        Assert.Same(body.Stats[0], changed.Stats[0]);
        Assert.Same(body.Stats[2], changed.Stats[2]);
        Assert.NotSame(body.Stats[1], changed.Stats[1]);
        Assert.Equal(HashOf(c, "Constant"), HashOf(changed));
    }

    private static readonly TypeSym Int = TypeSym.IntType;

    private static BoundExpr Lit(int v) => new BoundConst(ConstValue.OfInt(v), Int, BoundPos.None);

    [Fact]
    public void AKindThatAPassRemoves_IsNotInATreeOfTheStageAfterIt()
    {
        var x = new LocalSym("x", Int);
        var compound = new BoundExprStat(new BoundCompoundAssign(BoundBinaryOp.IntAdd, new LocalPlace(x, Int, BoundPos.None), Lit(1), null, false, Int, BoundPos.None), BoundPos.None);
        // Inside a function value too
        var lambda = new BoundExprStat(new BoundLambda(new LambdaSym(BoundPos.None), [], new BoundBlock([compound]), Int, BoundPos.None), BoundPos.None);
        var tree = new BoundBlock([new BoundLocalDecl(x, Lit(0), Int, BoundPos.None), lambda]);
        Assert.Equal("", BoundVerifier.Violation(BoundStage.Bound, tree));
        Assert.Equal("", BoundVerifier.Violation(BoundStage.Core, tree));
        Assert.Equal("BoundCompoundAssign is not in a tree of the stage Ordered", BoundVerifier.Violation(BoundStage.Ordered, tree));
    }

    [Fact]
    public void AKindThatAPassAdds_IsNotInATreeOfTheStageBeforeIt()
    {
        var tree = new BoundBlock([new BoundLabeled(new BoundLabel(), new BoundBlock([new BoundLeave(new BoundLabel(), BoundPos.None)]), BoundPos.None)]);
        Assert.Equal("BoundLabeled is not in a tree of the stage Bound", BoundVerifier.Violation(BoundStage.Bound, tree));
        Assert.Equal("", BoundVerifier.Violation(BoundStage.Core, tree));
    }

    // The exit form of order (OrderCheck): an operation is only the whole value of a statement. An element read faults, so it is an operation:
    // the value of a local, but not an operand of an addition
    [Fact]
    public void AnOperationThatIsNotTheWholeValueOfItsStatement_IsNotOfTheExitFormOfOrder()
    {
        var a = new LocalSym("a", Int);
        var t = new LocalSym("t", Int);
        BoundExpr Element() => new ElementPlace(new LocalPlace(a, Int, BoundPos.None), Lit(0), Int, BoundPos.None);
        var held = new BoundBlock([new BoundLocalDecl(t, Element(), Int, BoundPos.None),
            new BoundReturn(new BoundBinary(BoundBinaryOp.IntAdd, new LocalPlace(t, Int, BoundPos.None), Lit(1), Int, BoundPos.None), BoundPos.None)]);
        Assert.Equal("", OrderCheck.Violation(held));
        var inside = new BoundBlock([new BoundReturn(new BoundBinary(BoundBinaryOp.IntAdd, Element(), Lit(1), Int, BoundPos.None), BoundPos.None)]);
        Assert.Equal("an operation is not the whole value of its statement: ElementPlace", OrderCheck.Violation(inside));
        // Nor the condition of an if
        var cond = new BoundBlock([new BoundIf(new BoundBinary(BoundBinaryOp.IntEq, Element(), Lit(1), TypeSym.BoolType, BoundPos.None), new BoundBlock([]), null, BoundPos.None)]);
        Assert.Equal("an operation is not the whole value of its statement: ElementPlace", OrderCheck.Violation(cond));
    }

    // After value semantics a value of a mutable struct is a value of its own at every copy point (CopyCheck): the tree the pass gives holds it,
    // and the same tree before the pass, where a local and the value returned are read from another local, does not
    [Fact]
    public void AValueOfAStructAtACopyPoint_IsAValueOfItsOwn()
    {
        var c = Bound("""
            public struct S { public int X; }
            public static class P
            {
                public static S F(S s) { var t = s; t.X = 1; return t; }
                public static void Main() { }
            }
            """);
        var core = new Desugar(c.Declarations!.Interner).Body(Body(c, "F"));
        var ordered = new Order(false).Body(core);
        Assert.Equal("", CopyCheck.Violation(new ValueSemantics().Body(ordered)));
        Assert.Equal("the initial value of t of a struct is not a value of its own: LocalPlace", CopyCheck.Violation(ordered));
        var returned = new BoundBlock([ordered.Stats[ordered.Stats.Count - 1]]);
        Assert.Equal("a returned value of a struct is not a value of its own: LocalPlace", CopyCheck.Violation(returned));
    }

    // The KeyValuePair a foreach reads from the slot of a Dictionary is a value of its own where the loop variable takes it (CopyCheck):
    // the Dictionary can write the slot later, and the variable keeps the pair it was given
    [Fact]
    public void APairReadFromTheSlotOfADictionary_IsAValueOfItsOwn()
    {
        var c = Bound("""
            using System.Collections.Generic;
            public static class P
            {
                public static int F(Dictionary<int, int> d) { int s = 0; foreach (var kv in d) s += kv.Value; return s; }
                public static void Main() { }
            }
            """);
        var core = new Desugar(c.Declarations!.Interner).Body(Body(c, "F"));
        var ordered = new Order(false).Body(core);
        Assert.Equal("", CopyCheck.Violation(new ValueSemantics().Body(ordered)));
        Assert.Equal("the initial value of kv of a struct is not a value of its own: BoundOp", CopyCheck.Violation(ordered));
    }

    // A local a desugar rule adds is declared at the top of the sequence, scope, labeled statement or loop the rule makes, and read only inside it (Desugar.Violation).
    // The rules of `??` and of a switch keep to it; a rule that declares its temporary in the block around its statement, or reads it after its sequence, does not
    [Fact]
    public void ALocalADesugarRuleAdds_IsReadOnlyInsideTheNodeThatDeclaresIt()
    {
        var c = Bound("""
            public static class P
            {
                static object A() { return null; }
                public static object Either(object b) { return A() ?? b; }
                public static int Choose(int n) { switch (n) { case 1: return 2; } return 0; }
                public static void Main() { }
            }
            """);
        foreach (var name in new[] { "Either", "Choose" })
        {
            var closed = Body(c, name);
            Assert.Equal("", Desugar.Violation(closed, new Desugar(c.Declarations!.Interner).Body(closed)));
        }
        var either = Body(c, "Either");
        var seq = Assert.IsType<BoundSequence>(Assert.IsType<BoundReturn>(new Desugar(c.Declarations!.Interner).Body(either).Stats[0]).Value);
        var held = Assert.IsType<BoundLocalDecl>(seq.Before[0]);
        var hoisted = new BoundBlock([held, new BoundReturn(seq.Value, BoundPos.None)]);
        Assert.Equal("the local <p0> a rule added is declared outside a sequence, a scope, a labeled statement and a loop", Desugar.Violation(either, hoisted));
        var leaked = new BoundBlock([new BoundExprStat(seq, BoundPos.None), new BoundReturn(new LocalPlace(held.Local, held.Local.Type, BoundPos.None), BoundPos.None)]);
        Assert.Equal("the local <p0> a rule added is read outside the node that declares it", Desugar.Violation(either, leaked));
    }

    // Every body of tcs itself, the largest program the tests have, goes through each pass and the verifier of the stage the pass gives (IlExport, with Session.VerifyStages),
    // and the trees of order and copy through the check of the exit form of order (OrderCheck): a tree that fails one is an internal error of the export
    [Fact]
    public void EveryCorpusBody_PassesEveryStageVerifier()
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
        session.VerifyStages = true;
        var result = session.Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics.Take(5)));
        Assert.Empty(result.Export!.InternalErrors);
    }

    // ---- IL ----

    private static ExportResult Exported(string program)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", program);
        var result = TcsCompile.IlSession(inputs).Compile();
        Assert.True(result.Ok, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Export!.InternalErrors);
        return result.Export!;
    }

    private static Hash128 IlHashOf(ExportResult export, string name, bool positions = true)
    {
        var m = export.Classes.Single(c => export.Labels.Name(c.Id) == "P").Methods.Single(x => export.Labels.ShortName(x.Id) == name);
        var h = new IlHash(positions);
        h.Tree(m.Body!);
        return h.Finish();
    }

    // A position of the IL counts tokens from the first token of the body, as the bound tree's does: other trivia between the tokens gives the same IL,
    // and a token more before a statement (the parentheses, which make no node) moves the statements after it
    [Fact]
    public void TheIlOfTheSameBodyAtAnotherPlace_HasTheSameHash_AndOfAnotherBody_AnotherOne()
    {
        var export = Exported(Program);
        Assert.Equal(IlHashOf(export, "F"), IlHashOf(export, "Same"));
        Assert.Equal(IlHashOf(export, "F"), IlHashOf(export, "Moved"));
        Assert.NotEqual(IlHashOf(export, "F"), IlHashOf(export, "Renamed"));
        Assert.NotEqual(IlHashOf(export, "F"), IlHashOf(export, "Constant"));
        Assert.NotEqual(IlHashOf(export, "F"), IlHashOf(export, "Operator"));
        Assert.NotEqual(IlHashOf(export, "F"), IlHashOf(export, "Shifted"));
        Assert.Equal(IlHashOf(export, "F", false), IlHashOf(export, "Shifted", false));
    }
}
