using Tcs;

namespace TinyCs.Tests;

// The flow analysis (Flow.cs) on bound trees written here node by node: the state after each kind of node, and the two states after a condition.
// A test declares the tracked local x, runs some nodes, and asks whether a read of x afterwards is reported (CS0165): it is when x is not assigned on every path.
// That the whole compiler decides as C# does is in SelfHostDefiniteAssignmentTests, which compares with Roslyn.
public class FlowTests
{
    private static readonly TypeSym Int = TypeSym.IntType;
    private static readonly TypeSym Bool = TypeSym.BoolType;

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

    private static BoundExpr Lit(int v) => new BoundLiteral(ConstValue.OfInt(v), Int, null);
    private static BoundExpr Lit(bool v) => new BoundLiteral(ConstValue.OfBool(v), Bool, null);
    private static BoundExpr Read(LocalSym l) => new BoundLocal(l, l.Type, null);
    // `l = 1`, an int
    private static BoundExpr Set(LocalSym l) => new BoundAssign(Read(l), Lit(1), Int, null);
    // `(l = 1) > 0`, a bool that assigns l when it is evaluated
    private static BoundExpr SetIs(LocalSym l) => new BoundBinary(BoundBinaryOp.IntGt, Set(l), Lit(0), Bool, null);
    private static BoundStat Do(BoundExpr e) => new BoundExprStat(e, null);
    private static BoundBlock Block(params BoundStat[] stats) => new BoundBlock([.. stats]);
    private static BoundExpr And(BoundExpr l, BoundExpr r) => new BoundBinary(BoundBinaryOp.BoolAnd, l, r, Bool, null);
    private static BoundExpr Or(BoundExpr l, BoundExpr r) => new BoundBinary(BoundBinaryOp.BoolOr, l, r, Bool, null);
    private static BoundExpr Not(BoundExpr e) => new BoundUnary(BoundUnaryOp.BoolNot, e, Bool, null);
    private static BoundStat If(BoundExpr cond, BoundBlock then, BoundBlock? otherwise = null) => new BoundIf(cond, then, otherwise, null);
    private static BoundStat Return() => new BoundReturn(null, null);

    // The locals of `locals` that a body of these statements reads where they are not assigned
    private static List<string> Unassigned(params BoundStat[] stats)
    {
        var diags = new Diagnostics();
        new Flow(diags).Body(Block(stats), null);
        var names = new List<string>();
        foreach (var d in diags.Items)
        {
            Assert.Equal("CS0165", d.Code);
            names.Add(d.Message.Split('\'')[1]);
        }
        return names;
    }

    // Whether x is assigned after the statements: a read of it then is not reported
    private bool AssignedAfter(params BoundStat[] stats)
    {
        return Unassigned([new BoundLocalDecl(x, null, Int, null), .. stats, Do(Read(x))]).Count == 0;
    }

    // ---- Reads and writes ----

