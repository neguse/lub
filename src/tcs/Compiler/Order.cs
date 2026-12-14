using System.Collections.Generic;

namespace Tcs;

// The order pass: the one place that decides in what order a body evaluates its operands and where it faults.
// C# evaluates the operands of a node from left to right. After this pass no node depends on that: what acts (runs code of the program, writes something,
// makes an object, or can fault) is an operation, a statement runs at most one operation, and every operand is an expression that does nothing.
// An operation is the whole value of its statement: the initial value of a local, the value assigned to a local, the value returned, or an expression statement.
// An operation in any other position goes to a temporary, in order; an operand to its left whose value it could change (one that is not stable:
// not a literal, `this`, a local nothing writes meanwhile, a temporary) goes to a temporary before it.
// The right operand of `&&`, `||` and `??` and the arms of `?:` are evaluated only when they are needed: when one has an operation, the choice becomes
// statements. In the position of a condition (of an if or of a loop) it is a jump: each operand is tested in turn and leaves a labeled statement,
// so the condition is never made a value. Anywhere else the value goes to a temporary that an if writes.
// The check for a null receiver (BoundNonNull) goes where C# finds the null: a field read checks right after the receiver, a call and a field write check after the arguments and the value.
// A value of a built-in type (a string, an array, a collection) has no BoundNonNull: the operation that takes it finds the null, so the operation is what acts.
// A compound assignment (`x op= v`, `++`, `--`) is opened here into a read, the operation and a write, after the operands of its target are made safe to evaluate twice.
// An assignment in the position of a value becomes a statement before the expression that uses it, and its value a stable expression (the value written, or for `x++` the value read).
// A call that also writes places (out arguments) becomes a statement too: its operands are evaluated as those of the call, then the call runs, then its value and the values for the places are written.
// C# evaluates the operands of an out place with the other arguments, from left to right; a place is a local or a discard here, which has none.
//
// A sequence (BoundSequence, what a lowering pass makes of an expression that needs statements) is opened the same way: its statements, in order, then its value.
//
// The locals that are not stable. A local changes in two ways: a statement writes it, or something inside an expression writes it
// (an assignment or a call with an out argument in the position of a value, a statement of a sequence).
// A statement runs between two expressions, never while one is evaluated, so it cannot come between two operands of a node.
// A method that is called cannot write a local of its caller. So the only locals an operand can change after another operand read them are
// the ones written inside an expression, anywhere in the body: those are unstable (a property of the local, not of the place it is read), and a read of one is pinned like any other value that changes.
// A statement this pass makes from such an expression writes only these locals and its own temporaries, which are read only after it.
// A local a sequence declares is its own temporary: only the sequence writes it, before its value is read, so it is stable.
//
// Function values. The body of a function value (BoundLambda) is a body of its own: it is ordered by the same rules, nested in the body that makes the value,
// and its temporaries are numbered on with those of the body around it. Making the value does nothing and its value does not change, so it is a stable operand.
// The body has the variables of the bodies around it, not their values. So a call can write a local of its caller after all: any call may run a function value,
// whoever holds it, and that one may write a local it has from a body around it. A local written inside a function value other than the body that declares it
// (by a statement or inside an expression, at any depth of nesting) is therefore unstable too, in every body that reads it: the one that declares it,
// the function value that writes it, and any other function value that has it. A local that function values only read is not: its writes are statements of
// the body that declares it, and no statement of that activation runs while one of its expressions, or a function value called from it, is evaluated.
// The rule is a property of the local, as above: it does not look at whether the function value exists yet where the local is read.
// A call of a function value (BoundInvoke) is a call on a receiver: the value, the arguments, then the call, which finds a null value.
//
// Structs. A value of a struct is in a variable or is a value (Places). A read of a variable is like a read of a local: it does nothing, and it is stable when
// nothing can write the variable meanwhile. A field of a struct is part of the struct: it is stable when the struct is.
// A place generalizes: `a.b.c` through fields of structs is one place, and its operands are the values that find it (the object the outermost struct is in,
// or the array and the index of the element it is). The object a struct is in is checked where the place is found, before what comes after (the value of
// an assignment, the arguments of a call), because C# takes the place of the struct first; an element of an array a place is inside is read once there
// (and dropped) when something that comes after acts, so that a null array and an index out of range fault there too.
// A method or an accessor called on a variable of a struct is called on the variable, not on its value: the operands of the place are evaluated, then the arguments,
// and the call reads and writes the variable as it is then (C# §12.6.6). The same holds for a built-in method on a variable of a value type (`x.CompareTo(y)`).
// Called on a value, the receiver is one more operand, evaluated first.
// A local is also unstable when a method that can change it is called on it inside an expression, and `this` of a struct when a field of it is written,
// or such a method is called on it, inside an expression.
public sealed class Order
{
    private readonly Places _places;
    // Whether `this` of a struct is written inside an expression: then a read of it, or of a field of it, is not stable
    private bool _thisUnstable;

    public Order(Symbol? function)
    {
        _places = new Places(function);
    }

    private int _temps;
    // The locals a later operand can change after an earlier operand read them
    private List<LocalSym> _unstable = new List<LocalSym>();
    // The locals declared so far inside a function value, and how many function values deep each one is declared. A local that is not here is of the body itself
    private List<LocalSym> _nested = new List<LocalSym>();
    private List<int> _nestedDepth = new List<int>();
    // How many function values deep the scan for unstable locals is
    private int _depth;

    public BoundBlock Body(BoundBlock body)
    {
        _temps = 0;
        _unstable = new List<LocalSym>();
        _nested = new List<LocalSym>();
        _nestedDepth = new List<int>();
        _depth = 0;
        _thisUnstable = false;
        Unstable(body.Stats, null);
        return Block(body);
    }

    // ---- The unstable locals ----

    // own is null for the statements of the body. For the statements of a sequence, which run inside an expression, it is the locals the sequence declares
    private void Unstable(List<BoundStat> stats, List<LocalSym>? own)
    {
        foreach (var s in stats)
        {
            if (s is BoundLocalDecl decl)
            {
                Declared(decl.Local);
                if (decl.Init != null) Unstable(decl.Init);
            }
            else if (s is BoundExprStat stat)
            {
                // The write of an assignment or of a call that is a statement runs after everything else of the statement:
                // it is a write inside an expression only when the statement is one of a sequence
                if (stat.E is BoundAssign || stat.E is BoundCompoundAssign || stat.E is BoundOutCall || stat.E is BoundCall)
                {
                    Written(stat.E, own != null, own);
                    UnstableInside(stat.E);
                }
                else Unstable(stat.E);
            }
            else if (s is BoundIf branch)
            {
                Unstable(branch.Cond);
                Unstable(branch.Then.Stats, own);
                if (branch.Else != null) Unstable(branch.Else.Stats, own);
            }
            else if (s is BoundWhile loop)
            {
                Unstable(loop.Cond);
                Unstable(loop.Body.Stats, own);
                if (loop.Step != null) Unstable(loop.Step.Stats, own);
            }
            else if (s is BoundDoWhile repeat)
            {
                Unstable(repeat.Body.Stats, own);
                Unstable(repeat.Cond);
            }
            else if (s is BoundCount count)
            {
                Declared(count.Local);
                Unstable(count.Start);
                Unstable(count.Limit);
                Unstable(count.Body.Stats, own);
            }
            else if (s is BoundScope scope) Unstable(scope.Body.Stats, own);
            else if (s is BoundLabeled labeled) Unstable(labeled.Body.Stats, own);
            else if (s is BoundForeach each)
            {
                Declared(each.Local);
                Unstable(each.Collection);
                Unstable(each.Body.Stats, own);
            }
            else if (s is BoundReturn ret)
            {
                if (ret.Value != null) Unstable(ret.Value);
            }
            else if (s is BoundMultiAssign multi)
            {
                // The writes run after the operands of every target are evaluated: a local one target writes and another reads to find its place is not stable
                foreach (var target in multi.Targets)
                {
                    Written(new BoundAssign(target, target, target.Type, target.Origin), true, own);
                    UnstableInside(target);
                }
                Unstable(multi.Before.Stats, own);
                foreach (var v in multi.Values) Unstable(v);
            }
        }
    }

