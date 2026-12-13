using System.Collections.Generic;

namespace Tcs;

// What is known at one point of a body: whether control reaches it (C# §13.2), and which tracked locals are assigned on every path to it (C# §9.4.4).
// The two are separate facts. Control reaches the code after `if (c || true) return;`, because only a condition that is a constant as a whole decides
// what control reaches; yet every local counts as assigned there, because no evaluation of `c || true` gives false.
public sealed class FlowState
{
    public bool Reachable = true;
    // Every local counts as assigned: no path leads here (control does not reach it, or it is the state of a condition for a value it never has)
    private bool _all;
    // null while no tracked local is assigned. A body tracks few locals: a list is searched faster than a set is made
    private List<LocalSym>? _assigned;

    public FlowState Copy()
    {
        var s = new FlowState();
        s.Reachable = Reachable;
        s._all = _all;
        if (_assigned != null) s._assigned = new List<LocalSym>(_assigned);
        return s;
    }

    // The state where control does not come
    public static FlowState Dead()
    {
        var s = new FlowState();
        s.Reachable = false;
        s._all = true;
        return s;
    }

    // The state of a condition for the value it never has, where control reaches the condition as it reaches this state
    public FlowState Never()
    {
        var s = new FlowState();
        s.Reachable = Reachable;
        s._all = true;
        return s;
    }

    // The point two paths meet at: control reaches it when it reaches either, and a local is assigned when both paths assign it
    public static FlowState Join(FlowState a, FlowState b)
    {
        FlowState s;
        if (a._all) s = b.Copy();
        else if (b._all) s = a.Copy();
        else
        {
            s = new FlowState();
            if (a._assigned != null && b._assigned != null)
            {
                foreach (var l in a._assigned)
                {
                    if (b._assigned.Contains(l)) s.Assign(l);
                }
            }
        }
        s.Reachable = a.Reachable || b.Reachable;
        return s;
    }

    public bool Has(LocalSym l) => _all || _assigned != null && _assigned.Contains(l);

    public void Assign(LocalSym l)
    {
        if (_assigned == null) _assigned = new List<LocalSym>();
        if (!_assigned.Contains(l)) _assigned.Add(l);
    }
}

// The flow analysis of one body, on the bound tree the builder gives (before any lowering): it follows control through the statements and the expressions
// in the order they are evaluated, with a FlowState at each point, and reports what C# decides from that state.
// - CS0165: a local that is not assigned where it is declared (LocalSym.Tracked: no initializer, the variable of a pattern, `out var`) is read at a point where it is not assigned.
// - CS0269: an out parameter is read at a point where it is not assigned.
// - CS0177: a return is reached at a point where an out parameter is not assigned. For the end of the body the binder reports it, from AssignedAtEnd.
// - CS1643: control reaches the end of the body of a function value that gives a value.
// - CS0163: control reaches the end of a switch section.
// - Whether control reaches the end of the body (EndReachable): the binder reports CS0161 for a body that gives a value.
// What control reaches is decided as C# decides it (§13.2): from the statements and from conditions that are constants, not from what a condition computes.
//
// Each node kind has one transfer: what the state is after it, given the state before it. A condition has two states after it, one for true and one for false
// (Cond): `&&`, `||`, `!` and a constant give different ones. A loop needs no iteration: its body only adds assignments, so the state where the body starts is
// the state where the loop is entered. The body of a function value is checked with the state where the value is made, and nothing it does flows out.
public sealed class Flow
{
    private readonly Diagnostics _diags;
    private FlowState _s = new FlowState();
    // The two states after the condition Cond just walked
    private FlowState _whenTrue = new FlowState();
    private FlowState _whenFalse = new FlowState();
    // For each enclosing statement a break or a continue jumps to (a loop, a switch): the states of the jumps to it met so far (null: none)
    private List<FlowState?> _breaks = new List<FlowState?>();
    private List<FlowState?> _continues = new List<FlowState?>();
    // The labeled statements the walk is inside, and for each the state where a leave of it left (null when none has)
    private List<IlLabel> _labels = new List<IlLabel>();
    private List<FlowState?> _left = new List<FlowState?>();
    private List<bool> _isLoop = new List<bool>();
    // A local is reported once in a body
    private readonly HashSet<LocalSym> _reported = new HashSet<LocalSym>();
    // Inside a function value made where control does not reach: every local counts as assigned there
    private int _unreached;

