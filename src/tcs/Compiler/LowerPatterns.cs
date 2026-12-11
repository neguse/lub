using System.Collections.Generic;

namespace Tcs;

// The pattern pass: bound tree → bound tree with no decision over an input left (BoundIs, BoundSwitchValue, BoundSwitch).
// A pattern becomes a test that is an ordinary expression (==, <, a type test, && and ||), a switch statement a chain of ifs, and a switch expression
// a chain of ifs that write a temporary, in a sequence (BoundSequence) whose value is that temporary.
//
// This runs before the order pass. A decision is evaluated lazily (a case is tested only when the ones before it failed, a `when` only when its pattern matched,
// an arm only when it is chosen) and writes variables (the pattern variables). Lowered first, all of that is in forms the order pass already orders:
// &&, ||, if, and the statements of a sequence. So the order pass has no rule about patterns, and the temporaries and the null checks it adds for a `when`
// or for a member a property pattern reads land inside the branch that evaluates them.
//
// The input is evaluated once: into the pattern variable, or into a temporary, or in place when the test reads it once.
// A local is read in place by `is` however many times the test reads it: nothing between two reads of one test can write it.
// A switch always takes its input into a temporary, because a `when` between two tests can write the local.
public sealed class LowerPatterns
{
    private int _temps;

    public BoundBlock Body(BoundBlock body)
    {
        _temps = 0;
        return Block(body);
    }

    // ---- Statements ----

    private BoundBlock Block(BoundBlock block)
    {
        var acc = new List<BoundStat>();
        foreach (var s in block.Stats) Stat(s, acc);
        return new BoundBlock(acc);
    }

    private void Stat(BoundStat s, List<BoundStat> acc)
    {
        if (s is BoundLocalDecl decl) acc.Add(decl.Init == null ? decl : decl with { Init = Expr(decl.Init) });
        else if (s is BoundExprStat stat) acc.Add(stat with { E = Expr(stat.E) });
        else if (s is BoundIf branch) acc.Add(branch with { Cond = Expr(branch.Cond), Then = Block(branch.Then), Else = branch.Else != null ? Block(branch.Else) : null });
        else if (s is BoundWhile loop) acc.Add(loop with { Cond = Expr(loop.Cond), Body = Block(loop.Body), Step = loop.Step != null ? Block(loop.Step) : null });
        else if (s is BoundDoWhile repeat) acc.Add(repeat with { Body = Block(repeat.Body), Cond = Expr(repeat.Cond) });
        else if (s is BoundCount count) acc.Add(count with { Start = Expr(count.Start), Limit = Expr(count.Limit), Body = Block(count.Body) });
        else if (s is BoundScope scope) acc.Add(scope with { Body = Block(scope.Body) });
        else if (s is BoundBreakScope breaks) acc.Add(breaks with { Body = Block(breaks.Body) });
        else if (s is BoundForeach each) acc.Add(each with { Collection = Expr(each.Collection), Body = Block(each.Body) });
        else if (s is BoundReturn ret) acc.Add(ret.Value == null ? ret : ret with { Value = Expr(ret.Value) });
        else if (s is BoundSwitch choice) Switch(choice, acc);
        else acc.Add(s);
    }

    // A switch statement: the input in a temporary, the variables of the cases, then one if for each section in order, and the default section as the last else.
    // When a section has a break left (one that is not its end), the whole is a scope that the break leaves
    private void Switch(BoundSwitch choice, List<BoundStat> acc)
    {
        var stats = new List<BoundStat>();
        var input = Temp(Expr(choice.Input), stats);
        var conds = new List<BoundExpr>();
        var bodies = new List<BoundBlock>();
        BoundBlock? otherwise = null;
        bool breaks = false;
        foreach (var section in choice.Sections)
        {
            BoundExpr? cond = null;
            foreach (var c in section.Cases)
            {
                var one = Case(c, input, stats);
                cond = cond == null ? one : new BoundBinary(BoundBinaryOp.BoolOr, cond, one, TypeSym.BoolType, one.Origin);
            }
            var body = Block(section.Body);
            if (LeavesByBreak(body)) breaks = true;
            if (section.Default) otherwise = body;
            if (cond == null) continue;
            conds.Add(cond);
            bodies.Add(body);
        }
        if (conds.Count > 0) stats.Add(Chain(conds, bodies, otherwise, choice.Origin));
        else if (otherwise != null) stats.Add(new BoundScope(otherwise, choice.Origin));
        if (breaks) acc.Add(new BoundBreakScope(new BoundBlock(stats), choice.Origin));
        else
        {
            foreach (var st in stats) acc.Add(st);
        }
    }

    // `if (conds[0]) bodies[0] else if (conds[1]) bodies[1] ... else otherwise`
    private static BoundStat Chain(List<BoundExpr> conds, List<BoundBlock> bodies, BoundBlock? otherwise, IlPos? origin)
    {
        var rest = otherwise;
        for (int i = conds.Count - 1; i > 0; i--)
        {
            var one = new List<BoundStat>();
            one.Add(new BoundIf(conds[i], bodies[i], rest, origin));
            rest = new BoundBlock(one);
        }
        return new BoundIf(conds[0], bodies[0], rest, origin);
    }

