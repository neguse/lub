using Tcs;

namespace TinyCs.Tests;

// The flow analysis (Flow.cs) on bound trees written here node by node: the state after each kind of node, and the two states after a condition.
// A test declares the tracked local x, runs some nodes, and asks whether a read of x afterwards is reported (CS0165): it is when x is not assigned on every path.
// That the whole compiler decides as C# does is in SelfHostDefiniteAssignmentTests, which compares with Roslyn.
public class FlowTests
{
    private static readonly TypeSym Int = TypeSym.IntType;
    private static readonly TypeSym Bool = TypeSym.BoolType;
    private readonly TypeTable types = Types();

    private static TypeTable Types()
    {
        var t = new TypeTable();
        t.Reset(null);
        return t;
    }

    private static LocalSym Local(string name, TypeSym type, bool tracked)
    {
        var l = new LocalSym(name, type);
        l.Tracked = tracked;
        return l;
    }

    private readonly LocalSym x = Local("x", Int, true);
    private readonly LocalSym y = Local("y", Int, true);
    // What the program does not know: a parameter
    private readonly LocalSym c = Local("c", Bool, false);
    private readonly LocalSym n = Local("n", Int, false);

    private static BoundExpr Lit(int v) => new BoundConst(ConstValue.OfInt(v), Int, BoundPos.None);
    private static BoundExpr Lit(bool v) => new BoundConst(ConstValue.OfBool(v), Bool, BoundPos.None);
    private static LocalPlace Read(LocalSym l) => new LocalPlace(l, l.Type, BoundPos.None);
    // `l = 1`, an int
    private static BoundExpr Set(LocalSym l) => new BoundAssign(Read(l), Lit(1), Int, BoundPos.None);
    // `(l = 1) > 0`, a bool that assigns l when it is evaluated
    private static BoundExpr SetIs(LocalSym l) => new BoundBinary(BoundBinaryOp.IntGt, Set(l), Lit(0), Bool, BoundPos.None);
    private static BoundStat Do(BoundExpr e) => new BoundExprStat(e, BoundPos.None);
    private static BoundBlock Block(params BoundStat[] stats) => new BoundBlock([.. stats]);
    private static BoundExpr And(BoundExpr l, BoundExpr r) => new BoundBinary(BoundBinaryOp.BoolAnd, l, r, Bool, BoundPos.None);
    private static BoundExpr Or(BoundExpr l, BoundExpr r) => new BoundBinary(BoundBinaryOp.BoolOr, l, r, Bool, BoundPos.None);
    private static BoundExpr Not(BoundExpr e) => new BoundUnary(BoundUnaryOp.BoolNot, e, Bool, BoundPos.None);
    private static BoundStat If(BoundExpr cond, BoundBlock then, BoundBlock? otherwise = null) => new BoundIf(cond, then, otherwise, BoundPos.None);
    private static BoundStat Return() => new BoundReturn(null, BoundPos.None);

    // A body of these statements, of a member whose parameters are params
    private static BoundBody Body(BoundStat[] stats, params LocalSym[] parameters)
    {
        var body = new BoundBody(Block(stats), 0, new Anchor(AnchorKind.None, -1, -1, 0), 0);
        body.Locals = [.. parameters];
        return body;
    }

    // The locals of `locals` that a body of these statements reads where they are not assigned
    private static List<string> Unassigned(params BoundStat[] stats)
    {
        var names = new List<string>();
        foreach (var d in Flow.Analyze(Body(stats)).Diagnostics)
        {
            Assert.Equal("CS0165", d.Code);
            names.Add(d.Message.Split('\'')[1]);
        }
        return names;
    }

    // Whether x is assigned after the statements: a read of it then is not reported
    private bool AssignedAfter(params BoundStat[] stats)
    {
        return Unassigned([new BoundLocalDecl(x, null, Int, BoundPos.None), .. stats, Do(Read(x))]).Count == 0;
    }

    // ---- Reads and writes ----