    // The out parameters of the body being checked (null: none, and inside a function value)
    private List<LocalSym>? _outs;
    // The state at the end of the body Body checked last
    private FlowState _end = new FlowState();

    // Whether control reaches the end of the body Body checked last
    public bool EndReachable;

    // Whether a tracked local is assigned at the end of the body Body checked last
    public bool AssignedAtEnd(LocalSym local) => !local.Tracked || _end.Has(local);

    public Flow(Diagnostics diags)
    {
        _diags = diags;
    }

    // Checks one body, of a member with these out parameters (null: none). The same Flow checks any number of bodies, one after another
    public void Body(BoundBlock body, List<LocalSym>? outs)
    {
        _outs = outs;
        _s = new FlowState();
        _breaks.Clear();
        _continues.Clear();
        _isLoop.Clear();
        _reported.Clear();
        _unreached = 0;
        Block(body);
        _end = _s;
        EndReachable = _s.Reachable;
    }

    // ---- Statements ----

    private void Block(BoundBlock block)
    {
        foreach (var s in block.Stats) Stat(s);
    }

    private void Stat(BoundStat s)
    {
        if (s is BoundExprStat stat) Expr(stat.E);
        else if (s is BoundLocalDecl decl)
        {
            if (decl.Init != null)
            {
                Expr(decl.Init);
                Assign(decl.Local);
            }
        }
        else if (s is BoundIf branch)
        {
            Branch(branch.Cond);
            var otherwise = _whenFalse;
            _s = _whenTrue;
            Block(branch.Then);
            var afterThen = _s;
            _s = otherwise;
            if (branch.Else != null) Block(branch.Else);
            _s = FlowState.Join(afterThen, _s);
        }
        else if (s is BoundReturn ret)
        {
            if (ret.Value != null) Expr(ret.Value);
            if (_outs != null && _s.Reachable)
            {
                foreach (var o in _outs)
                {
                    if (o.Tracked && !_s.Has(o)) Report("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", ret.Origin);
                }
            }
            _s = FlowState.Dead();
        }
        else if (s is BoundWhile loop)
        {
            Branch(loop.Cond);
            var exit = _whenFalse;
            PushTarget(true);
            _s = _whenTrue;
            Block(loop.Body);
            if (loop.Step != null)
            {
                // A continue goes to the step
                var again = _continues[_continues.Count - 1];
                if (again != null) _s = FlowState.Join(_s, again);
                Block(loop.Step);
            }
            _s = JoinBreaks(PopTarget(), exit);
        }
        else if (s is BoundDoWhile repeat)
        {
            PushTarget(true);
            Block(repeat.Body);
            // A continue goes to the test
            var again = _continues[_continues.Count - 1];
            if (again != null) _s = FlowState.Join(_s, again);
            Branch(repeat.Cond);
            _s = JoinBreaks(PopTarget(), _whenFalse);
        }
        else if (s is BoundCount count)
        {
            Expr(count.Start);
            Assign(count.Local);
            Expr(count.Limit);
            var exit = _s.Copy();
            PushTarget(true);
            Block(count.Body);
            _s = JoinBreaks(PopTarget(), exit);
        }
        else if (s is BoundScope scope) Block(scope.Body);
        else if (s is BoundForeach each)
        {
            Expr(each.Collection);
            // The body may never run, and what it assigns is not assigned after the loop
            var exit = _s.Copy();
            PushTarget(true);
            Block(each.Body);
            PopTarget();
            _s = exit;
        }
        else if (s is BoundSwitch choice) Switch(choice);
        else if (s is BoundBreak) Jump(_breaks, false);
        else if (s is BoundContinue) Jump(_continues, true);
        else if (s is BoundMultiAssign multi)
        {
            // The operands of the targets are evaluated before the right side, and the targets are written after it
            foreach (var t in multi.Targets) Place(t);
            Block(multi.Before);
            foreach (var v in multi.Values) Expr(v);
            foreach (var t in multi.Targets) Written(t);
        }
        else if (s is BoundLabeled labeled)
        {
            _labels.Add(labeled.Label);
            _left.Add(null);
            Block(labeled.Body);
            int top = _labels.Count - 1;
            _s = JoinBreaks(_left[top], _s);
            _labels.RemoveAt(top);
            _left.RemoveAt(top);
        }
        else if (s is BoundLeave leave)
        {
            int at = _labels.IndexOf(leave.Label);
            if (at >= 0) _left[at] = _left[at] == null ? _s.Copy() : FlowState.Join(_left[at]!, _s);
            _s = FlowState.Dead();
        }
        else if (s is BoundNoMatch) _s = FlowState.Dead();
    }