    // e is in the position of a value: a local it writes is unstable
    private void Unstable(BoundExpr e)
    {
        if (e is BoundSequence seq)
        {
            var own = new List<LocalSym>();
            foreach (var s in seq.Before)
            {
                if (s is BoundLocalDecl decl) own.Add(decl.Local);
            }
            Unstable(seq.Before, own);
            Unstable(seq.Value);
            return;
        }
        if (e is BoundLambda function)
        {
            _depth++;
            foreach (var p in function.Params) Declared(p);
            Unstable(function.Body.Stats, null);
            _depth--;
            return;
        }
        // An expression with no operand writes nothing: every write is to a place the expression has as an operand
        var ops = BoundNodes.Operands(e);
        if (ops.Count == 0) return;
        Written(e, true, null);
        foreach (var x in ops) Unstable(x);
    }

    // A local declared inside a function value is of that one
    private void Declared(LocalSym local)
    {
        if (_depth == 0 || _nested.Contains(local)) return;
        _nested.Add(local);
        _nestedDepth.Add(_depth);
    }

    // How many function values deep the local is declared: 0 for a local of the body itself
    private int DepthOf(LocalSym local)
    {
        int at = _nested.IndexOf(local);
        return at < 0 ? 0 : _nestedDepth[at];
    }

    // The locals e writes itself are unstable when the write is inside a function value that does not declare the local,
    // or when it is inside an expression (inExpression) and the local is not one of own
    private void Written(BoundExpr e, bool inExpression, List<LocalSym>? own)
    {
        if (e is BoundAssign assign) WrittenPlace(assign.Target, inExpression, own);
        else if (e is BoundCompoundAssign compound) WrittenPlace(compound.Target, inExpression, own);
        else if (e is BoundOutCall call)
        {
            foreach (var place in call.Outs) WrittenPlace(place, inExpression, own);
        }
        // A method or an accessor called on a variable of a struct can write the variable
        else if (e is BoundCall called && called.Recv != null && called.Recv.Type.IsValueType && Mutates(called.Method)) WrittenPlace(called.Recv, inExpression, own);
        else if (e is BoundProperty read && read.Recv != null && read.Recv.Type.IsValueType && Mutates(read.Property)) WrittenPlace(read.Recv, inExpression, own);
    }

    private void WrittenPlace(BoundExpr place, bool inExpression, List<LocalSym>? own)
    {
        if (inExpression && Places.IsInThis(place)) _thisUnstable = true;
        var root = Places.RootLocal(place);
        if (root == null || _unstable.Contains(root)) return;
        bool captured = DepthOf(root) < _depth;
        if (captured || inExpression && (own == null || !own.Contains(root))) _unstable.Add(root);
    }

    // Whether a method or a property of a struct can write the struct it is called on: not one declared readonly, and not one of a struct nothing can write
    private static bool Mutates(Symbol member)
    {
        if (member.IsStatic) return false;
        if (member.Kind != SymKind.Field && (member.Modifiers & Mods.Readonly) != 0) return false;
        var owner = member.Owner;
        return owner == null || !(owner.IsImmutable || (owner.Modifiers & Mods.Readonly) != 0);
    }

    private void UnstableInside(BoundExpr e)
    {
        foreach (var x in BoundNodes.Operands(e)) Unstable(x);
    }

    private BoundBlock Block(BoundBlock block)
    {
        var acc = new List<BoundStat>();
        foreach (var s in block.Stats) Stat(s, acc);
        return new BoundBlock(acc);
    }

    private void Stat(BoundStat s, List<BoundStat> acc)
    {
        if (s is BoundLocalDecl decl)
        {
            acc.Add(decl.Init == null ? decl : decl with { Init = Value(decl.Init, acc) });
        }
        else if (s is BoundExprStat stat)
        {
            if (stat.E is BoundOutCall call) OutCall(call, acc);
            else if (stat.E is BoundAssign assign) acc.Add(stat with { E = Assign(assign, acc) });
            else if (stat.E is BoundCompoundAssign coalesce && coalesce.Op == BoundBinaryOp.Coalesce && coalesce.Operator == null) CoalesceAssign(coalesce, acc, false);
            else if (stat.E is BoundCompoundAssign compound) acc.Add(stat with { E = Compound(compound, acc, false, out BoundExpr read) });
            else
            {
                // What is left of an expression whose operations are statements already does nothing
                var value = Value(stat.E, acc);
                if (Acts(value)) acc.Add(stat with { E = value });
            }
        }
        else if (s is BoundIf branch) If(branch, acc);
        else if (s is BoundWhile loop)
        {
            var test = new List<BoundStat>();
            var cond = Condition(loop.Cond, null, test);
            var body = Block(loop.Body);
            var step = loop.Step != null ? Block(loop.Step) : null;
            if (test.Count == 0)
            {
                acc.Add(loop with { Cond = cond!, Body = body, Step = step });
                return;
            }
            // The statements of the condition run before every test: `while (true) { statements; if (!cond) break; body }`
            if (cond != null) test.Add(LeaveUnless(cond, null, loop.Origin));
            foreach (var b in body.Stats) test.Add(b);
            acc.Add(loop with { Cond = new BoundLiteral(ConstValue.OfBool(true), TypeSym.BoolType, loop.Cond.Origin), Body = new BoundBlock(test), Step = step });
        }
        else if (s is BoundDoWhile repeat)
        {
            // The test runs after the body, also when the body continues: it is the step of a loop that it leaves
            var body = Block(repeat.Body);
            var after = new List<BoundStat>();
            var cond = Condition(repeat.Cond, null, after);
            if (cond != null) after.Add(LeaveUnless(cond, null, repeat.Cond.Origin));
            acc.Add(new BoundWhile(new BoundLiteral(ConstValue.OfBool(true), TypeSym.BoolType, repeat.Cond.Origin), body, new BoundBlock(after), repeat.Origin));
        }
        else if (s is BoundCount count)
        {
            // The start is evaluated once: its statements run before the loop. The limit is a literal or a local
            var start = Pure(count.Start, acc);
            acc.Add(count with { Start = start, Body = Block(count.Body) });
        }
        else if (s is BoundScope scope) acc.Add(scope with { Body = Block(scope.Body) });
        else if (s is BoundLabeled labeled) acc.Add(labeled with { Body = Block(labeled.Body) });
        else if (s is BoundForeach each)
        {
            // The collection is evaluated once: its statements run before the loop
            var collection = Pure(each.Collection, acc);
            acc.Add(each with { Collection = collection, Body = Block(each.Body) });
        }
        else if (s is BoundReturn ret)
        {
            acc.Add(ret.Value == null ? ret : ret with { Value = Value(ret.Value, acc) });
        }
        else if (s is BoundMultiAssign multi) MultiAssign(multi, acc);
        else acc.Add(s);
    }

