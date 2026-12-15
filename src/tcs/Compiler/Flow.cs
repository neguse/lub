using System.Collections.Generic;

namespace Tcs;

// What is known at one point of a body: which tracked locals are assigned on every path to it (C# §9.4.4).
// What control reaches is a separate fact (Reach): control reaches the code after `if (c || true) return;`, because only a condition that is a constant
// as a whole decides what control reaches; yet every local counts as assigned there, because no evaluation of `c || true` gives false.
public sealed class FlowState
{
    // Every local counts as assigned: no path leads here (a return, a break or a continue left before it, or it is the state of a condition for a value it never has)
    private bool _all;
    // null while no tracked local is assigned. A body tracks few locals: a list is searched faster than a set is made
    private List<LocalSym>? _assigned;

    public FlowState Copy()
    {
        var s = new FlowState();
        s._all = _all;
        if (_assigned != null) s._assigned = new List<LocalSym>(_assigned);
        return s;
    }

    // The state no path leads to
    public static FlowState None()
    {
        var s = new FlowState();
        s._all = true;
        return s;
    }

    // The point two paths meet at: a local is assigned when both paths assign it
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
        return s;
    }

    public bool Has(LocalSym l) => _all || _assigned != null && _assigned.Contains(l);

    public void Assign(LocalSym l)
    {
        if (_assigned == null) _assigned = new List<LocalSym>();
        if (!_assigned.Contains(l)) _assigned.Add(l);
    }
}

// What the flow analysis found in one body: the diagnostics of its statements, and what C# decides at the end of the body.
// The diagnostics have no file and a position relative to the anchor of the body (BoundPos.None for none): the caller places them in the file of the body.
// What is said of the end is for the caller to report at the member the body is of, which a bound body does not know: a body that gives a value and whose
// end control reaches (CS0161), and the out parameters it leaves unassigned there (CS0177).
public sealed class FlowResult
{
    public readonly List<Diagnostic> Diagnostics;
    // Whether control reaches the end of the body (Reach decides it)
    public readonly bool EndReachable;
    // The out parameters of the body that are not assigned where control reaches its end; empty when control does not reach it
    public readonly List<LocalSym> UnassignedAtEnd;

    public FlowResult(List<Diagnostic> diagnostics, bool endReachable, List<LocalSym> unassignedAtEnd)
    {
        Diagnostics = diagnostics;
        EndReachable = endReachable;
        UnassignedAtEnd = unassignedAtEnd;
    }
}

// The flow analysis of one body, on the bound tree the binder gives (before any lowering): it follows control through the statements and the expressions
// in the order they are evaluated, with a FlowState at each point, and reports what C# decides from that state.
// - CS0165: a local that is not assigned where it is declared (LocalSym.Tracked: no initializer, the variable of a pattern, `out var`) is read at a point where it is not assigned.
// - CS0269: an out parameter is read at a point where it is not assigned.
// - CS0177: a return is reached at a point where an out parameter is not assigned. For the end of the body the result says which (FlowResult.UnassignedAtEnd).
// - CS0163: control reaches the end of a switch section; CS1643: control reaches the end of the body of a function value that gives a value (what control reaches is Reach's).
//
// Each node kind has one transfer: what the state is after it, given the state before it. A condition has two states after it, one for true and one for false
// (Cond): `&&`, `||`, `!` and a constant give different ones. A loop needs no iteration: its body only adds assignments, so the state where the body starts is
// the state where the loop is entered. The body of a function value is checked with the state where the value is made, and nothing it does flows out.
//
// The analysis is a function of the body: it reads the tree and the facts the binder wrote on its locals, and writes nothing but the state of its own walk.
public sealed class Flow
{
    private readonly List<Diagnostic> _found = new List<Diagnostic>();
    private FlowState _s = new FlowState();
    // The two states after the condition Cond just walked
    private FlowState _whenTrue = new FlowState();
    private FlowState _whenFalse = new FlowState();
    // For each enclosing statement a break or a continue jumps to (a loop, a switch): the states of the jumps to it met so far (null: none)
    private List<FlowState?> _breaks = new List<FlowState?>();
    private List<FlowState?> _continues = new List<FlowState?>();
    // The labeled statements the walk is inside, and for each the state where a leave of it left (null when none has)
    private List<BoundLabel> _labels = new List<BoundLabel>();
    private List<FlowState?> _left = new List<FlowState?>();
    private List<bool> _isLoop = new List<bool>();
    // A local is reported once in a body (null: none is yet; made then, as most bodies report none)
    private HashSet<LocalSym>? _reported;
    // The out parameters of the body being walked (null: none, and inside a function value)
    private List<LocalSym>? _outs;