    private void Switch(BoundSwitch choice)
    {
        Expr(choice.Input);
        var entry = _s.Copy();
        PushTarget(false);
        // Whether some section always runs: then control leaves the switch only by a break
        bool always = false;
        // On a constant input, a section none of whose cases is the constant is not reachable, and one with a case that is it always runs
        var constant = ConstantOf(choice.Input);
        foreach (var section in choice.Sections)
        {
            _s = entry.Copy();
            if (constant != null)
            {
                int match = SectionMatch(section, constant);
                if (match == 0) _s = FlowState.Dead();
                else if (match == 2) always = true;
            }
            if (section.Default) always = true;
            // The body starts where the ways into the section meet: each case that matched (its variable assigned, its `when` true), and the default
            var start = section.Default ? _s.Copy() : null;
            var before = _s;
            foreach (var c in section.Cases)
            {
                if (c.When == null && AlwaysMatches(c.Pattern, choice.Input.Type)) always = true;
                _s = before.Copy();
                Matched(c);
                start = start == null ? _s : FlowState.Join(start, _s);
            }
            _s = start ?? before;
            Block(section.Body);
            if (_s.Reachable) Report("CS0163", "Control cannot fall through from one case label to another", section.Origin);
        }
        var left = PopTarget();
        _s = always ? FlowState.Dead() : entry;
        if (left != null) _s = FlowState.Join(_s, left);
    }

    // Whether a pattern matches every input of the type: `var x` and `_`, a value type on an input of that type, and `{ }` on an input of a value type that is not a `T?`
    private static bool AlwaysMatches(BoundPattern pattern, TypeSym input)
    {
        if (pattern is BoundAnyPattern) return true;
        bool value = input.IsValueType && !input.IsNullable;
        if (pattern is BoundTypePattern type) return value && TypeSym.Same(type.Target, input);
        if (pattern is BoundPropertyPattern property) return value && property.Members.Count == 0 && (property.Target == null || TypeSym.Same(property.Target, input));
        return false;
    }

    // The state after a case matched: its variable has the input, and its `when` was true
    private void Matched(BoundCase c)
    {
        if (c.Local != null) Assign(c.Local);
        if (c.When != null)
        {
            Cond(c.When);
            _s = _whenTrue;
        }
    }

    // The value of an expression C# takes as a constant where it decides what is reachable: a literal, or a const local. Null for any other expression
    private static ConstValue? ConstantOf(BoundExpr e)
    {
        if (e is BoundLiteral lit) return lit.Value;
        if (e is BoundLocal local && local.Local.IsConst) return local.Local.ConstVal;
        return null;
    }

    // The cases of a section against the constant input v: 0 when none is v, 1 when one may match, 2 when one is v with no `when`
    private static int SectionMatch(BoundSwitchSection section, ConstValue v)
    {
        if (section.Default) return 1;
        int result = 0;
        foreach (var c in section.Cases)
        {
            var value = c.Pattern is BoundConstantPattern constant ? constant.Value.Value : null;
            if (value == null || value.Kind == ConstKind.Null) return 1;
            if (SameConst(value, v)) result = c.When == null ? 2 : 1;
        }
        return result;
    }

    private static bool SameConst(ConstValue a, ConstValue b)
    {
        if (a.Kind != b.Kind) return false;
        switch (a.Kind)
        {
            case ConstKind.Int: return a.I == b.I;
            case ConstKind.Bool: return a.B == b.B;
            case ConstKind.String: return a.S == b.S;
            // A constant pattern compares as object.Equals does: NaN is NaN
            case ConstKind.Float: return a.F == b.F || a.IsNaN() && b.IsNaN();
        }
        return false;
    }