    // ---- Conditions ----

    // `if (cond) then else otherwise`. A condition that is one test stays the condition of the if. One that jumps leaves a labeled statement:
    // `{ L: unless cond leave L; then }`, and with an else `{ E: { L: unless cond leave L; then; leave E } otherwise }`
    private void If(BoundIf branch, List<BoundStat> acc)
    {
        if (!Jumps(branch.Cond))
        {
            var cond = Pure(branch.Cond, acc);
            acc.Add(branch with { Cond = cond, Then = Block(branch.Then), Else = branch.Else != null ? Block(branch.Else) : null });
            return;
        }
        var otherwise = new IlLabel();
        var inner = new List<BoundStat>();
        var last = Condition(branch.Cond, otherwise, inner);
        if (last != null) inner.Add(LeaveUnless(last, otherwise, branch.Cond.Origin));
        var then = Block(branch.Then);
        inner.Add(new BoundScope(then, branch.Origin));
        if (branch.Else == null)
        {
            acc.Add(new BoundLabeled(otherwise, new BoundBlock(inner), branch.Origin));
            return;
        }
        var end = new IlLabel();
        if (!Ends(then)) inner.Add(new BoundLeave(end, branch.Origin));
        var outer = new List<BoundStat>();
        outer.Add(new BoundLabeled(otherwise, new BoundBlock(inner), branch.Origin));
        outer.Add(new BoundScope(Block(branch.Else), branch.Origin));
        acc.Add(new BoundLabeled(end, new BoundBlock(outer), branch.Origin));
    }

    // Whether control never reaches the end of the block from its last statement
    private static bool Ends(BoundBlock block)
    {
        if (block.Stats.Count == 0) return false;
        var last = block.Stats[block.Stats.Count - 1];
        return last is BoundReturn || last is BoundBreak || last is BoundContinue || last is BoundLeave;
    }

    // Whether a condition is tested by jumps: a `&&` or a `||` (under any `!`) whose right operand has an operation, or whose left operand is such a condition
    private static bool Jumps(BoundExpr cond)
    {
        if (cond is BoundUnary not && not.Op == BoundUnaryOp.BoolNot) return Jumps(not.E);
        if (!(cond is BoundBinary bin) || bin.Op != BoundBinaryOp.BoolAnd && bin.Op != BoundBinaryOp.BoolOr) return false;
        return Acts(bin.R) || Jumps(bin.L);
    }

    // The statements that test cond and leave `target` when it is false (target null: the loop the condition is of, by a break), up to its last test:
    // returns the expression of the last test, which the caller tests (null when the statements have tested everything)
    private BoundExpr? Condition(BoundExpr cond, IlLabel? target, List<BoundStat> acc)
    {
        if (!Jumps(cond)) return Pure(cond, acc);
        Jump(cond, false, target, acc);
        return null;
    }

    // The statements that leave `target` when cond is `when`, and go on otherwise
    private void Jump(BoundExpr cond, bool when, IlLabel? target, List<BoundStat> acc)
    {
        if (cond is BoundUnary not && not.Op == BoundUnaryOp.BoolNot && Jumps(not.E))
        {
            Jump(not.E, !when, target, acc);
            return;
        }
        if (cond is BoundBinary bin && Jumps(bin))
        {
            // `l && r` is false, and `l || r` is true, as soon as one operand is: each operand leaves
            if ((bin.Op == BoundBinaryOp.BoolAnd) != when)
            {
                Jump(bin.L, when, target, acc);
                Jump(bin.R, when, target, acc);
                return;
            }
            // Otherwise the left operand decides the other way: it skips the right one
            var skip = new IlLabel();
            var inner = new List<BoundStat>();
            Jump(bin.L, !when, skip, inner);
            Jump(bin.R, when, target, inner);
            acc.Add(new BoundLabeled(skip, new BoundBlock(inner), cond.Origin));
            return;
        }
        var test = Pure(cond, acc);
        acc.Add(when ? LeaveIf(test, target, cond.Origin) : LeaveUnless(test, target, cond.Origin));
    }

    private static BoundStat LeaveUnless(BoundExpr cond, IlLabel? target, IlPos? origin)
    {
        return LeaveIf(new BoundUnary(BoundUnaryOp.BoolNot, cond, TypeSym.BoolType, cond.Origin), target, origin);
    }

    private static BoundStat LeaveIf(BoundExpr cond, IlLabel? target, IlPos? origin)
    {
        var leave = new List<BoundStat>();
        if (target == null) leave.Add(new BoundBreak(origin));
        else leave.Add(new BoundLeave(target, origin));
        return new BoundIf(cond, new BoundBlock(leave), null, origin);
    }

    // A deconstruction: the operands of every target, in order (each one evaluated now, into a temporary unless it is stable); then the right side;
    // then one assignment for each target, in order
    private void MultiAssign(BoundMultiAssign multi, List<BoundStat> acc)
    {
        var places = new List<BoundExpr>();
        foreach (var target in multi.Targets)
        {
            if (target is BoundDiscard)
            {
                places.Add(target);
                continue;
            }
            var place = Twice(target, acc);
            // An element of an array that is a target, or that a target is inside, is found here, before the right side:
            // a null array and an index out of range fault before the right side is evaluated (C# takes the place of the element first)
            var element = place is BoundElement whole && whole.Recv.Type.Kind == TypeKind.Array ? whole : InnerElement(place, false);
            if (element != null) acc.Add(new BoundExprStat(new BoundAssign(new BoundDiscard(element.Type, element.Origin), element, element.Type, element.Origin), element.Origin));
            places.Add(place);
        }
        foreach (var b in multi.Before.Stats) Stat(b, acc);
        for (int i = 0; i < places.Count; i++)
        {
            if (places[i] is BoundDiscard) continue;
            var value = Stored(places[i], Value(multi.Values[i], acc), acc);
            acc.Add(new BoundExprStat(new BoundAssign(places[i], value, places[i].Type, multi.Origin), multi.Origin));
        }
    }

    // ---- Assignments ----