    [Fact]
    public void Read_OfALocalDeclaredWithoutAValue_IsReportedOnce()
    {
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), Do(Read(x)), Do(Read(x))));
    }

    [Fact]
    public void Read_OfALocalThatIsNotTracked_IsNotReported()
    {
        Assert.Empty(Unassigned(Do(Read(n))));
    }

    [Fact]
    public void Declaration_WithAValue_Assigns()
    {
        Assert.Empty(Unassigned(new BoundLocalDecl(x, Lit(1), Int, null), Do(Read(x))));
    }

    [Fact]
    public void Assignment_AssignsAfterItsValue()
    {
        Assert.True(AssignedAfter(Do(Set(x))));
        // `x = x`: the value is read before the write
        Assert.False(AssignedAfter(Do(new BoundAssign(Read(x), Read(x), Int, null))));
    }

    [Fact]
    public void CompoundAssignment_ReadsItsTarget()
    {
        Assert.False(AssignedAfter(Do(new BoundCompoundAssign(BoundBinaryOp.IntAdd, Read(x), Lit(1), null, false, Int, null))));
    }

    [Fact]
    public void OutCall_AssignsItsPlacesAfterTheCall()
    {
        var m = new Symbol(SymKind.Method, "M", Bool);
        var call = new BoundCall(null, m, [], null, null, Bool, null);
        Assert.True(AssignedAfter(Do(new BoundOutCall(call, [Read(x)], Bool, null))));
        // An argument of the call is evaluated before the place is written
        var reads = new BoundCall(null, m, [Read(x)], null, null, Bool, null);
        Assert.False(AssignedAfter(Do(new BoundOutCall(reads, [Read(x)], Bool, null))));
    }

    [Fact]
    public void MultiAssign_EvaluatesTheOperandsOfItsTargetsFirst_AndWritesThemLast()
    {
        var list = new BoundItems([], TypeSym.ListOf(Int), null);
        // (x, list[x]) = (1, 2): the index is read before x is written
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null),
            new BoundMultiAssign([Read(x), new BoundElement(list, Read(x), Int, null)], Block(), [Lit(1), Lit(2)], null)));
        // (list[x = 1], y) = (x, 2): the right side is evaluated after the operands of the targets
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundLocalDecl(y, null, Int, null),
            new BoundMultiAssign([new BoundElement(list, Set(x), Int, null), Read(y)], Block(), [Read(x), Lit(2)], null)));
        // (x, y) = (y, 1): the right side is evaluated before the targets are written
        Assert.Equal(["y"], Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundLocalDecl(y, null, Int, null),
            new BoundMultiAssign([Read(x), Read(y)], Block(), [Read(y), Lit(1)], null)));
    }

    [Fact]
    public void MultiAssign_AssignsItsTargets()
    {
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundLocalDecl(y, null, Int, null),
            new BoundMultiAssign([Read(x), Read(y)], Block(), [Lit(1), Lit(2)], null), Do(Read(x)), Do(Read(y))));
    }

    // ---- Operands: what an operand assigns is assigned after the node ----

    [Fact]
    public void Operands_AreEvaluated()
    {
        var m = new Symbol(SymKind.Method, "M", Int);
        var f = new Symbol(SymKind.Field, "F", Int);
        var list = TypeSym.ListOf(Int);
        BoundExpr[] nodes =
        [
            new BoundCall(null, m, [Set(x)], null, null, Int, null),
            new BoundBuiltinCall(null, m, [Set(x)], null, Int, null),
            new BoundNew(null, [Set(x)], TypeSym.ObjectType, null),
            new BoundBinary(BoundBinaryOp.IntAdd, Lit(1), Set(x), Int, null),
            new BoundUnary(BoundUnaryOp.IntNeg, Set(x), Int, null),
            new BoundConversion(BoundConversionKind.IntToFloat, Set(x), TypeSym.FloatType, null),
            new BoundElement(new BoundItems([], list, null), Set(x), Int, null),
            new BoundItems([Lit(1), Set(x)], list, null),
            new BoundNewArray(Set(x), TypeSym.ArrayOf(Int), null),
            new BoundTuple([Lit(1), Set(x)], TypeSym.ObjectType, null),
            new BoundInvoke(Read(n), [Set(x)], Int, null),
            new BoundField(new BoundSequence([Do(Set(x))], new BoundThis(TypeSym.ObjectType, null), TypeSym.ObjectType, null), f, Int, null),
            new BoundSequence([Do(Set(x))], Lit(1), Int, null),
            new BoundIs(Set(x), new BoundAnyPattern(null), null, Bool, null),
            new BoundAssign(new BoundElement(new BoundItems([], list, null), Set(x), Int, null), Lit(1), Int, null),
        ];
        foreach (var node in nodes) Assert.True(AssignedAfter(Do(node)), node.GetType().Name);
    }

    // ---- Conditions: the state for true and the state for false ----

    [Fact]
    public void And_AssignsItsRightOperandOnlyWhenTrue()
    {
        var cond = And(Read(c), SetIs(x));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(Do(Read(x))))));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(), Block(Do(Read(x))))));
        Assert.False(AssignedAfter(Do(cond)));
    }

    [Fact]
    public void Or_AssignsItsRightOperandOnlyWhenFalse()
    {
        var cond = Or(Read(c), SetIs(x));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(Do(Read(x))))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(), Block(Do(Read(x))))));
        Assert.False(AssignedAfter(Do(cond)));
    }

    [Fact]
    public void Not_SwapsTheStates()
    {
        var cond = Not(And(Read(c), SetIs(x)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(Do(Read(x))))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), If(cond, Block(), Block(Do(Read(x))))));
    }

    [Fact]
    public void Constant_MakesOneBranchUnreachable()
    {
        // What control does not reach reads nothing, and does not count where paths meet
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), If(Lit(false), Block(Do(Read(x))))));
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
        Assert.True(AssignedAfter(Do(new BoundConditional(Read(c), Set(x), Set(x), Int, null))));
        Assert.False(AssignedAfter(Do(new BoundConditional(Read(c), Set(x), Lit(2), Int, null))));
        // The condition's states go to the arms
        Assert.True(AssignedAfter(Do(new BoundConditional(And(Read(c), SetIs(x)), Read(x), Set(x), Int, null))));
    }

    [Fact]
    public void Coalesce_MayNotEvaluateItsRightOperand()
    {
        var obj = TypeSym.ObjectType;
        Assert.False(AssignedAfter(Do(new BoundBinary(BoundBinaryOp.Coalesce, Read(n), new BoundSequence([Do(Set(x))], Read(n), obj, null), obj, null))));
        Assert.True(AssignedAfter(Do(new BoundBinary(BoundBinaryOp.Coalesce, new BoundSequence([Do(Set(x))], Read(n), obj, null), Read(n), obj, null))));
        Assert.False(AssignedAfter(Do(new BoundCompoundAssign(BoundBinaryOp.Coalesce, Read(n), new BoundSequence([Do(Set(x))], Read(n), obj, null), null, false, obj, null))));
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
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), Return(), Do(Read(x))));
    }

    [Fact]
    public void While_ExitsWithTheFalseStateOrABreak()
    {
        // The body may never run
        Assert.False(AssignedAfter(new BoundWhile(Read(c), Block(Do(Set(x))), null, null)));
        // The condition is always evaluated
        Assert.True(AssignedAfter(new BoundWhile(SetIs(x), Block(), null, null)));
        // `while (true)` leaves only by its breaks
        Assert.True(AssignedAfter(new BoundWhile(Lit(true), Block(Do(Set(x)), new BoundBreak(null)), null, null)));
        Assert.False(AssignedAfter(new BoundWhile(Lit(true), Block(If(Read(c), Block(new BoundBreak(null))), Do(Set(x)), new BoundBreak(null)), null, null)));
        // The body starts with the true state
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundWhile(And(Read(c), SetIs(x)), Block(Do(Read(x))), null, null)));
    }

    [Fact]
    public void For_RunsItsStepAfterTheBodyAndAfterAContinue()
    {
        // for (; c; use(x)) { if (c) continue; x = 1; }: the continue reaches the step without the assignment
        var step = Block(Do(Read(x)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null),
            new BoundWhile(Read(c), Block(If(Read(c), Block(new BoundContinue(null))), Do(Set(x))), step, null)));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundWhile(Read(c), Block(Do(Set(x))), step, null)));
    }

    [Fact]
    public void DoWhile_RunsItsBodyOnce()
    {
        Assert.True(AssignedAfter(new BoundDoWhile(Block(Do(Set(x))), Read(c), null)));
        // A continue goes to the test without the assignment
        Assert.False(AssignedAfter(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(null))), Do(Set(x))), Read(c), null)));
        Assert.False(AssignedAfter(new BoundDoWhile(Block(If(Read(c), Block(new BoundBreak(null))), Do(Set(x))), Read(c), null)));
    }

    [Fact]
    public void Count_EvaluatesItsStartAndLimit_AndMayNotRunItsBody()
    {
        var i = Local("i", Int, false);
        Assert.True(AssignedAfter(new BoundCount(i, Set(x), Lit(3), false, Block(), null)));
        Assert.False(AssignedAfter(new BoundCount(i, Lit(0), Read(n), false, Block(Do(Set(x))), null)));
        Assert.Equal(["y"], Unassigned(new BoundLocalDecl(y, null, Int, null), new BoundCount(i, Lit(0), Read(y), false, Block(), null)));
    }

    [Fact]
    public void Foreach_MayNotRunItsBody()
    {
        var item = Local("item", Int, false);
        var list = new BoundItems([], TypeSym.ListOf(Int), null);
        Assert.False(AssignedAfter(new BoundForeach(item, list, Block(Do(Set(x))), null)));
        Assert.False(AssignedAfter(new BoundForeach(item, list, Block(Do(Set(x)), new BoundBreak(null)), null)));
        Assert.True(AssignedAfter(new BoundForeach(item, new BoundSequence([Do(Set(x))], list, list.Type, null), Block(), null)));
    }

    private static BoundCase Case(int v, BoundExpr? when = null) => new BoundCase(new BoundConstantPattern((BoundLiteral)Lit(v), null), null, when);

    private static BoundSwitchSection Section(BoundCase[] cases, bool isDefault, params BoundStat[] body) => new([.. cases], isDefault, Block(body), null);

    [Fact]
    public void Switch_LeavesByItsBreaks_AndWithNoDefaultByNoSection()
    {
        var breaks = new BoundBreak(null);
        // Every section assigns and there is a default
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Set(x)), breaks), Section([], true, Do(Set(x)), breaks)], null)));
        // No default: no section may run
        Assert.False(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Set(x)), breaks)], null)));
        // A section that returns does not count
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, Do(Set(x)), breaks)], null)));
        // The input is evaluated first
        Assert.True(AssignedAfter(new BoundSwitch(Set(x), [Section([Case(1)], false, breaks)], null)));
        // `case _` with no `when` is a default
        var any = new BoundCase(new BoundAnyPattern(null), null, null);
        Assert.True(AssignedAfter(new BoundSwitch(Read(n), [Section([any], false, Do(Set(x)), breaks)], null)));
    }

    [Fact]
    public void Switch_OnAConstant_RunsOnlyTheSectionOfThatConstant()
    {
        var breaks = new BoundBreak(null);
        Assert.True(AssignedAfter(new BoundSwitch(Lit(1), [Section([Case(1)], false, Do(Set(x)), breaks)], null)));
        Assert.False(AssignedAfter(new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Set(x)), breaks)], null)));
        // The section of another constant is not reachable: it reads nothing
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Read(x)), breaks)], null)));
        // With a `when` the case may not match
        Assert.False(AssignedAfter(new BoundSwitch(Lit(1), [Section([Case(1, Read(c))], false, Do(Set(x)), breaks)], null)));
    }

    [Fact]
    public void Switch_When_IsEvaluatedWithTheStateAfterTheInput()
    {
        var breaks = new BoundBreak(null);
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null),
            new BoundSwitch(Read(n), [Section([Case(1, new BoundBinary(BoundBinaryOp.IntGt, Read(x), Lit(0), Bool, null))], false, breaks)], null)));
    }

    [Fact]
    public void Switch_Section_StartsWhereItsCasesMeet()
    {
        var breaks = new BoundBreak(null);
        var q = Local("q", Int, true);
        var typed = new BoundCase(new BoundTypePattern(Int, null), q, null);
        var decl = new BoundLocalDecl(q, null, Int, null);
        var o = Local("o", TypeSym.ObjectType, false);
        // The variable of a case has the input in its section
        Assert.Empty(Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], false, Do(Read(q)), breaks)], null)));
        // Another case, or the default, comes without it
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed, Case(2)], false, Do(Read(q)), breaks)], null)));
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], true, Do(Read(q)), breaks)], null)));
        Assert.Equal(["q"], Unassigned(decl, new BoundSwitch(Read(o), [Section([typed], false, breaks)], null), Do(Read(q))));
        // What a `when` assigns when it is true is assigned in the section, when every case assigns it
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundSwitch(Read(n), [Section([Case(1, And(Read(c), SetIs(x)))], false, Do(Read(x)), breaks)], null)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundSwitch(Read(n), [Section([Case(1, SetIs(x)), Case(2)], false, Do(Read(x)), breaks)], null)));
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), new BoundSwitch(Read(n), [Section([Case(1, Or(Read(c), SetIs(x)))], false, Do(Read(x)), breaks)], null)));
        // The variable is assigned in the `when` of its case
        var reads = new BoundCase(new BoundTypePattern(Int, null), q, new BoundBinary(BoundBinaryOp.IntGt, Read(q), Lit(0), Bool, null));
        Assert.Empty(Unassigned(decl, new BoundSwitch(Read(o), [Section([reads], false, breaks)], null)));
    }

    [Fact]
    public void Is_AssignsItsVariableWhenThePatternMatched()
    {
        var q = Local("q", Int, true);
        var o = Local("o", TypeSym.ObjectType, false);
        var decl = new BoundLocalDecl(q, null, Int, null);
        var test = new BoundIs(Read(o), new BoundTypePattern(Int, null), q, Bool, null);
        Assert.Empty(Unassigned(decl, If(test, Block(Do(Read(q))))));
        Assert.Equal(["q"], Unassigned(decl, If(test, Block(), Block(Do(Read(q))))));
        Assert.Equal(["q"], Unassigned(decl, If(test, Block()), Do(Read(q))));
        Assert.Equal(["q"], Unassigned(decl, Do(test), Do(Read(q))));
        Assert.Empty(Unassigned(decl, If(Not(test), Block(Return())), Do(Read(q))));
        Assert.Empty(Unassigned(decl, Do(new BoundConditional(test, Read(q), Lit(0), Int, null))));
        Assert.Empty(Unassigned(decl, If(And(test, new BoundBinary(BoundBinaryOp.IntGt, Read(q), Lit(0), Bool, null)), Block())));
        // A pattern that matches every input is never false: `n is var q`, `n is int q` on an int
        Assert.Empty(Unassigned(decl, Do(new BoundIs(Read(n), new BoundAnyPattern(null), q, Bool, null)), Do(Read(q))));
        Assert.Empty(Unassigned(decl, Do(new BoundIs(Read(n), new BoundTypePattern(Int, null), q, Bool, null)), Do(Read(q))));
        var maybe = Local("m", TypeSym.NullableOf(Int), false);
        Assert.Equal(["q"], Unassigned(decl, Do(new BoundIs(Read(maybe), new BoundTypePattern(Int, null), q, Bool, null)), Do(Read(q))));
    }

    [Fact]
    public void SwitchValue_JoinsItsArms()
    {
        var any = new BoundCase(new BoundAnyPattern(null), null, null);
        Assert.True(AssignedAfter(Do(new BoundSwitchValue(Read(n), [new BoundSwitchArm(Case(1), Set(x)), new BoundSwitchArm(any, Set(x))], Int, null))));
        Assert.False(AssignedAfter(Do(new BoundSwitchValue(Read(n), [new BoundSwitchArm(Case(1), Set(x)), new BoundSwitchArm(any, Lit(2))], Int, null))));
        // The value of an arm is evaluated when its case matched: its variable has the input
        var q = Local("q", Int, true);
        var typed = new BoundCase(new BoundTypePattern(Int, null), q, null);
        Assert.Empty(Unassigned(new BoundLocalDecl(q, null, Int, null), Do(new BoundSwitchValue(Read(n), [new BoundSwitchArm(typed, Read(q)), new BoundSwitchArm(any, Lit(2))], Int, null))));
        // The value of an arm is evaluated when its `when` is true
        Assert.True(AssignedAfter(Do(new BoundSwitchValue(Read(n), [new BoundSwitchArm(Case(1, And(Read(c), SetIs(x))), Read(x)), new BoundSwitchArm(any, Set(x))], Int, null))));
    }

    [Fact]
    public void LabeledStatement_IsLeftByItsLeaves()
    {
        var end = new IlLabel();
        Assert.True(AssignedAfter(new BoundLabeled(end, Block(Do(Set(x)), If(Read(c), Block(new BoundLeave(end, null)))), null)));
        Assert.False(AssignedAfter(new BoundLabeled(end, Block(If(Read(c), Block(new BoundLeave(end, null))), Do(Set(x))), null)));
    }

    // ---- What control reaches ----

    private static bool EndReachable(params BoundStat[] stats)
    {
        var flow = new Flow(new Diagnostics());
        flow.Body(Block(stats), null);
        return flow.EndReachable;
    }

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
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), If(Or(Read(c), Lit(true)), Block(Return())), Do(Read(x))));
        Assert.True(EndReachable(new BoundWhile(Or(Read(c), Lit(true)), Block(), null, null)));
    }

    [Fact]
    public void Loop_EndsWhenItsConditionCanBeFalseOrABreakIsReached()
    {
        var breaks = new BoundBreak(null);
        Assert.True(EndReachable(new BoundWhile(Read(c), Block(Return()), null, null)));
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(), null, null)));
        Assert.True(EndReachable(new BoundWhile(Lit(true), Block(If(Read(c), Block(breaks))), null, null)));
        // A break control does not reach does not end the loop
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(Return(), breaks), null, null)));
        // A break of an inner loop, and one in a function value, is not a break of this loop
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(new BoundWhile(Read(c), Block(breaks), null, null)), null, null)));
        Assert.False(EndReachable(new BoundWhile(Lit(true), Block(Do(new BoundLambda([], Block(new BoundWhile(Lit(true), Block(breaks), null, null)), TypeSym.ObjectType, null))), null, null)));
        Assert.False(EndReachable(new BoundDoWhile(Block(), Lit(true), null)));
        Assert.False(EndReachable(new BoundDoWhile(Block(Return()), Read(c), null)));
        // do { if (c) continue; return; } while (c): the continue reaches the test
        Assert.True(EndReachable(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(null))), Return()), Read(c), null)));
        Assert.False(EndReachable(new BoundDoWhile(Block(If(Read(c), Block(new BoundContinue(null))), Return()), Lit(true), null)));
        Assert.True(EndReachable(new BoundCount(Local("i", Int, false), Lit(0), Read(n), false, Block(Return()), null)));
        Assert.True(EndReachable(new BoundForeach(Local("item", Int, false), new BoundItems([], TypeSym.ListOf(Int), null), Block(Return()), null)));
    }

    [Fact]
    public void Switch_EndsWhenNoSectionMayRunOrABreakIsReached()
    {
        var breaks = new BoundBreak(null);
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, Return())], null)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return())], null)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([], true, breaks)], null)));
        // A case whose pattern matches every input, with no `when`, is a default: `case var q`, `case int q` on an int
        var q = Local("q", Int, true);
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([Case(1)], false, Return()), Section([new BoundCase(new BoundAnyPattern(null), q, null)], false, Return())], null)));
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([new BoundCase(new BoundTypePattern(Int, null), q, null)], false, Return())], null)));
        Assert.True(EndReachable(new BoundSwitch(Read(n), [Section([new BoundCase(new BoundTypePattern(Int, null), q, Read(c))], false, Return())], null)));
        // A break of a loop in a section is not a break of the switch
        Assert.False(EndReachable(new BoundSwitch(Read(n), [Section([], true, new BoundWhile(Read(c), Block(breaks), null, null), Return())], null)));
        // On a constant: the section of that constant always runs, and the others are not reached
        Assert.False(EndReachable(new BoundSwitch(Lit(1), [Section([Case(1)], false, Return())], null)));
        Assert.True(EndReachable(new BoundSwitch(Lit(2), [Section([Case(1)], false, Return())], null)));
        Assert.False(EndReachable(new BoundSwitch(Lit(3), [Section([Case(1)], false, breaks), Section([], true, Return())], null)));
        Assert.True(EndReachable(new BoundSwitch(Lit(1), [Section([Case(1, Read(c))], false, Return())], null)));
    }

    [Fact]
    public void SwitchSection_MustNotReachItsEnd()
    {
        var breaks = new BoundBreak(null);
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Read(n))), Section([Case(2)], false, breaks)], null)));
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, If(Read(c), Block(breaks)))], null)));
        Assert.Equal(["CS0163"], Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, new BoundWhile(Lit(true), Block(breaks), null, null))], null)));
        Assert.Empty(Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, If(Read(c), Block(breaks), Block(Return())))], null)));
        Assert.Empty(Codes(new BoundSwitch(Read(n), [Section([Case(1)], false, new BoundWhile(Lit(true), Block(), null, null))], null)));
        // A section control does not reach does not reach its end
        Assert.Empty(Codes(Return(), new BoundSwitch(Read(n), [Section([Case(1)], false, Do(Read(n)))], null)));
        Assert.Empty(Codes(new BoundSwitch(Lit(2), [Section([Case(1)], false, Do(Read(n)))], null)));
    }

    [Fact]
    public void NoMatch_IsNotLeft()
    {
        Assert.False(EndReachable(new BoundNoMatch(null)));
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
            var diags = new Diagnostics();
            var flow = new Flow(diags);
            flow.Body(Block(stats), [r]);
            var codes = new List<string>();
            foreach (var d in diags.Items) codes.Add(d.Code);
            if (flow.EndReachable && !flow.AssignedAtEnd(r)) codes.Add("end");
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
        Assert.Empty(Check(Do(new BoundLambda([], Block(Return()), TypeSym.ObjectType, null)), Do(Set(r))));
    }

    // ---- Function values ----

    private static List<string> Codes(params BoundStat[] stats)
    {
        var diags = new Diagnostics();
        new Flow(diags).Body(Block(stats), null);
        var codes = new List<string>();
        foreach (var d in diags.Items) codes.Add(d.Code);
        return codes;
    }

    [Fact]
    public void Lambda_ThatGivesAValue_MustNotReachItsEnd()
    {
        var gives = new TypeSym(TypeKind.Delegate, "Func");
        gives.Args = [];
        gives.Ret = Int;
        var givesNone = new TypeSym(TypeKind.Delegate, "Action");
        givesNone.Args = [];
        givesNone.Ret = TypeSym.VoidType;
        Assert.Equal(["CS1643"], Codes(Do(new BoundLambda([], Block(), gives, null))));
        Assert.Empty(Codes(Do(new BoundLambda([], Block(new BoundReturn(Lit(1), null)), gives, null))));
        Assert.Empty(Codes(Do(new BoundLambda([], Block(), givesNone, null))));
        Assert.Empty(Codes(Do(new BoundLambda([], Block(new BoundWhile(Lit(true), Block(), null, null)), gives, null))));
        // The body is a body of its own: control reaches its start also where control does not reach the value, and the end of its body is not an end of the body around it
        Assert.Equal(["CS1643"], Codes(Return(), Do(new BoundLambda([], Block(), gives, null))));
        Assert.True(EndReachable(Do(new BoundLambda([], Block(Return()), givesNone, null))));
    }

    [Fact]
    public void Lambda_StartsWithTheStateWhereItIsMade_AndAssignsNothingOutside()
    {
        var fn = TypeSym.ObjectType;
        // () => use(x) made before x is assigned
        Assert.Equal(["x"], Unassigned(new BoundLocalDecl(x, null, Int, null), Do(new BoundLambda([], Block(Do(Read(x))), fn, null)), Do(Set(x))));
        Assert.Empty(Unassigned(new BoundLocalDecl(x, null, Int, null), Do(Set(x)), Do(new BoundLambda([], Block(Do(Read(x))), fn, null))));
        // () => { x = 1; } assigns nothing where it is made
        Assert.False(AssignedAfter(Do(new BoundLambda([], Block(Do(Set(x))), fn, null))));
        // A return and a break in the body stay in it
        Assert.True(AssignedAfter(new BoundWhile(Lit(true), Block(Do(new BoundLambda([], Block(Return()), fn, null)), Do(Set(x)), new BoundBreak(null)), null, null)));
    }
}