    private void PushTarget(bool isLoop)
    {
        _breaks.Add(null);
        _continues.Add(null);
        _isLoop.Add(isLoop);
    }

    // Leaves the innermost target, and gives the state of the breaks to it (null: none)
    private FlowState? PopTarget()
    {
        int top = _breaks.Count - 1;
        var b = _breaks[top];
        _breaks.RemoveAt(top);
        _continues.RemoveAt(top);
        _isLoop.RemoveAt(top);
        return b;
    }

    private static FlowState JoinBreaks(FlowState? breaks, FlowState normal) => breaks == null ? normal : FlowState.Join(normal, breaks);

    // A break jumps to the innermost loop or switch, a continue to the innermost loop
    private void Jump(List<FlowState?> targets, bool loopOnly)
    {
        int i = targets.Count - 1;
        if (loopOnly)
        {
            while (i >= 0 && !_isLoop[i]) i--;
        }
        if (i >= 0)
        {
            var met = targets[i];
            targets[i] = met == null ? _s.Copy() : FlowState.Join(met, _s);
        }
        _s = FlowState.Dead();
    }

    // ---- Expressions ----

    private static bool IsConstant(BoundExpr e, bool value)
    {
        var c = ConstantOf(e);
        return c != null && c.Kind == ConstKind.Bool && c.B == value;
    }

    // The condition a statement branches on. Control does not reach the branch of the value a constant condition never has;
    // a condition that is not a constant as a whole (`c || true`) leaves both branches reachable
    private void Branch(BoundExpr cond)
    {
        Cond(cond);
        if (IsConstant(cond, true)) _whenFalse = FlowState.Dead();
        else if (IsConstant(cond, false)) _whenTrue = FlowState.Dead();
    }

    // A condition: leaves the state for true in _whenTrue, the state for false in _whenFalse, and their join in _s
    private void Cond(BoundExpr e)
    {
        FlowState t;
        FlowState f;
        if (IsConstant(e, true))
        {
            t = _s.Copy();
            f = _s.Never();
        }
        else if (IsConstant(e, false))
        {
            t = _s.Never();
            f = _s.Copy();
        }
        else if (e is BoundUnary not && not.Op == BoundUnaryOp.BoolNot)
        {
            Cond(not.E);
            t = _whenFalse;
            f = _whenTrue;
        }
        else if (e is BoundBinary both && both.Op == BoundBinaryOp.BoolAnd)
        {
            Cond(both.L);
            var leftFalse = _whenFalse;
            _s = _whenTrue;
            Cond(both.R);
            t = _whenTrue;
            f = FlowState.Join(leftFalse, _whenFalse);
        }
        else if (e is BoundBinary either && either.Op == BoundBinaryOp.BoolOr)
        {
            Cond(either.L);
            var leftTrue = _whenTrue;
            _s = _whenFalse;
            Cond(either.R);
            t = FlowState.Join(leftTrue, _whenTrue);
            f = _whenFalse;
        }
        else if (e is BoundIs test)
        {
            // The variable of the pattern has the input when the pattern matched
            Expr(test.Input);
            t = _s.Copy();
            if (test.Local != null && test.Local.Tracked) t.Assign(test.Local);
            f = AlwaysMatches(test.Pattern, test.Input.Type) ? _s.Never() : _s.Copy();
        }
        else
        {
            Expr(e);
            t = _s.Copy();
            f = _s.Copy();
        }
        _whenTrue = t;
        _whenFalse = f;
        _s = FlowState.Join(t, f);
    }