    // A place is where an assignment writes and what a method of a struct is called on: a local, a static field, a field of an object, a property,
    // an element of a collection, and a field or a property of a struct that is in a variable.
    // Its operands are the values that find it: the receiver of a field or of a property of an object, the receiver and the index of an element.
    // inside says the place is one a struct is in (the place asked for is a field of it): the object such a struct is in is checked here
    private void PlaceOperands(BoundExpr place, bool inside, List<BoundExpr> r)
    {
        if (place is BoundField field)
        {
            if (field.Recv.Type.IsValueType)
            {
                if (_places.IsVariable(field.Recv)) PlaceOperands(field.Recv, true, r);
                else r.Add(field.Recv);
            }
            else r.Add(inside && MayNeedCheck(field.Recv) ? new BoundNonNull(field.Recv, field.Recv.Type, field.Recv.Origin) : field.Recv);
        }
        else if (place is BoundProperty property)
        {
            if (property.Recv == null) return;
            if (property.Recv.Type.IsValueType && _places.IsVariable(property.Recv)) PlaceOperands(property.Recv, true, r);
            else r.Add(property.Recv);
        }
        else if (place is BoundElement element)
        {
            r.Add(element.Recv);
            r.Add(element.Index);
        }
    }

    // The place with its operands ordered (ops has them in the order PlaceOperands gave them, and the ones used are taken from its front).
    // The receiver of a field or of a property of an object is checked here; an element finds a null receiver and a bad index itself, when it is read or written
    private BoundExpr PlaceOf(BoundExpr place, List<BoundExpr> ops)
    {
        if (place is BoundField field)
        {
            if (!field.Recv.Type.IsValueType) return field with { Recv = Checked(Take(ops)) };
            return field with { Recv = _places.IsVariable(field.Recv) ? PlaceOf(field.Recv, ops) : Take(ops) };
        }
        if (place is BoundProperty property)
        {
            if (property.Recv == null) return property;
            if (!property.Recv.Type.IsValueType) return property with { Recv = Checked(Take(ops)) };
            return property with { Recv = _places.IsVariable(property.Recv) ? PlaceOf(property.Recv, ops) : Take(ops) };
        }
        if (place is BoundElement element)
        {
            var recv = Take(ops);
            var index = Take(ops);
            return element with { Recv = recv, Index = index };
        }
        return place;
    }

    private static BoundExpr Take(List<BoundExpr> ops)
    {
        var first = ops[0];
        ops.RemoveAt(0);
        return first;
    }

    // The element of an array that a place is inside (`a[i]` of `a[i].X`), or null: for the place asked for itself (inside false) it is not one
    private BoundElement? InnerElement(BoundExpr place, bool inside)
    {
        if (place is BoundElement element) return inside ? element : null;
        if (place is BoundField field && field.Recv.Type.IsValueType && _places.IsVariable(field.Recv)) return InnerElement(field.Recv, true);
        if (place is BoundProperty property && property.Recv != null && property.Recv.Type.IsValueType && _places.IsVariable(property.Recv)) return InnerElement(property.Recv, true);
        return null;
    }

    // The operands of a place, then what comes after it (the value of an assignment, the arguments of a call on it), in that order:
    // gives the ordered place in ordered and returns what comes after, ordered.
    // inside says the place is the receiver of a call (a struct in a variable)
    private List<BoundExpr> PlaceThen(BoundExpr place, bool inside, List<BoundExpr> after, List<BoundStat> acc, out BoundExpr ordered)
    {
        var parts = new List<BoundExpr>();
        PlaceOperands(place, inside, parts);
        int n = parts.Count;
        if (InnerElement(place, inside) == null)
        {
            foreach (var a in after) parts.Add(a);
            var ops = Operands(parts, acc, n, false);
            var rest = new List<BoundExpr>();
            for (int i = n; i < ops.Count; i++) rest.Add(ops[i]);
            ordered = PlaceOf(place, ops);
            return rest;
        }
        // The place is inside an element of an array: the element is found before what comes after acts
        var found = Operands(parts, acc, n, false);
        var scratch = new List<BoundStat>();
        var then = Operands(after, scratch);
        bool acts = scratch.Count > 0;
        if (acts)
        {
            for (int i = 0; i < found.Count; i++)
            {
                if (!IsStable(found[i])) found[i] = Pin(found[i], acc);
            }
        }
        ordered = PlaceOf(place, found);
        if (acts)
        {
            var element = InnerElement(ordered, inside)!;
            acc.Add(new BoundExprStat(new BoundAssign(new BoundDiscard(element.Type, element.Origin), element, element.Type, element.Origin), element.Origin));
        }
        foreach (var st in scratch) acc.Add(st);
        return then;
    }

    // `target = value`: the operands of the target, then the value, then the write (with the check of the receiver of a field or of a property).
    // The write to an element faults after the value too (a null collection, an index out of range): it is the write itself that finds them.
    // The write is the operation of the statement, so the value does nothing; a local takes the value of an operation as it is made
    private BoundAssign Assign(BoundAssign assign, List<BoundStat> acc)
    {
        if (TakesOperation(assign.Target)) return assign with { Value = Value(assign.Value, acc) };
        var values = new List<BoundExpr>();
        values.Add(assign.Value);
        var ordered = PlaceThen(assign.Target, false, values, acc, out BoundExpr place);
        return assign with { Target = place, Value = ordered[0] };
    }

    // A place that takes the value of an operation as it is made: a local, a part of a struct that is in one, and a discard. A write to one does nothing but the write
    private static bool TakesOperation(BoundExpr target)
    {
        if (target is BoundLocal || target is BoundDiscard) return true;
        return target is BoundField field && field.Recv.Type.IsValueType && TakesOperation(field.Recv);
    }

    // The value written to a place: a write that is itself an operation (to a field of an object, an element, a static field, a property) takes a value that does nothing
    private BoundExpr Stored(BoundExpr target, BoundExpr value, List<BoundStat> acc)
    {
        return !TakesOperation(target) && Acts(value) ? Pin(value, acc) : value;
    }

    // `target = value` whose value is used: the assignment becomes a statement, and its value is the value assigned (not a second read of the target).
    // The value goes to a temporary unless it is stable. A null goes to one too: where the value is used it is a null of the type of the target, and a null literal has no type in the IL
    private BoundExpr AssignValue(BoundAssign assign, List<BoundStat> acc)
    {
        var ordered = Assign(assign, acc);
        var value = ordered.Value;
        if (!IsStable(value) || value is BoundLiteral lit && lit.Value.Kind == ConstKind.Null) value = Pin(value, acc);
        acc.Add(new BoundExprStat(ordered with { Value = value }, assign.Origin));
        return value;
    }

    // `target op= value`: the operands of the target once, then the read of the target (which finds a null receiver, a bad index), then the value, then the write.
    // The target is evaluated twice, so its operands are made stable first
    // With pinRead the value read from the target is stable in the result (a temporary): what the value of `x++` is. read is that value
    private BoundAssign Compound(BoundCompoundAssign compound, List<BoundStat> acc, bool pinRead, out BoundExpr read)
    {
        var target = Twice(compound.Target, acc);
        var parts = new List<BoundExpr>();
        parts.Add(target);
        parts.Add(compound.Value);
        var ops = Operands(parts, acc);
        if (pinRead && !IsStable(ops[0])) ops[0] = Pin(ops[0], acc);
        read = ops[0];
        BoundExpr written;
        // An operator the program declares is a call of its method; on a `T?` the operator of T is lifted
        if (compound.Operator != null) written = new BoundCall(null, compound.Operator, ops, null, null, compound.Type, compound.Origin);
        else if (compound.Type.Kind == TypeKind.Nullable) written = new BoundLifted(compound.Op, ops[0], ops[1], compound.Type, compound.Origin);
        else written = new BoundBinary(compound.Op, ops[0], ops[1], compound.Type, compound.Origin);
        return new BoundAssign(target, Stored(target, written, acc), compound.Type, compound.Origin);
    }