    [Fact]
    public void Read_OfALocalDeclaredWithoutAValue_IsReportedOnce()
    {
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), Do(Read(x)), Do(Read(x))));
    }

    [Fact]
    public void Read_OfALocalThatIsNotTracked_IsNotReported()
    {
        Assert.Empty(Unassigned(Do(Read(n))));
    }

    [Fact]
    public void Declaration_WithAValue_Assigns()
    {
        Assert.Empty(Unassigned(new BoundLocalDecl(x, Lit(1), Int, BoundPos.None), Do(Read(x))));
    }

    [Fact]
    public void Assignment_AssignsAfterItsValue()
    {
        Assert.True(AssignedAfter(Do(Set(x))));
        // `x = x`: the value is read before the write
        Assert.False(AssignedAfter(Do(new BoundAssign(Read(x), Read(x), Int, BoundPos.None))));
    }

    [Fact]
    public void CompoundAssignment_ReadsItsTarget()
    {
        Assert.False(AssignedAfter(Do(new BoundCompoundAssign(BoundBinaryOp.IntAdd, Read(x), Lit(1), null, false, Int, BoundPos.None))));
    }

    [Fact]
    public void OutCall_AssignsItsPlacesAfterTheCall()
    {
        var m = new Symbol(SymKind.Method, "M", Bool);
        var call = new BoundCall(null, m, [], null, null, Bool, BoundPos.None);
        Assert.True(AssignedAfter(Do(new BoundOutCall(call, [Read(x)], Bool, BoundPos.None))));
        // An argument of the call is evaluated before the place is written
        var reads = new BoundCall(null, m, [Read(x)], null, null, Bool, BoundPos.None);
        Assert.False(AssignedAfter(Do(new BoundOutCall(reads, [Read(x)], Bool, BoundPos.None))));
    }

    [Fact]
    public void MultiAssign_EvaluatesTheOperandsOfItsTargetsFirst_AndWritesThemLast()
    {
        var list = new BoundItems([], types.ListOf(Int), BoundPos.None);
        // (x, list[x]) = (1, 2): the index is read before x is written
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None),
            new BoundDeconstruct([Read(x), new IndexerPlace(list, Read(x), Int, BoundPos.None)], Block(), [Lit(1), Lit(2)], BoundPos.None)));
        // (list[x = 1], y) = (x, 2): the right side is evaluated after the operands of the targets
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundLocalDecl(y, null, Int, BoundPos.None),
            new BoundDeconstruct([new IndexerPlace(list, Set(x), Int, BoundPos.None), Read(y)], Block(), [Read(x), Lit(2)], BoundPos.None)));
        // (x, y) = (y, 1): the right side is evaluated before the targets are written
        Assert.Equal(["y"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundLocalDecl(y, null, Int, BoundPos.None),
            new BoundDeconstruct([Read(x), Read(y)], Block(), [Read(y), Lit(1)], BoundPos.None)));
    }

    [Fact]
    public void MultiAssign_AssignsItsTargets()
    {
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundLocalDecl(y, null, Int, BoundPos.None),
            new BoundDeconstruct([Read(x), Read(y)], Block(), [Lit(1), Lit(2)], BoundPos.None), Do(Read(x)), Do(Read(y))));
    }

    // ---- Operands: what an operand assigns is assigned after the node ----

    [Fact]
    public void Operands_AreEvaluated()
    {
        var m = new Symbol(SymKind.Method, "M", Int);
        var f = new Symbol(SymKind.Field, "F", Int);
        var list = types.ListOf(Int);
        BoundExpr[] nodes =
        [
            new BoundCall(null, m, [Set(x)], null, null, Int, BoundPos.None),
            new BoundBuiltinCall(null, m, [Set(x)], null, Int, BoundPos.None),
            new BoundNew(null, [Set(x)], TypeSym.ObjectType, BoundPos.None),
            new BoundBinary(BoundBinaryOp.IntAdd, Lit(1), Set(x), Int, BoundPos.None),
            new BoundUnary(BoundUnaryOp.IntNeg, Set(x), Int, BoundPos.None),
            new BoundConversion(BoundConversionKind.IntToFloat, Set(x), TypeSym.FloatType, BoundPos.None),
            new IndexerPlace(new BoundItems([], list, BoundPos.None), Set(x), Int, BoundPos.None),
            new BoundItems([Lit(1), Set(x)], list, BoundPos.None),
            new BoundNewArray(Set(x), types.ArrayOf(Int), BoundPos.None),
            new BoundTuple([Lit(1), Set(x)], TypeSym.ObjectType, BoundPos.None),
            new BoundInvoke(Read(n), [Set(x)], Int, BoundPos.None),
            new FieldPlace(new BoundSequence([Do(Set(x))], new ThisValue(TypeSym.ObjectType, BoundPos.None), TypeSym.ObjectType, BoundPos.None), f, Int, BoundPos.None),
            new BoundSequence([Do(Set(x))], Lit(1), Int, BoundPos.None),
            new BoundIsPattern(Set(x), new BoundDiscardPattern(BoundPos.None), null, Bool, BoundPos.None),
            new BoundAssign(new IndexerPlace(new BoundItems([], list, BoundPos.None), Set(x), Int, BoundPos.None), Lit(1), Int, BoundPos.None),
        ];
        foreach (var node in nodes) Assert.True(AssignedAfter(Do(node)), node.GetType().Name);
    }

    // ---- Conditions: the state for true and the state for false ----

    [Fact]
    public void And_AssignsItsRightOperandOnlyWhenTrue()
    {
        var cond = And(Read(c), SetIs(x));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(Do(Read(x))))));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(), Block(Do(Read(x))))));
        Assert.False(AssignedAfter(Do(cond)));
    }

    [Fact]
    public void Or_AssignsItsRightOperandOnlyWhenFalse()
    {
        var cond = Or(Read(c), SetIs(x));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(Do(Read(x))))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(), Block(Do(Read(x))))));
        Assert.False(AssignedAfter(Do(cond)));
    }

    [Fact]
    public void Not_SwapsTheStates()
    {
        var cond = Not(And(Read(c), SetIs(x)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(Do(Read(x))))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(cond, Block(), Block(Do(Read(x))))));
    }

    [Fact]
    public void Constant_MakesOneBranchUnreachable()
    {
        // What control does not reach reads nothing, and does not count where paths meet
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(Lit(false), Block(Do(Read(x))))));
        Assert.True(AssignedAfter(If(Lit(true), Block(Do(Set(x))))));
        Assert.True(AssignedAfter(If(Lit(false), Block(), Block(Do(Set(x))))));
        Assert.False(AssignedAfter(If(Lit(false), Block(Do(Set(x))))));
        // `true || (x = 1) > 0`: the right operand is never evaluated, and the false state is not reachable
        Assert.True(AssignedAfter(If(Or(Lit(true), Read(c)), Block(Do(Set(x))))));
    }

    [Fact]
    public void ConstLocal_IsAConstant()
    {
        var yes = Local("yes", Bool, false);
        yes.IsConst = true;
        yes.ConstVal = ConstValue.OfBool(true);
        Assert.True(AssignedAfter(If(Read(yes), Block(Do(Set(x))))));
    }

    [Fact]
    public void Conditional_JoinsItsArms()
    {
        Assert.True(AssignedAfter(Do(new BoundConditional(Read(c), Set(x), Set(x), Int, BoundPos.None))));
        Assert.False(AssignedAfter(Do(new BoundConditional(Read(c), Set(x), Lit(2), Int, BoundPos.None))));
        // The condition's states go to the arms
        Assert.True(AssignedAfter(Do(new BoundConditional(And(Read(c), SetIs(x)), Read(x), Set(x), Int, BoundPos.None))));
    }

    [Fact]
    public void Coalesce_MayNotEvaluateItsRightOperand()
    {
        var obj = TypeSym.ObjectType;
        Assert.False(AssignedAfter(Do(new BoundCoalesce(Read(n), new BoundSequence([Do(Set(x))], Read(n), obj, BoundPos.None), obj, BoundPos.None))));
        Assert.True(AssignedAfter(Do(new BoundCoalesce(new BoundSequence([Do(Set(x))], Read(n), obj, BoundPos.None), Read(n), obj, BoundPos.None))));
        Assert.False(AssignedAfter(Do(new BoundCompoundAssign(BoundBinaryOp.Coalesce, Read(n), new BoundSequence([Do(Set(x))], Read(n), obj, BoundPos.None), null, false, obj, BoundPos.None))));
    }

    // `r?.rest` evaluates r, and rest only when r is not null
    [Fact]
    public void ConditionalAccess_MayNotEvaluateWhatFollows()
    {
        var obj = TypeSym.ObjectType;
        var hole = Local("<b0>", obj, false);
        Assert.False(AssignedAfter(Do(new BoundConditionalAccess(Read(n), hole, new BoundSequence([Do(Set(x))], Read(hole), obj, BoundPos.None), obj, BoundPos.None))));
        Assert.True(AssignedAfter(Do(new BoundConditionalAccess(new BoundSequence([Do(Set(x))], Read(n), obj, BoundPos.None), hole, Read(hole), obj, BoundPos.None))));
    }

    // An object with an initializer evaluates the new object, then each statement of its initializer
    [Fact]
    public void ObjectInit_RunsEachStatementOfItsInitializer()
    {
        var obj = TypeSym.ObjectType;
        var hole = Local("<b0>", obj, false);
        Assert.True(AssignedAfter(Do(new BoundObjectInit(Read(n), hole, [Do(Read(hole)), Do(Set(x))], obj, BoundPos.None))));
        Assert.True(AssignedAfter(Do(new BoundObjectInit(new BoundSequence([Do(Set(x))], Read(n), obj, BoundPos.None), hole, [], obj, BoundPos.None))));
    }

    // ---- Statements ----

    [Fact]
    public void If_JoinsItsBranches()
    {
        Assert.True(AssignedAfter(If(Read(c), Block(Do(Set(x))), Block(Do(Set(x))))));
        Assert.False(AssignedAfter(If(Read(c), Block(Do(Set(x))))));
        // A branch that returns does not count
        Assert.True(AssignedAfter(If(Read(c), Block(Do(Set(x))), Block(Return()))));
    }

    [Fact]
    public void Return_MakesWhatFollowsUnreachable()
    {
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), Return(), Do(Read(x))));
    }

    [Fact]
    public void While_ExitsWithTheFalseStateOrABreak()
    {
        // The body may never run
        Assert.False(AssignedAfter(new BoundWhile(Read(c), Block(Do(Set(x))), null, BoundPos.None)));
        // The condition is always evaluated
        Assert.True(AssignedAfter(new BoundWhile(SetIs(x), Block(), null, BoundPos.None)));
        // `while (true)` leaves only by its breaks
        Assert.True(AssignedAfter(new BoundWhile(Lit(true), Block(Do(Set(x)), new BoundBreak(BoundPos.None)), null, BoundPos.None)));
        Assert.False(AssignedAfter(new BoundWhile(Lit(true), Block(If(Read(c), Block(new BoundBreak(BoundPos.None))), Do(Set(x)), new BoundBreak(BoundPos.None)), null, BoundPos.None)));
        // The body starts with the true state
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundWhile(And(Read(c), SetIs(x)), Block(Do(Read(x))), null, BoundPos.None)));
    }

    [Fact]
    public void For_RunsItsStepAfterTheBodyAndAfterAContinue()
    {
        // for (; c; use(x)) { if (c) continue; x = 1; }: the continue reaches the step without the assignment
        var step = Block(Do(Read(x)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None),
            new BoundWhile(Read(c), Block(If(Read(c), Block(new BoundContinue(BoundPos.None))), Do(Set(x))), step, BoundPos.None)));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundWhile(Read(c), Block(Do(Set(x))), step, BoundPos.None)));
    }

    [Fact]
    public void DoWhile_RunsItsBodyOnce()
    {
        Assert.True(AssignedAfter(new BoundDoWhile(Block(Do(Set(x))), Read(c), BoundPos.None)));
        // A continue goes to the test without the assignment
        Assert.False(AssignedAfter(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(BoundPos.None))), Do(Set(x))), Read(c), BoundPos.None)));
        Assert.False(AssignedAfter(new BoundDoWhile(Block(If(Read(c), Block(new BoundBreak(BoundPos.None))), Do(Set(x))), Read(c), BoundPos.None)));
    }

    [Fact]
    public void Foreach_MayNotRunItsBody()
    {
        var item = Local("item", Int, false);
        var list = new BoundItems([], types.ListOf(Int), BoundPos.None);
        Assert.False(AssignedAfter(new BoundForeach(item, list, Block(Do(Set(x))), BoundPos.None)));
        Assert.False(AssignedAfter(new BoundForeach(item, list, Block(Do(Set(x)), new BoundBreak(BoundPos.None)), BoundPos.None)));
        Assert.True(AssignedAfter(new BoundForeach(item, new BoundSequence([Do(Set(x))], list, list.Type, BoundPos.None), Block(), BoundPos.None)));
    }

    private static BoundCase Case(int v, BoundExpr? when = null) => new BoundCase(new BoundConstPattern((BoundConst)Lit(v), BoundPos.None), null, when);

    private static BoundSwitchSection Section(BoundCase[] cases, bool isDefault, params BoundStat[] body) => new([.. cases], isDefault, Block(body), BoundPos.None);

    [Fact]
    public void Switch_LeavesByItsBreaks_AndWithNoDefaultByNoSection()
    {
        var breaks = new BoundBreak(BoundPos.None);
        // Every section assigns and there is a default
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Set(x)), breaks), Section([], true, Do(Set(x)), breaks)], BoundPos.None)));
        // No default: no section may run
        Assert.False(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Set(x)), breaks)], BoundPos.None)));
        // A section that returns does not count
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, Do(Set(x)), breaks)], BoundPos.None)));
        // The input is evaluated first
        Assert.True(AssignedAfter(new BoundSwitch(Set(x), [Section([Case(1)], false, breaks)], BoundPos.None)));
        // `case _` with no `when` is a default
        var any = new BoundCase(new BoundDiscardPattern(BoundPos.None), null, null);
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([any], false, Do(Set(x)), breaks)], BoundPos.None)));
    }

    [Fact]
    public void Switch_OnAConstant_RunsOnlyTheSectionOfThatConstant()
    {
        var breaks = new BoundBreak(BoundPos.None);
        Assert.True(AssignedAfter(new BoundSwitch(Lit(1), [Section([Case(1)], false, Do(Set(x)), breaks)], BoundPos.None)));
        Assert.False(AssignedAfter(new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Set(x)), breaks)], BoundPos.None)));
        // The section of another constant is not reachable: it reads nothing
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Read(x)), breaks)], BoundPos.None)));
        // With a `when` the case may not match
        Assert.False(AssignedAfter(new BoundSwitch(Lit(1), [Section([Case(1, Read(c))], false, Do(Set(x)), breaks)], BoundPos.None)));
    }

    [Fact]
    public void Switch_When_IsEvaluatedWithTheStateAfterTheInput()
    {
        var breaks = new BoundBreak(BoundPos.None);
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None),
            new BoundSwitch(Read(n), [Section([Case(1, new BoundBinary(BoundBinaryOp.IntGt, Read(x), Lit(0), Bool, BoundPos.None))], false, breaks)], BoundPos.None)));
    }

    [Fact]
    public void Switch_Section_StartsWhereItsCasesMeet()
    {
        var breaks = new BoundBreak(BoundPos.None);
        var q = Local("q", Int, true);
        var typed = new BoundCase(new BoundTypePattern(Int, BoundPos.None), q, null);
        var decl = new BoundLocalDecl(q, null, Int, BoundPos.None);
        var o = Local("o", TypeSym.ObjectType, false);
        // The variable of a case has the input in its section
        Assert.Empty(Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], false, Do(Read(q)), breaks)], BoundPos.None)));
        // Another case, or the default, comes without it
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed, Case(2)], false, Do(Read(q)), breaks)], BoundPos.None)));
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], true, Do(Read(q)), breaks)], BoundPos.None)));
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], false, breaks)], BoundPos.None), Do(Read(q))));
        // What a `when` assigns when it is true is assigned in the section, when every case assigns it
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundSwitch(Read(n), [Section([Case(1, And(Read(c), SetIs(x)))], false, Do(Read(x)), breaks)], BoundPos.None)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundSwitch(Read(n), [Section([Case(1, SetIs(x)), Case(2)], false, Do(Read(x)), breaks)], BoundPos.None)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), new BoundSwitch(Read(n), [Section([Case(1, Or(Read(c), SetIs(x)))], false, Do(Read(x)), breaks)], BoundPos.None)));
        // The variable is assigned in the `when` of its case
        var reads = new BoundCase(new BoundTypePattern(Int, BoundPos.None), q, new BoundBinary(BoundBinaryOp.IntGt, Read(q), Lit(0), Bool, BoundPos.None));
        Assert.Empty(Unassigned(decl, new BoundSwitch(Read(o), [Section([reads], false, breaks)], BoundPos.None)));
    }

    [Fact]
    public void Is_AssignsItsVariableWhenThePatternMatched()
    {
        var q = Local("q", Int, true);
        var o = Local("o", TypeSym.ObjectType, false);
        var decl = new BoundLocalDecl(q, null, Int, BoundPos.None);
        var test = new BoundIsPattern(Read(o), new BoundTypePattern(Int, BoundPos.None), q, Bool, BoundPos.None);
        Assert.Empty(Unassigned(decl, If(test, Block(Do(Read(q))))));
        Assert.Equal(["q"], Unassigned(decl, If(test, Block(), Block(Do(Read(q))))));
        Assert.Equal(["q"], Unassigned(decl, If(test, Block()), Do(Read(q))));
        Assert.Equal(["q"], Unassigned(decl, Do(test), Do(Read(q))));
        Assert.Empty(Unassigned(decl, If(Not(test), Block(Return())), Do(Read(q))));
        Assert.Empty(Unassigned(decl, Do(new BoundConditional(test, Read(q), Lit(0), Int, BoundPos.None))));
        Assert.Empty(Unassigned(decl, If(And(test, new BoundBinary(BoundBinaryOp.IntGt, Read(q), Lit(0), Bool, BoundPos.None)), Block())));
        // A pattern that matches every input is never false: `n is var q`, `n is int q` on an int
        Assert.Empty(Unassigned(decl, Do(new BoundIsPattern(Read(n), new BoundDiscardPattern(BoundPos.None), q, Bool, BoundPos.None)), Do(Read(q))));
        Assert.Empty(Unassigned(decl, Do(new BoundIsPattern(Read(n), new BoundTypePattern(Int, BoundPos.None), q, Bool, BoundPos.None)), Do(Read(q))));
        var maybe = Local("m", types.NullableOf(Int), false);
        Assert.Equal(["q"], Unassigned(decl, Do(new BoundIsPattern(Read(maybe), new BoundTypePattern(Int, BoundPos.None), q, Bool, BoundPos.None)), Do(Read(q))));
    }

    [Fact]
    public void SwitchValue_JoinsItsArms()
    {
        var any = new BoundCase(new BoundDiscardPattern(BoundPos.None), null, null);
        Assert.True(AssignedAfter(Do(new BoundSwitchExpr(Read(n), [new BoundSwitchArm(Case(1), Set(x)), new BoundSwitchArm(any, Set(x))], Int, BoundPos.None))));
        Assert.False(AssignedAfter(Do(new BoundSwitchExpr(Read(n), [new BoundSwitchArm(Case(1), Set(x)), new BoundSwitchArm(any, Lit(2))], Int, BoundPos.None))));
        // The value of an arm is evaluated when its case matched: its variable has the input
        var q = Local("q", Int, true);
        var typed = new BoundCase(new BoundTypePattern(Int, BoundPos.None), q, null);
        Assert.Empty(Unassigned(new BoundLocalDecl(q, null, Int, BoundPos.None), Do(new BoundSwitchExpr(Read(n), [new BoundSwitchArm(typed, Read(q)), new BoundSwitchArm(any, Lit(2))], Int, BoundPos.None))));
        // The value of an arm is evaluated when its `when` is true
        Assert.True(AssignedAfter(Do(new BoundSwitchExpr(Read(n), [new BoundSwitchArm(Case(1, And(Read(c), SetIs(x))), Read(x)), new BoundSwitchArm(any, Set(x))], Int, BoundPos.None))));
    }

    [Fact]
    public void LabeledStatement_IsLeftByItsLeaves()
    {
        var end = new BoundLabel();
        Assert.True(AssignedAfter(new BoundLabeled(end, Block(Do(Set(x)), If(Read(c), Block(new BoundLeave(end, BoundPos.None)))), BoundPos.None)));
        Assert.False(AssignedAfter(new BoundLabeled(end, Block(If(Read(c), Block(new BoundLeave(end, BoundPos.None))), Do(Set(x))), BoundPos.None)));
    }

    // ---- What control reaches ----

    private static bool EndReachable(params BoundStat[] stats) => Reach.EndReachable(Block(stats));

    [Fact]
    public void End_IsReachedUnlessEveryPathJumps()
    {
        Assert.True(EndReachable());
        Assert.False(EndReachable(Return()));
        Assert.True(EndReachable(If(Read(c), Block(Return()))));
        Assert.False(EndReachable(If(Read(c), Block(Return()), Block(Return()))));
        // What follows a return is not reached, and does not make the end reached
        Assert.False(EndReachable(Return(), Do(Read(n))));
    }

    [Fact]
    public void OnlyAConditionThatIsAConstantAsAWhole_DecidesWhatIsReached()
    {
        Assert.False(EndReachable(If(Lit(true), Block(Return()))));
        Assert.True(EndReachable(If(Lit(false), Block(Return()))));
        Assert.False(EndReachable(If(Lit(false), Block(), Block(Return()))));
        // `c || true` is not a constant: control reaches the code after the if, where every local counts as assigned
        Assert.True(EndReachable(If(Or(Read(c), Lit(true)), Block(Return()))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), If(Or(Read(c), Lit(true)), Block(Return())), Do(Read(x))));
        Assert.True(EndReachable(new BoundWhile(Or(Read(c), Lit(true)), Block(), null, BoundPos.None)));
    }

    [Fact]
    public void Loop_EndsWhenItsConditionCanBeFalseOrABreakIsReached()
    {
        var breaks = new BoundBreak(BoundPos.None);
        Assert.True(EndReachable(new BoundWhile(Read(c), Block(Return()), null, BoundPos.None)));
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(), null, BoundPos.None)));
        Assert.True(EndReachable(new BoundWhile(Lit(true), Block(If(Read(c), Block(breaks))), null, BoundPos.None)));
        // A break control does not reach does not end the loop
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(Return(), breaks), null, BoundPos.None)));
        // A break of an inner loop, and one in a function value, is not a break of this loop
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(new BoundWhile(Read(c), Block(breaks), null, BoundPos.None)), null, BoundPos.None)));
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(new BoundWhile(Lit(true), Block(breaks), null, BoundPos.None)), TypeSym.ObjectType, BoundPos.None))), null, BoundPos.None)));
        Assert.False(EndReachable(new BoundDoWhile(Block(), Lit(true), BoundPos.None)));
        Assert.False(EndReachable(new BoundDoWhile(Block(Return()), Read(c), BoundPos.None)));
        // do { if (c) continue; return; } while (c): the continue reaches the test
        Assert.True(EndReachable(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(BoundPos.None))), Return()), Read(c), BoundPos.None)));
        Assert.False(EndReachable(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(BoundPos.None))), Return()), Lit(true), BoundPos.None)));
        Assert.True(EndReachable(new BoundForeach(Local("item", Int, false), new BoundItems([], types.ListOf(Int), BoundPos.None), Block(Return()), BoundPos.None)));
    }

    [Fact]
    public void Switch_EndsWhenNoSectionMayRunOrABreakIsReached()
    {
        var breaks = new BoundBreak(BoundPos.None);
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, Return())], BoundPos.None)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return())], BoundPos.None)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, breaks)], BoundPos.None)));
        // A case whose pattern matches every input, with no `when`, is a default: `case var q`, `case int q` on an int
        var q = Local("q", Int, true);
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([new BoundCase(new BoundDiscardPattern(BoundPos.None), q, null)], false, Return())], BoundPos.None)));
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([new BoundCase(new BoundTypePattern(Int, BoundPos.None), q, null)], false, Return())], BoundPos.None)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([new BoundCase(new BoundTypePattern(Int, BoundPos.None), q, Read(c))], false, Return())], BoundPos.None)));
        // A break of a loop in a section is not a break of the switch
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([], true, new BoundWhile(Read(c), Block(breaks), null, BoundPos.None), Return())], BoundPos.None)));
        // On a constant: the section of that constant always runs, and the others are not reached
        Assert.False(EndReachable(new BoundSwitch(Lit(1), [Section([Case(1)], false, Return())], BoundPos.None)));
        Assert.True(EndReachable(new BoundSwitch(Lit(2), [Section([Case(1)], false, Return())], BoundPos.None)));
        Assert.False(EndReachable(new BoundSwitch(Lit(3), [Section([Case(1)], false, breaks), Section([], true, Return())], BoundPos.None)));
        Assert.True(EndReachable(new BoundSwitch(Lit(1), [Section([Case(1, Read(c))], false, Return())], BoundPos.None)));
    }

    [Fact]
    public void SwitchSection_MustNotReachItsEnd()
    {
        var breaks = new BoundBreak(BoundPos.None);
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Read(n))), Section([Case(2)], false, breaks)], BoundPos.None)));
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, If(Read(c), Block(breaks)))], BoundPos.None)));
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, new BoundWhile(Lit(true), Block(breaks), null, BoundPos.None))], BoundPos.None)));
        Assert.Empty(Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, If(Read(c), Block(breaks), Block(Return())))], BoundPos.None)));
        Assert.Empty(Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, new BoundWhile(Lit(true), Block(), null, BoundPos.None))], BoundPos.None)));
        // A section control does not reach does not reach its end
        Assert.Empty(Codes(Return(), new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Read(n)))], BoundPos.None)));
        Assert.Empty(Codes(new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Read(n)))], BoundPos.None)));
    }

    [Fact]
    public void NoMatch_IsNotLeft()
    {
        Assert.False(EndReachable(new BoundNoMatch(BoundPos.None)));
    }

    // ---- Out parameters ----

    [Fact]
    public void OutParameter_IsAssignedBeforeAReturn_AndBeforeItIsRead()
    {
        var r = Local("r", Int, true);
        r.IsParam = true;
        r.IsOut = true;
        List<string> Check(params BoundStat[] stats)
        {
            var flow = Flow.Analyze(Body(stats, r));
            var codes = new List<string>();
            foreach (var d in flow.Diagnostics) codes.Add(d.Code);
            if (flow.UnassignedAtEnd.Contains(r)) codes.Add("end");
            return codes;
        }
        Assert.Equal(["CS0177"], Check(Return()));
        Assert.Empty(Check(Do(Set(r)), Return()));
        Assert.Equal(["CS0177"], Check(If(Read(c), Block(Do(Set(r)))), Return()));
        Assert.Equal(["end"], Check());
        Assert.Empty(Check(Do(Set(r))));
        Assert.Equal(["end"], Check(If(Read(c), Block(Do(Set(r))))));
        Assert.Equal(["CS0269"], Check(Do(Read(r)), Do(Set(r))));
        // A return control does not reach, and the return of a function value, is not a return of the body
        Assert.Empty(Check(Do(Set(r)), Return(), Return()));
        Assert.Empty(Check(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Return()), TypeSym.ObjectType, BoundPos.None)), Do(Set(r))));
    }

    // ---- Function values ----

    private static List<string> Codes(params BoundStat[] stats)
    {
        var codes = new List<string>();
        foreach (var d in Flow.Analyze(Body(stats)).Diagnostics) codes.Add(d.Code);
        return codes;
    }

    [Fact]
    public void Lambda_ThatGivesAValue_MustNotReachItsEnd()
    {
        var gives = types.Delegate([], Int);
        var givesNone = types.Delegate([], TypeSym.VoidType);
        Assert.Equal(["CS1643"], Codes(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(), gives, BoundPos.None))));
        Assert.Empty(Codes(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(new BoundReturn(Lit(1), BoundPos.None)), gives, BoundPos.None))));
        Assert.Empty(Codes(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(), givesNone, BoundPos.None))));
        Assert.Empty(Codes(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(new BoundWhile(Lit(true), Block(), null, BoundPos.None)), gives, BoundPos.None))));
        // The body is a body of its own: control reaches its start also where control does not reach the value, and the end of its body is not an end of the body around it
        Assert.Equal(["CS1643"], Codes(Return(), Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(), gives, BoundPos.None))));
        Assert.True(EndReachable(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Return()), givesNone, BoundPos.None))));
    }

    [Fact]
    public void Lambda_StartsWithTheStateWhereItIsMade_AndAssignsNothingOutside()
    {
        var fn = TypeSym.ObjectType;
        // () => use(x) made before x is assigned
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Do(Read(x))), fn, BoundPos.None)), Do(Set(x))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, BoundPos.None), Do(Set(x)), Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Do(Read(x))), fn, BoundPos.None))));
        // () => { x = 1; } assigns nothing where it is made
        Assert.False(AssignedAfter(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Do(Set(x))), fn, BoundPos.None))));
        // A return and a break in the body stay in it
        Assert.True(AssignedAfter(new BoundWhile(Lit(true), Block(Do(new BoundLambda(new LambdaSym(BoundPos.None), [], Block(Return()), fn, BoundPos.None)), Do(Set(x)), new BoundBreak(BoundPos.None)), null, BoundPos.None)));
    }

    // ---- A function of one bound body ----

    // A body of each member says one thing the flow analysis decides
    private const string Program = """
        using System;
        public static class P
        {
            static bool Flag;
            public static int Gives(bool c) { if (c) return 1; }
            public static int G { get { if (Flag) return 1; } }
            public static void Reads(bool c) { int x; if (c) x = 1; Console.WriteLine(x); }
            public static void Early(bool c, out int r) { if (c) return; r = 1; }
            public static void Never(bool c, out int r) { if (c) r = 1; }
            public static void ReadOut(out int r) { int v = r; r = v; }
            public static void Falls(int k) { switch (k) { case 1: Console.WriteLine(k); case 2: break; } }
            public static void Lambda() { Func<int> f = () => { }; }
            public static void Main() { }
        }
        """;

    private static (List<Diagnostic> Reported, Session Declarations) Compiled(string source)
    {
        var inputs = new TcsInputs();
        inputs.Source("p.cs", source);
        var session = new Session("") { KeepDeclarations = true };
        inputs.AddTo(session);
        var reported = session.Compile().Diagnostics;
        return (reported, session);
    }

    private static BoundBody BodyOf(Session c, string member)
    {
        var m = c.Declarations!.Symbols.Types.Single(t => t.Name == "P").Members.Single(x => x.Name == member);
        return (member == "G" ? c.Bodies!.Getter(m) : c.Bodies!.Body(m))!;
    }

    // What the analysis of a body gives: the code of each diagnostic (with its position in the body and its message when detailed),
    // whether control reaches the end, and the out parameters unassigned there
    private static string Says(BoundBody body, bool detailed = false)
    {
        var flow = Flow.Analyze(body);
        var said = flow.Diagnostics.Select(d => detailed ? d.Code + "@" + d.Pos + " " + d.Message : d.Code).ToList();
        if (flow.EndReachable) said.Add("end");
        said.AddRange(flow.UnassignedAtEnd.Select(l => "unassigned " + l.Name));
        return string.Join(" | ", said);
    }

    [Fact]
    public void FlowAnalysis_IsAFunctionOfOneBoundBody()
    {
        var (reported, c) = Compiled(Program);
        var expected = new (string Member, string Says)[]
        {
            ("Gives", "end"),
            ("G", "end"),
            ("Reads", "CS0165 | end"),
            ("Early", "CS0177 | end"),
            ("Never", "end | unassigned r"),
            ("ReadOut", "CS0269 | end"),
            ("Falls", "CS0163 | end"),
            ("Lambda", "CS1643 | end"),
        };
        // After the compile, when nothing of the binder is left, and in the reverse order: each body says what it says, every time, and stays as it was
        foreach (var (member, says) in expected.Reverse())
        {
            var body = BodyOf(c, member);
            var tree = body.Bound();
            Assert.Equal(says, Says(body));
            Assert.Equal(says, Says(body));
            Assert.Equal(tree, body.Bound());
        }
        // The compile reports what the analysis gives, at the position in the body it gives
        foreach (var (member, _) in expected)
        {
            var body = BodyOf(c, member);
            foreach (var d in Flow.Analyze(body).Diagnostics)
            {
                var at = c.Declarations!;
                Assert.Contains(reported, r => r.Code == d.Code && r.File == at.File(body.Where) && r.Pos == at.Pos(body.Where, body.Start + d.Pos, 0));
            }
        }
        Assert.Equal(2, reported.Count(r => r.Code == "CS0161"));
        Assert.Equal(2, reported.Count(r => r.Code == "CS0177"));
        // The same bodies further down the file, bound by another compile: an equal tree gives an equal answer, positions in the body included
        var (_, moved) = Compiled("// The same program, three lines down\n\n\n" + Program);
        foreach (var (member, _) in expected)
        {
            BoundBody a = BodyOf(c, member), b = BodyOf(moved, member);
            // The body moved in its file, and keeps where it is relative to its declaration
            Assert.NotEqual(c.Declarations!.Pos(a.Where, a.Start, 0), moved.Declarations!.Pos(b.Where, b.Start, 0));
            Assert.Equal(a.Where, b.Where);
            Assert.Equal(a.Start, b.Start);
            Assert.Equal(a.Bound(), b.Bound());
            Assert.Equal(Says(a, true), Says(b, true));
        }
    }
}