    private void Expr(BoundExpr e)
    {
        if (e is BoundLiteral) return;
        if (e is BoundLocal read)
        {
            Read(read);
            return;
        }
        if (e is BoundAssign assign)
        {
            Place(assign.Target);
            Expr(assign.Value);
            Written(assign.Target);
            return;
        }
        if (e is BoundCompoundAssign compound)
        {
            Expr(compound.Target);
            if (compound.Op == BoundBinaryOp.Coalesce) Maybe(compound.Value);
            else Expr(compound.Value);
            return;
        }
        if (e is BoundBinary bin)
        {
            if (bin.Op == BoundBinaryOp.BoolAnd || bin.Op == BoundBinaryOp.BoolOr) Cond(e);
            else
            {
                Expr(bin.L);
                if (bin.Op == BoundBinaryOp.Coalesce) Maybe(bin.R);
                else Expr(bin.R);
            }
            return;
        }
        if (e is BoundUnary unary)
        {
            if (unary.Op == BoundUnaryOp.BoolNot) Cond(e);
            else Expr(unary.E);
            return;
        }
        if (e is BoundConditional choice)
        {
            Cond(choice.Cond);
            var otherwise = _whenFalse;
            _s = _whenTrue;
            Expr(choice.WhenTrue);
            var afterTrue = _s;
            _s = otherwise;
            Expr(choice.WhenFalse);
            _s = FlowState.Join(afterTrue, _s);
            return;
        }
        if (e is BoundOutCall call)
        {
            Expr(call.Call);
            // The places are written when the call has returned
            foreach (var place in call.Outs) Written(place);
            return;
        }
        if (e is BoundSequence seq)
        {
            foreach (var s in seq.Before) Stat(s);
            Expr(seq.Value);
            return;
        }
        if (e is BoundLambda made)
        {
            Lambda(made);
            return;
        }
        if (e is BoundIs)
        {
            Cond(e);
            return;
        }
        if (e is BoundSwitchValue value)
        {
            SwitchValue(value);
            return;
        }
        foreach (var x in BoundNodes.Operands(e)) Expr(x);
    }

    // An operand that is evaluated or not: what it assigns is not assigned afterwards
    private void Maybe(BoundExpr e)
    {
        var without = _s.Copy();
        Expr(e);
        _s = FlowState.Join(without, _s);
    }

    // A place that is written: its operands are evaluated, and a local is not read
    private void Place(BoundExpr target)
    {
        if (target is BoundLocal || target is BoundDiscard) return;
        Expr(target);
    }

    private void Written(BoundExpr target)
    {
        if (target is BoundLocal local && _s.Reachable) Assign(local.Local);
    }

    private void Assign(LocalSym local)
    {
        if (local.Tracked) _s.Assign(local);
    }

    private void Read(BoundLocal read)
    {
        var local = read.Local;
        if (!local.Tracked || _unreached > 0 || _s.Has(local) || _reported.Contains(local)) return;
        _reported.Add(local);
        if (local.IsParam) Report("CS0269", "Use of unassigned out parameter '" + local.Name + "'", read.Origin);
        else Report("CS0165", "Use of unassigned local variable '" + local.Name + "'", read.Origin);
    }

    private void Report(string code, string message, IlPos? at)
    {
        _diags.Error(code, message, at != null ? at.Source : null, at != null ? at.Pos : 0);
    }

    // The body of a function value: it starts with the state where the value is made, its jumps stay in it, and what it assigns is not assigned outside.
    // Control reaches the start of the body whether or not it reaches where the value is made: the body is a body of its own
    private void Lambda(BoundLambda made)
    {
        var outer = _s;
        var breaks = _breaks;
        var continues = _continues;
        var isLoop = _isLoop;
        var outs = _outs;
        _outs = null;
        _breaks = new List<FlowState?>();
        _continues = new List<FlowState?>();
        _isLoop = new List<bool>();
        bool unreached = !outer.Reachable;
        if (unreached) _unreached++;
        _s = unreached ? new FlowState() : outer.Copy();
        Block(made.Body);
        var gives = made.Type.Ret;
        if (_s.Reachable && gives != null && gives.Kind != TypeKind.Void && !gives.IsError)
            Report("CS1643", "Not all code paths return a value in lambda expression of type '" + made.Type.Display() + "'", made.Origin);
        if (unreached) _unreached--;
        _outs = outs;
        _breaks = breaks;
        _continues = continues;
        _isLoop = isLoop;
        _s = outer;
    }

    // A switch expression: each arm starts with the state after the input, and its value is evaluated when its `when` is true
    private void SwitchValue(BoundSwitchValue choice)
    {
        Expr(choice.Input);
        var entry = _s.Copy();
        FlowState? result = null;
        foreach (var arm in choice.Arms)
        {
            _s = entry.Copy();
            Matched(arm.Case);
            Expr(arm.Value);
            result = result == null ? _s : FlowState.Join(result, _s);
        }
        _s = result ?? entry;
    }
}