    // Whether a break in the block leaves the block: one that no loop and no scope of breaks inside it takes
    private static bool LeavesByBreak(BoundBlock block)
    {
        foreach (var s in block.Stats)
        {
            if (s is BoundBreak) return true;
            if (s is BoundIf branch && (LeavesByBreak(branch.Then) || branch.Else != null && LeavesByBreak(branch.Else))) return true;
            if (s is BoundScope scope && LeavesByBreak(scope.Body)) return true;
        }
        return false;
    }

    // ---- Expressions ----

    private BoundExpr Expr(BoundExpr e)
    {
        if (e is BoundIs test) return Is(test);
        if (e is BoundSwitchValue choice) return SwitchValue(choice);
        if (e is BoundSequence seq)
        {
            var before = new List<BoundStat>();
            foreach (var s in seq.Before) Stat(s, before);
            return seq with { Before = before, Value = Expr(seq.Value) };
        }
        // The body of a function value is a body of its own
        if (e is BoundLambda made) return made with { Body = Block(made.Body) };
        return BoundNodes.MapOperands(e, x => Expr(x));
    }

    // `input is pattern`
    private BoundExpr Is(BoundIs test)
    {
        var input = Expr(test.Input);
        var before = new List<BoundStat>();
        BoundExpr subject;
        if (test.Local != null)
        {
            subject = new BoundLocal(test.Local, test.Local.Type, test.Origin);
            before.Add(new BoundExprStat(new BoundAssign(subject, new BoundConversion(BoundConversionKind.As, input, test.Local.Type, test.Origin), test.Local.Type, test.Origin), test.Origin));
        }
        else if (Reads(test.Pattern, input.Type) <= 1 || input is BoundLocal || input is BoundThis || input is BoundLiteral) subject = input;
        else subject = Temp(input, before);
        var value = Test(subject, test.Pattern);
        return before.Count == 0 ? value : new BoundSequence(before, value, test.Type, test.Origin);
    }

    // A switch expression: the input in a temporary, the variables of the cases, then a chain of ifs where the first arm that matches writes its value to a temporary.
    // An arm that matches everything is the last else, and without one the last else is the fault
    private BoundExpr SwitchValue(BoundSwitchValue choice)
    {
        var before = new List<BoundStat>();
        var input = Temp(Expr(choice.Input), before);
        var result = new BoundLocal(NewLocal(choice.Type), choice.Type, choice.Origin);
        var conds = new List<BoundExpr>();
        var bodies = new List<BoundBlock>();
        BoundBlock? otherwise = null;
        foreach (var arm in choice.Arms)
        {
            var c = arm.Case;
            var write = new List<BoundStat>();
            write.Add(new BoundExprStat(new BoundAssign(result, Expr(arm.Value), choice.Type, arm.Value.Origin), arm.Value.Origin));
            if (c.Pattern is BoundAnyPattern && c.Local == null && c.When == null)
            {
                // The arms after one that matches everything are never chosen
                otherwise = new BoundBlock(write);
                break;
            }
            conds.Add(Case(c, input, before));
            bodies.Add(new BoundBlock(write));
        }
        if (otherwise == null)
        {
            var fault = new List<BoundStat>();
            fault.Add(new BoundNoMatch(choice.Origin));
            otherwise = new BoundBlock(fault);
        }
        before.Add(new BoundLocalDecl(result.Local, null, choice.Type, choice.Origin));
        if (conds.Count > 0) before.Add(Chain(conds, bodies, otherwise, choice.Origin));
        else
        {
            foreach (var s in otherwise.Stats) before.Add(s);
        }
        return new BoundSequence(before, result, choice.Type, choice.Origin);
    }

    // The test of one case on the input of its switch. The variable of the case, and the temporary a property pattern with a type tests,
    // take the input before the first test (bound): taking it is not a test and cannot fault
    private BoundExpr Case(BoundCase c, BoundExpr input, List<BoundStat> bound)
    {
        var subject = input;
        var origin = c.Pattern.Origin;
        if (c.Local != null)
        {
            bound.Add(new BoundLocalDecl(c.Local, new BoundConversion(BoundConversionKind.As, input, c.Local.Type, origin), c.Local.Type, origin));
            subject = new BoundLocal(c.Local, c.Local.Type, origin);
        }
        else if (c.Pattern is BoundPropertyPattern typed && typed.Target != null && !Same(typed.Target, input.Type))
            subject = Temp(new BoundConversion(BoundConversionKind.As, input, typed.Target, origin), bound);
        var test = Test(subject, c.Pattern);
        if (c.When == null) return test;
        return new BoundBinary(BoundBinaryOp.BoolAnd, test, Expr(c.When), TypeSym.BoolType, origin);
    }

    // ---- Patterns ----