    private Flow(List<LocalSym>? outs)
    {
        _outs = outs;
    }

    /// <summary>bind した body (C# の error が無く、木のあるもの) の flow analysis。body の木と local の事実だけを読み、何も書かない。</summary>
    public static FlowResult Analyze(BoundBody body)
    {
        var block = body.Block!;
        var flow = new Flow(OutsOf(body));
        flow.Block(block);
        bool end = flow.EndReachable(block);
        var unassigned = new List<LocalSym>();
        if (end && flow._outs != null)
        {
            foreach (var o in flow._outs)
            {
                if (o.Tracked && !flow._s.Has(o)) unassigned.Add(o);
            }
        }
        return new FlowResult(flow._found, end, unassigned);
    }

    // The out parameters among the parameters of the body (null: none)
    private static List<LocalSym>? OutsOf(BoundBody body)
    {
        List<LocalSym>? outs = null;
        foreach (var l in body.Locals)
        {
            if (!l.IsParam || !l.IsOut) continue;
            if (outs == null) outs = new List<LocalSym>();
            outs.Add(l);
        }
        return outs;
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
            Cond(branch.Cond);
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
            if (_outs != null)
            {
                foreach (var o in _outs)
                {
                    if (o.Tracked && !_s.Has(o)) Report("CS0177", "The out parameter '" + o.Name + "' must be assigned to before control leaves the current method", ret.Pos);
                }
            }
            _s = FlowState.None();
        }
        else if (s is BoundWhile loop)
        {
            Cond(loop.Cond);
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
            Cond(repeat.Cond);
            _s = JoinBreaks(PopTarget(), _whenFalse);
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
        else if (s is BoundDeconstruct multi)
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
            _s = FlowState.None();
        }
        else if (s is BoundNoMatch) _s = FlowState.None();
    }

    private void Switch(BoundSwitch choice)
    {
        Expr(choice.Input);
        var entry = _s.Copy();
        PushTarget(false);
        // Whether some section always runs: then control leaves the switch only by a break
        bool always = false;
        // On a constant input, a section none of whose cases is the constant is not reachable, and one with a case that is it always runs
        var constant = Reach.ConstantOf(choice.Input);
        foreach (var section in choice.Sections)
        {
            _s = entry.Copy();
            if (constant != null)
            {
                int match = Reach.SectionMatch(section, constant);
                if (match == 0) _s = FlowState.None();
                else if (match == 2) always = true;
            }
            if (section.Default || Reach.AlwaysRuns(section, choice.Input.Type)) always = true;
            // The body starts where the ways into the section meet: each case that matched (its variable assigned, its `when` true), and the default
            var start = section.Default ? _s.Copy() : null;
            var before = _s;
            foreach (var c in section.Cases)
            {
                _s = before.Copy();
                Matched(c);
                start = start == null ? _s : FlowState.Join(start, _s);
            }
            _s = start ?? before;
            Block(section.Body);
        }
        var left = PopTarget();
        _s = always ? FlowState.None() : entry;
        if (left != null) _s = FlowState.Join(_s, left);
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
        _s = FlowState.None();
    }

    // ---- Expressions ----

    // A condition: leaves the state for true in _whenTrue, the state for false in _whenFalse, and their join in _s
    private void Cond(BoundExpr e)
    {
        FlowState t;
        FlowState f;
        if (Reach.IsConstant(e, true))
        {
            t = _s.Copy();
            f = FlowState.None();
        }
        else if (Reach.IsConstant(e, false))
        {
            t = FlowState.None();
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
        else if (e is BoundIsPattern test)
        {
            // The variable of the pattern has the input when the pattern matched
            Expr(test.Input);
            t = _s.Copy();
            if (test.Local != null && test.Local.Tracked) t.Assign(test.Local);
            f = Reach.AlwaysMatches(test.Pattern, test.Input.Type) ? FlowState.None() : _s.Copy();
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
        if (e is BoundConst) return;
        if (e is LocalPlace read)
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
                Expr(bin.R);
            }
            return;
        }
        if (e is BoundCoalesce coalesce)
        {
            Expr(coalesce.L);
            Maybe(coalesce.R);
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
        if (e is BoundIsPattern)
        {
            Cond(e);
            return;
        }
        if (e is BoundSwitchExpr value)
        {
            SwitchValue(value);
            return;
        }
        if (e is BoundConditionalAccess access)
        {
            Expr(access.Recv);
            Maybe(access.WhenNotNull);
            return;
        }
        if (e is BoundObjectInit created)
        {
            Expr(created.Source);
            foreach (var s in created.Inits) Stat(s);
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
        if (target is LocalPlace || target is DiscardPlace) return;
        Expr(target);
    }

    private void Written(BoundExpr target)
    {
        if (target is LocalPlace local) Assign(local.Local);
    }

    private void Assign(LocalSym local)
    {
        if (local.Tracked) _s.Assign(local);
    }

    private void Read(LocalPlace read)
    {
        var local = read.Local;
        if (!local.Tracked || _s.Has(local) || _reported != null && _reported.Contains(local)) return;
        if (_reported == null) _reported = new HashSet<LocalSym>();
        _reported.Add(local);
        if (local.IsParam) Report("CS0269", "Use of unassigned out parameter '" + local.Name + "'", read.Pos);
        else Report("CS0165", "Use of unassigned local variable '" + local.Name + "'", read.Pos);
    }

    // Whether control reaches the end of a body (Reach decides it), with each switch section in it whose end control reaches reported (CS0163)
    private bool EndReachable(BoundBlock body)
    {
        List<BoundSwitchSection>? fallThrough;
        bool end = Reach.EndReachable(body, out fallThrough);
        if (fallThrough != null)
        {
            foreach (var section in fallThrough) Report("CS0163", "Control cannot fall through from one case label to another", section.Pos);
        }
        return end;
    }

    // A diagnostic has no file and the position of the node in its body (BoundPos.None for none)
    private void Report(string code, string message, int at)
    {
        _found.Add(new Diagnostic(code, message, null, at, true));
    }

    // The body of a function value: it starts with the state where the value is made, its jumps stay in it, and what it assigns is not assigned outside.
    // Control reaches the start of the body whether or not it reaches where the value is made: the body is a body of its own, and Reach decides what control reaches in it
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
        _s = outer.Copy();
        Block(made.Body);
        var gives = made.Type.Ret;
        if (EndReachable(made.Body) && gives != null && gives.Kind != TypeKind.Void && !gives.IsError)
            Report("CS1643", "Not all code paths return a value in lambda expression of type '" + made.Type.Display() + "'", made.Pos);
        _outs = outs;
        _breaks = breaks;
        _continues = continues;
        _isLoop = isLoop;
        _s = outer;
    }

    // A switch expression: each arm starts with the state after the input, and its value is evaluated when its `when` is true
    private void SwitchValue(BoundSwitchExpr choice)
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