    // A place that is evaluated twice (read, then written): its operands are evaluated once, into temporaries unless they are stable
    private BoundExpr Twice(BoundExpr place, List<BoundStat> acc)
    {
        var places = new List<BoundExpr>();
        PlaceOperands(place, false, places);
        var found = Operands(places, acc, places.Count, false);
        for (int i = 0; i < found.Count; i++)
        {
            if (!IsStable(found[i])) found[i] = Pin(found[i], acc);
        }
        return PlaceOf(place, found);
    }

    // `target op= value`, `++` and `--` whose value is used: the assignment becomes a statement. Its value is the value written, or the value read (`x++`)
    private BoundExpr CompoundValue(BoundCompoundAssign compound, List<BoundStat> acc)
    {
        if (compound.Op == BoundBinaryOp.Coalesce && compound.Operator == null) return CoalesceAssign(compound, acc, true)!;
        var opened = Compound(compound, acc, compound.ValueIsOld, out BoundExpr read);
        if (compound.ValueIsOld)
        {
            acc.Add(new BoundExprStat(opened, compound.Origin));
            return read;
        }
        var written = opened.Value;
        if (!IsStable(written)) written = Pin(written, acc);
        acc.Add(new BoundExprStat(opened with { Value = written }, compound.Origin));
        return written;
    }

    // `target ??= value`: the operands of the target once, then the read of the target; when it is null (a `T?`: has no value) the value is evaluated and written.
    // With used the result is what the target has afterwards (a temporary); otherwise null
    private BoundExpr? CoalesceAssign(BoundCompoundAssign compound, List<BoundStat> acc, bool used)
    {
        var target = Twice(compound.Target, acc);
        // The test reads the target: a read that is an operation goes to a temporary
        BoundExpr held = used || Acts(target) ? Pin(target, acc) : target;
        var origin = compound.Origin;
        BoundExpr none;
        if (compound.Type.Kind == TypeKind.Nullable) none = new BoundUnary(BoundUnaryOp.BoolNot, new BoundUnary(BoundUnaryOp.HasValue, held, TypeSym.BoolType, origin), TypeSym.BoolType, origin);
        else none = new BoundBinary(compound.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, held, new BoundLiteral(new ConstValue(ConstKind.Null), compound.Type, origin), TypeSym.BoolType, origin);
        var inner = new List<BoundStat>();
        var value = Value(compound.Value, inner);
        if (used)
        {
            inner.Add(new BoundExprStat(new BoundAssign(held, value, compound.Type, origin), origin));
            value = held;
        }
        inner.Add(new BoundExprStat(new BoundAssign(target, Stored(target, value, inner), compound.Type, origin), origin));
        acc.Add(new BoundIf(none, new BoundBlock(inner), null, origin));
        return used ? held : null;
    }

    // `src with { M = v, ... }`: the source, its copy (which finds a null source), then each value and its write to the copy, in order.
    // The copy is taken before the first value is evaluated: a value that changes the source does not change the copy.
    // So a value never goes to a temporary before the node. When no value has an operation, the node stays whole;
    // otherwise the copy goes to a temporary and each member is an assignment to it
    private BoundExpr With(BoundWith copied, List<BoundStat> acc)
    {
        var src = Receiver(copied.Src, acc);
        bool whole = true;
        foreach (var v in copied.Values)
        {
            if (Acts(v)) whole = false;
        }
        if (whole)
        {
            var values = new List<BoundExpr>();
            foreach (var v in copied.Values) values.Add(Value(v, acc));
            return copied with { Src = src, Values = values };
        }
        var copy = Pin(copied with { Src = src, Members = new List<Symbol>(), Values = new List<BoundExpr>() }, acc);
        for (int i = 0; i < copied.Members.Count; i++)
        {
            var value = copied.Values[i];
            var write = new BoundAssign(new BoundField(copy, copied.Members[i], value.Type, value.Origin), value, value.Type, value.Origin);
            acc.Add(new BoundExprStat(Assign(write, acc), value.Origin));
        }
        return copy;
    }

    // A call that also writes places: the operands of the call, then one statement that calls and writes the value of the call to a temporary and the other values to the places.
    // The value is the temporary (null for a call that gives none). What a discard drops goes to a temporary nothing reads
    private BoundExpr? OutCall(BoundOutCall call, List<BoundStat> acc)
    {
        var ordered = Value(call.Call, acc);
        var places = new List<BoundExpr>();
        foreach (var place in call.Outs) places.Add((place is BoundDiscard) ? Declare(place.Type, place.Origin, acc) : place);
        var written = call with { Call = ordered, Outs = places };
        if (call.Type.Kind == TypeKind.Void)
        {
            acc.Add(new BoundExprStat(written, call.Origin));
            return null;
        }
        var result = Declare(call.Type, call.Origin, acc);
        acc.Add(new BoundExprStat(new BoundAssign(result, written, call.Type, call.Origin), call.Origin));
        return result;
    }

    // A temporary with no value yet
    private BoundExpr Declare(TypeSym type, IlPos? origin, List<BoundStat> acc)
    {
        var temp = new LocalSym("__tcs_t" + _temps, type);
        _temps++;
        acc.Add(new BoundLocalDecl(temp, null, type, origin));
        return new BoundLocal(temp, type, origin);
    }

    // ---- Expressions ----