    // How many times the test of a pattern reads its input, of the type given
    private static int Reads(BoundPattern p, TypeSym input)
    {
        if (p is BoundConstantPattern constant) return constant.Value.Value.Kind == ConstKind.Float && constant.Value.Value.IsNaN() ? 2 : 1;
        if (p is BoundNotPattern negated) return Reads(negated.Pattern, input);
        if (p is BoundAndPattern both) return Reads(both.Left, input) + Reads(both.Right, input);
        if (p is BoundOrPattern either) return Reads(either.Left, input) + Reads(either.Right, input);
        if (p is BoundAnyPattern) return 0;
        // A property pattern with a type takes the input once, as an object of that type
        if (p is BoundPropertyPattern property) return property.Target != null && !Same(property.Target, input) ? 1 : 1 + property.Members.Count;
        return 1;
    }

    // The test of a pattern on subject, an expression that can be read any number of times with nothing to evaluate (a local, a literal), or once
    private BoundExpr Test(BoundExpr subject, BoundPattern p)
    {
        var origin = p.Origin;
        var type = TypeSym.BoolType;
        if (p is BoundConstantPattern constant)
        {
            var c = constant.Value;
            if (c.Value.Kind == ConstKind.Null) return new BoundBinary(subject.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, subject, c, type, origin);
            // C# compares a constant with Equals: a NaN constant matches a NaN, the one value that is not equal to itself
            if (c.Value.Kind == ConstKind.Float && c.Value.IsNaN()) return new BoundBinary(BoundBinaryOp.FloatNe, subject, subject, type, origin);
            return new BoundBinary(Equal(c.Type), subject, c, type, origin);
        }
        if (p is BoundRelationalPattern relation) return new BoundBinary(relation.Op, subject, relation.Value, type, origin);
        if (p is BoundTypePattern test) return new BoundTypeTest(subject, test.Target, type, origin);
        if (p is BoundNotPattern negated) return new BoundUnary(BoundUnaryOp.BoolNot, Test(subject, negated.Pattern), type, origin);
        if (p is BoundAndPattern both) return new BoundBinary(BoundBinaryOp.BoolAnd, Test(subject, both.Left), Test(subject, both.Right), type, origin);
        if (p is BoundOrPattern either) return new BoundBinary(BoundBinaryOp.BoolOr, Test(subject, either.Left), Test(subject, either.Right), type, origin);
        if (p is BoundPropertyPattern property) return Property(subject, property);
        return new BoundLiteral(ConstValue.OfBool(true), type, origin);
    }

    private static BoundBinaryOp Equal(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Float: return BoundBinaryOp.FloatEq;
            case TypeKind.Bool: return BoundBinaryOp.BoolEq;
            case TypeKind.Enum: return BoundBinaryOp.EnumEq;
            case TypeKind.String: return BoundBinaryOp.StringEq;
        }
        return BoundBinaryOp.IntEq;
    }

    // A property pattern: the object is not null (with a type: it is of that type, tested on the object taken as that type), then its members in order.
    // A member is read once: into a temporary when its pattern reads it more than once
    private BoundExpr Property(BoundExpr subject, BoundPropertyPattern p)
    {
        var origin = p.Origin;
        var type = TypeSym.BoolType;
        var before = new List<BoundStat>();
        var holder = subject;
        BoundExpr test;
        if (p.Target == null) test = new BoundBinary(BoundBinaryOp.RefNe, subject, new BoundLiteral(new ConstValue(ConstKind.Null), subject.Type, origin), type, origin);
        else
        {
            if (!Same(p.Target, subject.Type)) holder = Temp(new BoundConversion(BoundConversionKind.As, subject, p.Target, origin), before);
            test = new BoundTypeTest(holder, p.Target, type, origin);
        }
        foreach (var m in p.Members)
        {
            BoundExpr value = m.Accessed ? new BoundProperty(holder, m.Member, m.Type, origin) : new BoundField(holder, m.Member, m.Type, origin);
            BoundExpr matched;
            if (Reads(m.Pattern, m.Type) <= 1) matched = Test(value, m.Pattern);
            else
            {
                var read = new List<BoundStat>();
                var member = Temp(value, read);
                matched = new BoundSequence(read, Test(member, m.Pattern), type, origin);
            }
            test = new BoundBinary(BoundBinaryOp.BoolAnd, test, matched, type, origin);
        }
        return before.Count == 0 ? test : new BoundSequence(before, test, type, origin);
    }

    private static bool Same(TypeSym a, TypeSym b)
    {
        return TypeSym.Same(a.WithoutAnnotation(), b.WithoutAnnotation());
    }

    // ---- Temporaries ----

    private LocalSym NewLocal(TypeSym type)
    {
        var local = new LocalSym("__tcs_p" + _temps, type);
        _temps++;
        return local;
    }

    // A temporary that has the value, declared in acc
    private BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = NewLocal(value.Type);
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Origin));
        return new BoundLocal(local, value.Type, value.Origin);
    }
}
