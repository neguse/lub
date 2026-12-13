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
        else if (s is BoundForeach each) acc.Add(each with { Collection = Expr(each.Collection), Body = Block(each.Body) });
        else if (s is BoundReturn ret) acc.Add(ret.Value == null ? ret : ret with { Value = Expr(ret.Value) });
        else if (s is BoundSwitch choice) Switch(choice, acc);
        else if (s is BoundMultiAssign multi)
        {
            var targets = new List<BoundExpr>();
            foreach (var t in multi.Targets) targets.Add(Expr(t));
            var values = new List<BoundExpr>();
            foreach (var v in multi.Values) values.Add(Expr(v));
            acc.Add(multi with { Targets = targets, Before = Block(multi.Before), Values = values });
        }
        else acc.Add(s);
    }

    // A switch statement: the input in a temporary, the variables of the cases, then one if for each section in order, and the default section as the last else.
    // When a section has a break left (one that is not its end), the whole is a labeled statement that the break leaves
    private void Switch(BoundSwitch choice, List<BoundStat> acc)
    {
        var stats = new List<BoundStat>();
        var input = Temp(Expr(choice.Input), stats);
        var conds = new List<BoundExpr>();
        var bodies = new List<BoundBlock>();
        BoundBlock? otherwise = null;
        IlLabel? end = null;
        foreach (var section in choice.Sections)
        {
            BoundExpr? cond = null;
            foreach (var c in section.Cases)
            {
                var one = Case(c, input, stats);
                cond = cond == null ? one : new BoundBinary(BoundBinaryOp.BoolOr, cond, one, TypeSym.BoolType, one.Origin);
            }
            // The break that ends a section leaves the chain of ifs by reaching the end of its branch
            var body = Block(WithoutLastBreak(section.Body));
            if (LeavesByBreak(body))
            {
                if (end == null) end = new IlLabel();
                body = Leaving(body, end);
            }
            if (section.Default) otherwise = body;
            if (cond == null) continue;
            conds.Add(cond);
            bodies.Add(body);
        }
        if (conds.Count > 0) stats.Add(Chain(conds, bodies, otherwise, choice.Origin));
        else if (otherwise != null) stats.Add(new BoundScope(otherwise, choice.Origin));
        if (end != null)
        {
            // The temporaries and the variables of the cases are those of the switch
            var scope = new List<BoundStat>();
            scope.Add(new BoundScope(new BoundBlock(stats), choice.Origin));
            acc.Add(new BoundLabeled(end, new BoundBlock(scope), choice.Origin));
        }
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

    private static BoundBlock WithoutLastBreak(BoundBlock body)
    {
        int n = body.Stats.Count;
        if (n == 0 || !(body.Stats[n - 1] is BoundBreak)) return body;
        var stats = new List<BoundStat>();
        for (int i = 0; i < n - 1; i++) stats.Add(body.Stats[i]);
        return new BoundBlock(stats);
    }

    // Whether a break in the block leaves the block: one that no loop inside it takes (a switch inside it has taken its own breaks already)
    private static bool LeavesByBreak(BoundBlock block)
    {
        foreach (var s in block.Stats)
        {
            if (s is BoundBreak) return true;
            if (s is BoundIf branch && (LeavesByBreak(branch.Then) || branch.Else != null && LeavesByBreak(branch.Else))) return true;
            if (s is BoundScope scope && LeavesByBreak(scope.Body)) return true;
            if (s is BoundLabeled labeled && LeavesByBreak(labeled.Body)) return true;
        }
        return false;
    }

    // The block with each break that leaves it made a leave of `end`
    private static BoundBlock Leaving(BoundBlock block, IlLabel end)
    {
        if (!LeavesByBreak(block)) return block;
        var stats = new List<BoundStat>();
        foreach (var s in block.Stats)
        {
            if (s is BoundBreak) stats.Add(new BoundLeave(end, s.Origin));
            else if (s is BoundIf branch) stats.Add(branch with { Then = Leaving(branch.Then, end), Else = branch.Else != null ? Leaving(branch.Else, end) : null });
            else if (s is BoundScope scope) stats.Add(scope with { Body = Leaving(scope.Body, end) });
            else if (s is BoundLabeled labeled) stats.Add(labeled with { Body = Leaving(labeled.Body, end) });
            else stats.Add(s);
        }
        return new BoundBlock(stats);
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
        bool simple = input is BoundLocal || input is BoundThis || input is BoundLiteral;
        BoundExpr subject;
        if (test.Local != null && !test.Local.Type.IsValueType)
        {
            subject = new BoundLocal(test.Local, test.Local.Type, test.Origin);
            before.Add(new BoundExprStat(new BoundAssign(subject, Taken(input, test.Local.Type, test.Origin), test.Local.Type, test.Origin), test.Origin));
        }
        // An input the test does not read is still evaluated
        else if (test.Local != null || Reads(test.Pattern, input.Type) != 1) subject = simple ? input : Temp(input, before);
        else subject = input;
        var value = Test(subject, test.Pattern);
        if (test.Local != null && test.Local.Type.IsValueType) value = Bound(value, test.Local, subject, test.Origin);
        return before.Count == 0 ? value : new BoundSequence(before, value, test.Type, test.Origin);
    }

    // The input as the value a variable of a reference type takes: the input itself when it is of that type, and else the object when it is one of that type (null when not)
    private static BoundExpr Taken(BoundExpr input, TypeSym type, IlPos? origin)
    {
        if (Same(input.Type, type)) return input;
        return new BoundConversion(BoundConversionKind.As, input, type, origin);
    }

    // matched, and then the variable of a value type takes the value of the input (of a `T?`: the value it has)
    private static BoundExpr Bound(BoundExpr matched, LocalSym local, BoundExpr subject, IlPos? origin)
    {
        BoundExpr value = subject.Type.Kind == TypeKind.Nullable ? new BoundConversion(BoundConversionKind.FromNullable, subject, local.Type, origin) : subject;
        var write = new List<BoundStat>();
        write.Add(new BoundExprStat(new BoundAssign(new BoundLocal(local, local.Type, origin), value, local.Type, origin), origin));
        BoundExpr taken = new BoundSequence(write, new BoundLiteral(ConstValue.OfBool(true), TypeSym.BoolType, origin), TypeSym.BoolType, origin);
        if (matched is BoundLiteral always && always.Value.Kind == ConstKind.Bool && always.Value.B) return taken;
        return new BoundBinary(BoundBinaryOp.BoolAnd, matched, taken, TypeSym.BoolType, origin);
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

    // The test of one case on the input of its switch. A variable of a reference type, and the temporary a property pattern with a type tests,
    // take the input before the first test (bound): taking it is not a test and cannot fault. A variable of a value type takes the value when its case matches
    private BoundExpr Case(BoundCase c, BoundExpr input, List<BoundStat> bound)
    {
        var subject = input;
        var origin = c.Pattern.Origin;
        bool held = c.Local != null && c.Local.Type.IsValueType;
        if (c.Local != null && !held)
        {
            bound.Add(new BoundLocalDecl(c.Local, Taken(input, c.Local.Type, origin), c.Local.Type, origin));
            subject = new BoundLocal(c.Local, c.Local.Type, origin);
        }
        else if (held) bound.Add(new BoundLocalDecl(c.Local!, null, c.Local!.Type, origin));
        else if (c.Pattern is BoundPropertyPattern typed && typed.Target != null && !typed.Target.IsValueType && !Same(typed.Target, input.Type))
            subject = Temp(new BoundConversion(BoundConversionKind.As, input, typed.Target, origin), bound);
        var test = Test(subject, c.Pattern);
        if (held) test = Bound(test, c.Local!, subject, origin);
        if (c.When == null) return test;
        return new BoundBinary(BoundBinaryOp.BoolAnd, test, Expr(c.When), TypeSym.BoolType, origin);
    }

    // ---- Patterns ----

    // How many times the test of a pattern reads its input, of the type given
    private static int Reads(BoundPattern p, TypeSym input)
    {
        bool none = input.Kind == TypeKind.Nullable;
        if (p is BoundConstantPattern constant) return constant.Value.Value.Kind == ConstKind.Float && constant.Value.Value.IsNaN() ? (none ? 3 : 2) : 1;
        if (p is BoundNotPattern negated) return Reads(negated.Pattern, input);
        if (p is BoundAndPattern both) return Reads(both.Left, input) + Reads(both.Right, both.Narrowed != null ? both.Narrowed : input);
        if (p is BoundOrPattern either) return Reads(either.Left, input) + Reads(either.Right, input);
        if (p is BoundAnyPattern) return 0;
        // A value is always of its own type: the test does not read it
        if (p is BoundTypePattern type) return type.Target.IsValueType && type.Target.Kind != TypeKind.Nullable && Same(type.Target, input) ? 0 : 1;
        if (p is BoundPropertyPattern property)
        {
            // A property pattern with a type takes the input once, as an object of that type
            if (property.Target != null && !property.Target.IsValueType && !Same(property.Target, input)) return 1;
            // A member is read only when its pattern reads it (a member whose pattern always matches is not read: a get accessor is not called for it)
            int reads = input.IsValueType && !none ? 0 : 1;
            foreach (var m in property.Members)
            {
                if (Reads(m.Pattern, m.Type) > 0) reads++;
            }
            return reads;
        }
        return 1;
    }

    // The test of a pattern on subject, an expression that can be read any number of times with nothing to evaluate (a local, a literal), or once
    private BoundExpr Test(BoundExpr subject, BoundPattern p)
    {
        var origin = p.Origin;
        var type = TypeSym.BoolType;
        bool none = subject.Type.Kind == TypeKind.Nullable;
        if (p is BoundConstantPattern constant)
        {
            var c = constant.Value;
            if (c.Value.Kind == ConstKind.Null)
            {
                if (none) return new BoundUnary(BoundUnaryOp.BoolNot, new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin), type, origin);
                return new BoundBinary(subject.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, subject, c, type, origin);
            }
            // C# compares a constant with Equals: a NaN constant matches a NaN, the one value that is not equal to itself
            if (c.Value.Kind == ConstKind.Float && c.Value.IsNaN())
            {
                if (!none) return new BoundBinary(BoundBinaryOp.FloatNe, subject, subject, type, origin);
                BoundExpr held = new BoundConversion(BoundConversionKind.FromNullable, subject, subject.Type.Elem, origin);
                return new BoundBinary(BoundBinaryOp.BoolAnd, new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin), new BoundBinary(BoundBinaryOp.FloatNe, held, held, type, origin), type, origin);
            }
            // A `T?` that has the value: the lifted comparison, which no value does not match
            if (none) return new BoundLifted(Equal(c.Type), subject, new BoundConversion(BoundConversionKind.ToNullable, c, subject.Type, origin), type, origin);
            // A string constant on an object: the object is a string of that text
            if (c.Type.Kind == TypeKind.String && subject.Type.Kind != TypeKind.String)
                return new BoundBinary(BoundBinaryOp.StringEq, new BoundConversion(BoundConversionKind.As, subject, c.Type, origin), c, type, origin);
            return new BoundBinary(Equal(c.Type), subject, c, type, origin);
        }
        if (p is BoundRelationalPattern relation)
        {
            if (none) return new BoundLifted(relation.Op, subject, new BoundConversion(BoundConversionKind.ToNullable, relation.Value, subject.Type, origin), type, origin);
            return new BoundBinary(relation.Op, subject, relation.Value, type, origin);
        }
        if (p is BoundTypePattern test)
        {
            // `is T?` tests what `is T` tests: a `T?` that has no value is not one
            var target = test.Target.Kind == TypeKind.Nullable ? test.Target.Elem : test.Target;
            if (target.IsValueType && Same(target, subject.Type)) return new BoundLiteral(ConstValue.OfBool(true), type, origin);
            if (none && Same(target, subject.Type.Elem)) return new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin);
            return new BoundTypeTest(subject, target, type, origin);
        }
        if (p is BoundNotPattern negated) return new BoundUnary(BoundUnaryOp.BoolNot, Test(subject, negated.Pattern), type, origin);
        if (p is BoundAndPattern both) return new BoundBinary(BoundBinaryOp.BoolAnd, Test(subject, both.Left), Test(Narrowed(subject, both.Narrowed, origin), both.Right), type, origin);
        if (p is BoundOrPattern either) return new BoundBinary(BoundBinaryOp.BoolOr, Test(subject, either.Left), Test(subject, either.Right), type, origin);
        if (p is BoundPropertyPattern property) return Property(subject, property);
        return new BoundLiteral(ConstValue.OfBool(true), type, origin);
    }

    // The input as a value of the type a pattern that matched narrowed it to: the value a `T?` has, or the object as one of that type
    private static BoundExpr Narrowed(BoundExpr subject, TypeSym? narrowed, IlPos? origin)
    {
        if (narrowed == null || Same(narrowed, subject.Type)) return subject;
        if (subject.Type.Kind == TypeKind.Nullable) return new BoundConversion(BoundConversionKind.FromNullable, subject, narrowed, origin);
        return new BoundConversion(BoundConversionKind.As, subject, narrowed, origin);
    }

    private static BoundBinaryOp Equal(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Float:
            case TypeKind.Double:
                return BoundBinaryOp.FloatEq;
            case TypeKind.Bool: return BoundBinaryOp.BoolEq;
            case TypeKind.Enum: return BoundBinaryOp.EnumEq;
            case TypeKind.String: return BoundBinaryOp.StringEq;
        }
        return BoundBinaryOp.IntEq;
    }

    // A property pattern: the object is not null (with a type: it is of that type, tested on the object taken as that type; a `T?`: it has a value), then its members in order.
    // A struct is never null. A member is read once: into a temporary when its pattern reads it more than once
    private BoundExpr Property(BoundExpr subject, BoundPropertyPattern p)
    {
        var origin = p.Origin;
        var type = TypeSym.BoolType;
        var before = new List<BoundStat>();
        var holder = subject;
        BoundExpr? test = null;
        if (subject.Type.Kind == TypeKind.Nullable)
        {
            test = new BoundUnary(BoundUnaryOp.HasValue, subject, type, origin);
            holder = new BoundConversion(BoundConversionKind.FromNullable, subject, subject.Type.Elem, origin);
        }
        else if (subject.Type.IsValueType) test = null;
        else if (p.Target == null) test = new BoundBinary(subject.Type.Kind == TypeKind.String ? BoundBinaryOp.StringNe : BoundBinaryOp.RefNe, subject, new BoundLiteral(new ConstValue(ConstKind.Null), subject.Type, origin), type, origin);
        else
        {
            if (!Same(p.Target, subject.Type)) holder = Temp(new BoundConversion(BoundConversionKind.As, subject, p.Target, origin), before);
            test = new BoundTypeTest(holder, p.Target, type, origin);
        }
        foreach (var m in p.Members)
        {
            if (Reads(m.Pattern, m.Type) == 0) continue;
            BoundExpr value = m.Member.Builtin != "" ? new BoundBuiltinMember(holder, m.Member, m.Type, origin)
                : m.Accessed ? new BoundProperty(holder, m.Member, null, m.Type, origin) : new BoundField(holder, m.Member, m.Type, origin);
            BoundExpr matched;
            if (Reads(m.Pattern, m.Type) <= 1) matched = Test(value, m.Pattern);
            else
            {
                var read = new List<BoundStat>();
                var member = Temp(value, read);
                matched = new BoundSequence(read, Test(member, m.Pattern), type, origin);
            }
            test = test == null ? matched : new BoundBinary(BoundBinaryOp.BoolAnd, test, matched, type, origin);
        }
        if (test == null) test = new BoundLiteral(ConstValue.OfBool(true), type, origin);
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