    // The expression that gives the value of e after the statements added to acc have run
    private BoundExpr Value(BoundExpr e, List<BoundStat> acc)
    {
        // The nodes a body is mostly made of come first. A node with no operand has nothing to order
        if (e is BoundLocal || e is BoundLiteral || e is BoundThis) return e;
        if (e is BoundField field) return field with { Recv = Receiver(field.Recv, acc) };
        // The get accessor is a call with no arguments: it finds a null receiver right after the receiver.
        // On a variable of a struct it is called on the variable
        if (e is BoundProperty property)
        {
            if (property.Recv == null) return property;
            if (property.Recv.Type.IsValueType && _places.IsVariable(property.Recv))
            {
                PlaceThen(property.Recv, true, new List<BoundExpr>(), acc, out BoundExpr on);
                return property with { Recv = on };
            }
            return property with { Recv = Receiver(property.Recv, acc) };
        }
        if (e is BoundCall call)
        {
            // A method called on a variable of a struct is called on the variable: the operands of the place, then the arguments
            if (call.Recv != null && call.Recv.Type.IsValueType && _places.IsVariable(call.Recv))
            {
                var given = PlaceThen(call.Recv, true, call.Args, acc, out BoundExpr on);
                return call with { Recv = on, Args = given };
            }
            var parts = new List<BoundExpr>();
            if (call.Recv != null) parts.Add(call.Recv);
            foreach (var a in call.Args) parts.Add(a);
            var ops = Operands(parts, acc, 0, call.Recv != null);
            if (call.Recv == null) return call with { Args = ops };
            var recv = ops[0];
            ops.RemoveAt(0);
            return call with { Recv = Checked(recv), Args = ops };
        }
        if (e is BoundBinary bin)
        {
            if (Lazy(bin.Op)) return ShortCircuit(bin, acc);
            var parts = new List<BoundExpr>();
            parts.Add(bin.L);
            parts.Add(bin.R);
            var ops = Operands(parts, acc);
            return bin with { L = ops[0], R = ops[1] };
        }
        if (e is BoundCopy own) return own with { E = Value(own.E, acc) };
        if (e is BoundFormat format) return format with { E = Pure(format.E, acc) };
        if (e is BoundPad pad) return pad with { E = Pure(pad.E, acc) };
        if (e is BoundLiftedUnary lone) return lone with { E = Pure(lone.E, acc) };
        if (e is BoundLifted lifted)
        {
            var parts = new List<BoundExpr>();
            parts.Add(lifted.L);
            parts.Add(lifted.R);
            var ops = Operands(parts, acc);
            return lifted with { L = ops[0], R = ops[1] };
        }
        if (e is BoundTuple tuple) return tuple with { Items = Operands(tuple.Items, acc) };
        if (e is BoundUnary unary) return unary with { E = Pure(unary.E, acc) };
        if (e is BoundConversion conv) return conv with { E = Pure(conv.E, acc) };
        if (e is BoundTypeTest test) return test with { E = Pure(test.E, acc) };
        if (e is BoundNonNull check) return check with { E = Pure(check.E, acc) };
        if (e is BoundSequence seq)
        {
            foreach (var s in seq.Before) Stat(s, acc);
            return Value(seq.Value, acc);
        }
        if (e is BoundConditional choice) return Conditional(choice, acc);
        if (e is BoundAssign assign) return AssignValue(assign, acc);
        if (e is BoundCompoundAssign compound) return CompoundValue(compound, acc);
        if (e is BoundWith copied) return With(copied, acc);
        if (e is BoundOutCall outs) return OutCall(outs, acc)!;
        // The body of a function value is a body of its own: its statements stay in it
        if (e is BoundLambda function) return function with { Body = Block(function.Body) };
        if (e is BoundInvoke invoke)
        {
            var parts = new List<BoundExpr>();
            parts.Add(invoke.Callee);
            foreach (var a in invoke.Args) parts.Add(a);
            var ops = Operands(parts, acc);
            var callee = ops[0];
            ops.RemoveAt(0);
            return invoke with { Callee = Checked(callee), Args = ops };
        }
        if (e is BoundElement element)
        {
            var parts = new List<BoundExpr>();
            parts.Add(element.Recv);
            parts.Add(element.Index);
            var ops = Operands(parts, acc);
            return element with { Recv = ops[0], Index = ops[1] };
        }
        if (e is BoundBuiltinMember member) return member with { Recv = Pure(member.Recv, acc) };
        if (e is BoundBuiltinCall builtin)
        {
            var parts = new List<BoundExpr>();
            if (builtin.Recv != null) parts.Add(builtin.Recv);
            foreach (var a in builtin.Args) parts.Add(a);
            // A built-in method called on a variable of a value type takes the value the variable has after the arguments
            if (builtin.Recv != null && builtin.Recv.Type.IsValueType && _places.IsVariable(builtin.Recv))
            {
                var given = PlaceThen(builtin.Recv, true, builtin.Args, acc, out BoundExpr on);
                // The IL of these is not a call but an expression over the value of the variable: a read that can fault is an operation of its own
                if (Builtins.IsExpression(builtin.Method) && Acts(on)) on = Pin(on, acc);
                return builtin with { Recv = on, Args = given };
            }
            // A method of a Random is called on the object: it finds a null one after the arguments, as a method of the program does
            bool checkedRecv = builtin.Recv != null && builtin.Recv.Type.Kind == TypeKind.Random;
            var ops = Operands(parts, acc, parts.Count, false);
            if (builtin.Recv == null) return builtin with { Args = ops };
            var recv = ops[0];
            ops.RemoveAt(0);
            return builtin with { Recv = checkedRecv ? Checked(recv) : recv, Args = ops };
        }
        if (e is BoundNew made) return made with { Args = Operands(made.Args, acc) };
        if (e is BoundNewArray array) return array with { Length = Pure(array.Length, acc) };
        if (e is BoundItems items)
        {
            if (items.Type.Kind != TypeKind.HashSet) return items with { Items = Operands(items.Items, acc) };
            // A HashSet takes each element as Add does, one after another: the set goes to a temporary, and each element is a call of Add on it
            var set = Pin(new BoundNewCollection(items.Type, items.Origin), acc);
            var add = Builtins.Lookup(items.Type.Table!, items.Type, "Add", false)![0];
            foreach (var item in items.Items)
            {
                var given = new List<BoundExpr>();
                given.Add(Pure(item, acc));
                acc.Add(new BoundExprStat(new BoundBuiltinCall(set, add, given, null, TypeSym.BoolType, item.Origin), item.Origin));
            }
            return set;
        }
        if (e is BoundRecord record) return record with { Values = Operands(record.Values, acc) };
        if (e is BoundHostOperator computed) return computed with { Operands = Operands(computed.Operands, acc) };
        if (e is BoundEntries entries) return entries with { Pairs = Operands(entries.Pairs, acc) };
        if (e is BoundListCopy copy) return copy with { Source = Pure(copy.Source, acc) };
        return e;
    }

    // The operators that evaluate their right operand only when the left one does not decide the value
    private static bool Lazy(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.BoolAnd || op == BoundBinaryOp.BoolOr || op == BoundBinaryOp.Coalesce;
    }

    // `l && r`, `l || r` and `l ?? r`: r is evaluated only when l does not decide. When r has an operation, it goes under an if that writes the value to a temporary
    private BoundExpr ShortCircuit(BoundBinary bin, List<BoundStat> acc)
    {
        if (!Acts(bin.R)) return bin with { L = Pure(bin.L, acc), R = Value(bin.R, acc) };
        var left = Value(bin.L, acc);
        var inner = new List<BoundStat>();
        var right = Value(bin.R, inner);
        // `l ?? r` on a `T?`: the result is the T that l has (or l itself when the result is a `T?`), and else r
        if (bin.Op == BoundBinaryOp.Coalesce && left.Type.Kind == TypeKind.Nullable)
        {
            var held = IsStable(left) ? left : Pin(left, acc);
            var given = Declare(bin.Type, bin.Origin, acc);
            BoundExpr has = bin.Type.Kind == TypeKind.Nullable ? held : new BoundConversion(BoundConversionKind.FromNullable, held, bin.Type, bin.Origin);
            var take = new List<BoundStat>();
            take.Add(new BoundExprStat(new BoundAssign(given, has, bin.Type, bin.Origin), bin.Origin));
            inner.Add(new BoundExprStat(new BoundAssign(given, right, bin.Type, bin.Origin), bin.Origin));
            acc.Add(new BoundIf(new BoundUnary(BoundUnaryOp.HasValue, held, TypeSym.BoolType, bin.Origin), new BoundBlock(take), new BoundBlock(inner), bin.Origin));
            return given;
        }
        var result = Pin(left, acc);
        inner.Add(new BoundExprStat(new BoundAssign(result, right, bin.Type, bin.Origin), bin.Origin));
        BoundExpr test = result;
        if (bin.Op == BoundBinaryOp.BoolOr) test = new BoundUnary(BoundUnaryOp.BoolNot, result, bin.Type, bin.Origin);
        else if (bin.Op == BoundBinaryOp.Coalesce)
            test = new BoundBinary(bin.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, result, new BoundLiteral(new ConstValue(ConstKind.Null), bin.Type, bin.Origin), TypeSym.BoolType, bin.Origin);
        acc.Add(new BoundIf(test, new BoundBlock(inner), null, bin.Origin));
        return result;
    }

    // `c ? a : b`: only the chosen arm is evaluated. When an arm has an operation, the arms go under an if and the value to a temporary
    private BoundExpr Conditional(BoundConditional choice, List<BoundStat> acc)
    {
        if (!Acts(choice.WhenTrue) && !Acts(choice.WhenFalse))
            return choice with { Cond = Pure(choice.Cond, acc), WhenTrue = Value(choice.WhenTrue, acc), WhenFalse = Value(choice.WhenFalse, acc) };
        var result = Declare(choice.Type, choice.Origin, acc);
        var whenTrue = new List<BoundStat>();
        var whenFalse = new List<BoundStat>();
        whenTrue.Add(new BoundExprStat(new BoundAssign(result, choice.WhenTrue, choice.Type, choice.Origin), choice.Origin));
        whenFalse.Add(new BoundExprStat(new BoundAssign(result, choice.WhenFalse, choice.Type, choice.Origin), choice.Origin));
        If(new BoundIf(choice.Cond, new BoundBlock(whenTrue), new BoundBlock(whenFalse), choice.Origin), acc);
        return result;
    }

    // The operands of one node, in the order C# evaluates them: each one an expression that does nothing.
    // An operation goes to a temporary, after the operands to its left that it could change
    private List<BoundExpr> Operands(List<BoundExpr> parts, List<BoundStat> acc)
    {
        return Operands(parts, acc, 0, false);
    }

    // own is how many of the first operands may be a check that is the node's own (of the object a place is in, of a function a built-in method calls).
    // received says the first operand is the receiver of a call: a new object stays the receiver (it is made, then the call runs on it) when no operation comes after it
    private List<BoundExpr> Operands(List<BoundExpr> parts, List<BoundStat> acc, int own, bool received)
    {
        var ops = new List<BoundExpr>();
        // The statements of one operand. Most operands have none, and the next operand takes the list that is still empty
        var before = new List<BoundStat>();
        for (int i = 0; i < parts.Count; i++)
        {
            var value = Value(parts[i], before);
            // The statements of this operand run after the operands to its left are evaluated
            if (before.Count > 0)
            {
                for (int j = 0; j < i; j++)
                {
                    if (!IsStable(ops[j])) ops[j] = Pin(ops[j], acc);
                }
                foreach (var b in before) acc.Add(b);
                before = new List<BoundStat>();
            }
            ops.Add(value);
        }
        int last = -1;
        for (int i = 0; i < ops.Count; i++)
        {
            if (Acts(ops[i])) last = i;
        }
        if (last < 0) return ops;
        // A check of the node's own that no operation comes after stays an operand
        int pinned = last;
        if (last < own && ops[last] is BoundNonNull || last == 0 && received && IsNewObject(ops[0])) pinned = last - 1;
        for (int j = 0; j <= pinned; j++)
        {
            if (!IsStable(ops[j])) ops[j] = Pin(ops[j], acc);
        }
        return ops;
    }

    // The receiver of a read (of a field, of a property, of the source of a `with`): an expression that does nothing, checked for null.
    // A check it has already stays its check, and a new object stays the receiver: it is made, then read, with nothing in between
    private BoundExpr Receiver(BoundExpr recv, List<BoundStat> acc)
    {
        if (recv is BoundNonNull check) return check with { E = Pure(check.E, acc) };
        var value = Value(recv, acc);
        if (IsNewObject(value)) return value;
        return Checked(Acts(value) ? Pin(value, acc) : value);
    }

    private static bool IsNewObject(BoundExpr e)
    {
        return e is BoundNew && !e.Type.IsValueType;
    }

    // The value of e as an operand: an expression that does nothing (an operation goes to a temporary)
    private BoundExpr Pure(BoundExpr e, List<BoundStat> acc)
    {
        var value = Value(e, acc);
        return Acts(value) ? Pin(value, acc) : value;
    }

    private BoundExpr Pin(BoundExpr e, List<BoundStat> acc)
    {
        var temp = new LocalSym("__tcs_t" + _temps, e.Type);
        temp.IsTemp = true;
        _temps++;
        acc.Add(new BoundLocalDecl(temp, e, e.Type, e.Origin));
        return new BoundLocal(temp, e.Type, e.Origin);
    }

    // ---- The properties of an ordered expression ----

    // An ordered receiver that may be null: not `this`, not a checked one, not a new object, not a function value made in place
    private static bool NeedsCheck(BoundExpr recv)
    {
        return !recv.Type.IsValueType && !(recv is BoundThis || recv is BoundNonNull || recv is BoundNew || recv is BoundLambda || recv is BoundMethodGroup);
    }

    // A receiver, before it is ordered, that may get a check: a new object is never null, but the one that went to a temporary is checked as any local is
    private static bool MayNeedCheck(BoundExpr recv)
    {
        return !recv.Type.IsValueType && !(recv is BoundThis);
    }

    private static BoundExpr Checked(BoundExpr recv)
    {
        return NeedsCheck(recv) ? new BoundNonNull(recv, recv.Type, recv.Origin) : recv;
    }

    // An operation that can fault
    private static bool Faults(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.IntDiv || op == BoundBinaryOp.IntRem || op == BoundBinaryOp.IntAddChecked || op == BoundBinaryOp.IntSubChecked || op == BoundBinaryOp.IntMulChecked;
    }

    // An operation that reads the members of the objects it is given: what it gives changes when something writes them
    private static bool ReadsMembers(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.RecordEq || op == BoundBinaryOp.RecordNe;
    }

    // A conversion that can fault: a cast to a narrower type of object, the number in an object that holds another type, a float with no int, an int with no char, a `T?` with no value
    private static bool Faults(BoundConversionKind kind)
    {
        return kind == BoundConversionKind.Cast || kind == BoundConversionKind.Unbox || kind == BoundConversionKind.FloatToInt || kind == BoundConversionKind.IntToChar || kind == BoundConversionKind.FromNullable;
    }

    /// <summary>e の値が、同じ node のほかの operand が何をしても変わらず、e 自身は何もしないか。</summary>
    public bool IsStable(BoundExpr e)
    {
        if (e is BoundLiteral) return true;
        if (e is BoundLocal local) return !_unstable.Contains(local.Local);
        if (e is BoundThis me) return !_thisUnstable || !me.Type.IsValueType;
        if (e is BoundDefault) return true;
        // A field of a struct is part of the value of the struct
        if (e is BoundField part0 && part0.Recv.Type.IsValueType) return IsStable(part0.Recv);
        if (e is BoundCopy own) return IsStable(own.E);
        // The text of a value in a format, and with spaces added, is made from the value alone
        if (e is BoundFormat format) return IsStable(format.E);
        if (e is BoundPad pad) return IsStable(pad.E);
        if (e is BoundTuple tuple)
        {
            foreach (var x in tuple.Items)
            {
                if (!IsStable(x)) return false;
            }
            return true;
        }
        // A function value made later is the same function over the same variables. Two evaluations make two objects, which only an operation
        // on the identity of a function value could tell apart, and the bound tree has none (no ==, no key of a Dictionary)
        if (e is BoundLambda || e is BoundMethodGroup) return true;
        // A pair of a Dictionary is a value that does not change
        if (e is BoundBuiltinMember part && part.Recv.Type.Kind == TypeKind.KeyValuePair) return IsStable(part.Recv);
        if (e is BoundUnary unary) return unary.Op != BoundUnaryOp.IntNegChecked && IsStable(unary.E);
        if (e is BoundConversion conv) return !Faults(conv.Kind) && IsStable(conv.E);
        if (e is BoundTypeTest test) return IsStable(test.E);
        if (e is BoundBinary bin) return !Faults(bin.Op) && !ReadsMembers(bin.Op) && IsStable(bin.L) && IsStable(bin.R);
        if (e is BoundLifted lifted) return !Faults(lifted.Op) && IsStable(lifted.L) && IsStable(lifted.R);
        if (e is BoundLiftedUnary lone) return IsStable(lone.E);
        if (e is BoundConditional choice) return IsStable(choice.Cond) && IsStable(choice.WhenTrue) && IsStable(choice.WhenFalse);
        return false;
    }

    /// <summary>e が何かをするか: program の code を走らせる、何かを書く、fault しうる。</summary>
    public static bool Acts(BoundExpr e)
    {
        // The nodes a body is mostly made of come first
        if (e is BoundLocal || e is BoundLiteral || e is BoundThis) return false;
        // A field read does nothing itself: what can fault is the check of its receiver, which every object but `this` gets
        // (this answers the same before the check is put, so that a field of an object is known to be an operation before it is ordered)
        if (e is BoundField field) return !field.Recv.Type.IsValueType && !(field.Recv is BoundThis) || Acts(field.Recv);
        if (e is BoundCall || e is BoundNonNull) return true;
        if (e is BoundBinary bin) return Faults(bin.Op) || Acts(bin.L) || Acts(bin.R);
        if (e is BoundDefault) return false;
        // Making a function value runs nothing: its body runs when it is called
        if (e is BoundLambda || e is BoundMethodGroup) return false;
        // A call of a function value runs it, and faults on a null one
        if (e is BoundInvoke) return true;
        // A static field read may run the initializers of its type
        if (e is BoundStaticField || e is BoundProperty || e is BoundAssign || e is BoundCompoundAssign) return true;
        // The Key and the Value of a pair read a value that is never null
        if (e is BoundBuiltinMember part && part.Recv.Type.Kind == TypeKind.KeyValuePair) return Acts(part.Recv);
        // An element faults on a null collection, an index out of range, a key that is not there. A built-in member faults on a null receiver
        if (e is BoundElement || e is BoundBuiltinMember || e is BoundOutCall) return true;
        // A built-in method is the runtime operation of its row (BuiltinTable): an Operation acts. A method with no row becomes other nodes, and acts as a call does
        if (e is BoundBuiltinCall builtin && (builtin.Method.Row == null || builtin.Method.Row.Effect == Effect.Operation)) return true;
        // What the pattern pass and this pass open: they have statements
        if (e is BoundSequence || e is BoundIs || e is BoundSwitchValue) return true;
        // A constructor runs, and each evaluation makes another object. An array faults on a negative length, and a copy on a null source
        if (e is BoundNew || e is BoundNewCollection || e is BoundNewArray || e is BoundWith || e is BoundItems || e is BoundEntries || e is BoundListCopy || e is BoundRecord) return true;
        if (e is BoundLifted lifted && Faults(lifted.Op)) return true;
        if (e is BoundUnary unary && unary.Op == BoundUnaryOp.IntNegChecked) return true;
        if (e is BoundConversion conv && Faults(conv.Kind)) return true;
        foreach (var x in BoundNodes.Operands(e))
        {
            if (Acts(x)) return true;
        }
        return false;
    }

    // ---- Check of the exit form ----

    /// <summary>order が開くはずの node が残っていないかを確かめる。残っている所の説明を返す (残っていなければ "")。operation が statement であることは IL の上で IlOrderCheck が確かめる。</summary>
    public static string Violation(BoundBlock block)
    {
        foreach (var s in block.Stats)
        {
            string v = "";
            if (s is BoundLocalDecl decl && decl.Init != null) v = Left(decl.Init);
            else if (s is BoundExprStat stat)
            {
                if (stat.E is BoundAssign assign) v = Left(assign.Target) != "" ? Left(assign.Target) : assign.Value is BoundOutCall call ? Left(call.Call) : Left(assign.Value);
                else if (stat.E is BoundOutCall dropped) v = Left(dropped.Call);
                else v = Left(stat.E);
            }
            else if (s is BoundReturn ret && ret.Value != null) v = Left(ret.Value);
            else if (s is BoundWhile loop)
            {
                v = Left(loop.Cond);
                if (v == "") v = Violation(loop.Body);
                if (v == "" && loop.Step != null) v = Violation(loop.Step);
            }
            else if (s is BoundDoWhile) v = "a loop that tests after its body is left";
            else if (s is BoundCount count) v = Left(count.Start) != "" ? Left(count.Start) : Violation(count.Body);
            else if (s is BoundScope scope) v = Violation(scope.Body);
            else if (s is BoundLabeled labeled) v = Violation(labeled.Body);
            else if (s is BoundSwitch) v = "a switch is left";
            else if (s is BoundMultiAssign) v = "a deconstruction is left";
            else if (s is BoundForeach each) v = Left(each.Collection) != "" ? Left(each.Collection) : Violation(each.Body);
            else if (s is BoundIf branch)
            {
                v = Left(branch.Cond);
                if (v == "") v = Violation(branch.Then);
                if (v == "" && branch.Else != null) v = Violation(branch.Else);
            }
            if (v != "") return v;
        }
        return "";
    }

    // An assignment and a call that writes places are statements, and a sequence, a decision over an input and a compound assignment are opened
    private static string Left(BoundExpr e)
    {
        if (e is BoundLocal || e is BoundLiteral || e is BoundThis) return "";
        if (e is BoundAssign) return "an assignment in the position of a value is left";
        if (e is BoundOutCall) return "a call that writes places is left in the position of a value";
        if (e is BoundSequence || e is BoundIs || e is BoundSwitchValue) return "a sequence or a decision over an input is left";
        if (e is BoundCompoundAssign) return "a compound assignment is left";
        if (e is BoundLambda function) return Violation(function.Body);
        foreach (var x in BoundNodes.Operands(e))
        {
            var inner = Left(x);
            if (inner != "") return inner;
        }
        return "";
    }
}
