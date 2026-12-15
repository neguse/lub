using System.Collections.Generic;

namespace Tcs;

// The order pass: the one place that decides in what order a body evaluates its operands and where it faults. It decides by two tables (OrderTables.cs):
// the effect table says what each node does by itself, and the step table says, for each construct, the sequence C# specifies (where its place is
// located and checked, read, its values evaluated, where it operates or writes). After this pass no node depends on the order of its operands: a statement
// runs at most one operation, and every operand is an expression that does nothing.
// An operation is the whole value of its statement: the initial value of a local, the value assigned to a local, the value returned, or an expression statement.
//
// The walk. Each construct gives its operands in the order of its steps. An operand that holds an operation is opened first: its operations become statements,
// each into a temporary, before the construct. An operand to the left of one that has statements, and every operand up to the last one that holds an operation,
// goes to a temporary before them unless it is stable (Stable). The check of the object a place or a receiver is in (BoundNonNull) is an operand of the
// construct when its step comes before the values, and goes to a temporary when something that acts comes after it; when its step comes right before
// the step that reads, writes or runs on the place, it stays on that step. The element of an array a struct is in is read and dropped where it is found,
// when something that acts comes after it; else the step that reads or writes the place finds a null array and an index out of range itself.
// A value of a built-in type (a string, an array, a collection) has no BoundNonNull: the operation that takes it finds the null, so the operation is what acts.
//
// Conditions. The right operand of `&&` and `||` and the arms of `?:` are evaluated only when they are needed: when one has an operation, the choice becomes
// statements. In the position of a condition (of an if) it is a jump: each operand is tested in turn and leaves a labeled statement,
// so the condition is never made a value. Anywhere else the value goes to a temporary that an if writes.
//
// Assignments. A compound assignment (`x op= v`, `++`, `--`, `??=`) is opened here into a read, the operation and a write: its place is read and written,
// so the operands that find it are evaluated once. An assignment in the position of a value becomes a statement before the expression that uses it,
// and its value a stable expression (the value written, or for `x++` the value read).
// A call that also writes places (out arguments) becomes a statement too: its operands are evaluated as those of the call, then the call runs, then its value and
// the values for the places are written. C# evaluates the operands of an out place with the other arguments, from left to right; a place is a local or a discard here, which has none.
// A sequence (BoundSequence, what a lowering pass makes of an expression that needs statements) is opened the same way: its statements, in order, then its value.
//
// Stable operands. An operand is stable when it does nothing and what runs after it before the node cannot change its value (Writes: the design's MayWrite).
// Whether that can change a local is decided by the facts of the local, which the binder writes when the bind of the body ends (LocalFacts): a local that is
// not written after its initialization (WrittenAfterInit) keeps its value, and one a function value writes (CapturedAndWritten) changes when code of the program runs.
// Any other local changes only where an operation writes it. A read of the heap (ReadsHeap) changes when code runs or something writes the heap.
//
// Function values. The body of a function value (BoundLambda) is a body of its own: it is ordered by the same rules, nested in the body that makes the value,
// and its temporaries are numbered on with those of the body around it. Making the value does nothing and its value does not change, so it is a stable operand.
//
// Structs. A value of a struct is in a variable or is a value (Places). A read of a variable is like a read of a local: it does nothing, and it is stable when
// nothing can write the variable meanwhile. A field of a struct is part of the struct: it is stable when the struct is.
// A method or an accessor called on a variable of a struct is called on the variable, not on its value: the operands of the place are evaluated, then the arguments,
// and the call reads and writes the variable as it is then (C# §12.6.6). Called on a value, the receiver is one more operand, evaluated first.
// `this` of a struct is not stable when a field of it is written, or a method that can change it is called on it, inside an expression (BoundBody.ThisWrittenInExpression).
public sealed class Order
{
    private readonly Places _places;
    // Whether `this` of a struct is written inside an expression: then a read of it, or of a field of it, is not stable
    private readonly bool _thisUnstable;

    public Order(Symbol? function, bool thisWritten)
    {
        _places = new Places(function);
        _thisUnstable = thisWritten;
    }

    private int _temps;
    // What anything may do: an operand stable across it is stable whatever comes after it
    private readonly Writes _everything = Writes.Everything();

    public BoundBlock Body(BoundBlock body)
    {
        _temps = 0;
        return Block(body);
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
            // A local takes the value of an operation as it is made
            acc.Add(decl.Init == null ? decl : decl with { Init = Value(decl.Init, acc) });
        }
        else if (s is BoundExprStat stat)
        {
            if (stat.E is BoundOutCall call) OutCall(call, acc);
            else if (stat.E is BoundAssign assign) acc.Add(stat with { E = Assign(assign, acc) });
            else if (stat.E is BoundCompoundAssign coalesce && IsCoalesce(coalesce)) CoalesceAssign(coalesce, acc, false);
            else if (stat.E is BoundCompoundAssign compound) acc.Add(stat with { E = Compound(compound, acc, false, out BoundExpr read) });
            else
            {
                // What is left of an expression whose operations are statements already does nothing
                var value = Value(stat.E, acc);
                if (EffectTable.Holds(value)) acc.Add(stat with { E = value });
            }
        }
        else if (s is BoundIf branch) If(branch, acc);
        else if (s is BoundLoop loop) acc.Add(loop with { Body = Block(loop.Body) });
        else if (s is BoundScope scope) acc.Add(scope with { Body = Block(scope.Body) });
        else if (s is BoundLabeled labeled) acc.Add(labeled with { Body = Block(labeled.Body) });
        else if (s is BoundReturn ret)
        {
            acc.Add(ret.Value == null ? ret : ret with { Value = Value(ret.Value, acc) });
        }
        else if (s is BoundDeconstruct multi) Deconstruct(multi, acc);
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
        var otherwise = new BoundLabel();
        var inner = new List<BoundStat>();
        var last = Condition(branch.Cond, otherwise, inner);
        if (last != null) inner.Add(LeaveUnless(last, otherwise, branch.Cond.Pos));
        var then = Block(branch.Then);
        inner.Add(new BoundScope(then, branch.Pos));
        if (branch.Else == null)
        {
            acc.Add(new BoundLabeled(otherwise, new BoundBlock(inner), branch.Pos));
            return;
        }
        var end = new BoundLabel();
        if (!Ends(then)) inner.Add(new BoundLeave(end, branch.Pos));
        var outer = new List<BoundStat>();
        outer.Add(new BoundLabeled(otherwise, new BoundBlock(inner), branch.Pos));
        outer.Add(new BoundScope(Block(branch.Else), branch.Pos));
        acc.Add(new BoundLabeled(end, new BoundBlock(outer), branch.Pos));
    }

    // Whether control never reaches the end of the block from its last statement
    private static bool Ends(BoundBlock block)
    {
        if (block.Stats.Count == 0) return false;
        var last = block.Stats[block.Stats.Count - 1];
        return last is BoundReturn || last is BoundLeave;
    }

    // Whether a condition is tested by jumps: a `&&` or a `||` (under any `!`) whose right operand has an operation, or whose left operand is such a condition
    private static bool Jumps(BoundExpr cond)
    {
        if (cond is BoundUnary not && not.Op == BoundUnaryOp.BoolNot) return Jumps(not.E);
        if (!(cond is BoundBinary bin) || !Lazy(bin.Op)) return false;
        return EffectTable.Holds(bin.R) || Jumps(bin.L);
    }

    // The statements that test cond and leave `target` when it is false, up to its last test:
    // returns the expression of the last test, which the caller tests (null when the statements have tested everything)
    private BoundExpr? Condition(BoundExpr cond, BoundLabel target, List<BoundStat> acc)
    {
        if (!Jumps(cond)) return Pure(cond, acc);
        Jump(cond, false, target, acc);
        return null;
    }

    // The statements that leave `target` when cond is `when`, and go on otherwise
    private void Jump(BoundExpr cond, bool when, BoundLabel target, List<BoundStat> acc)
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
            var skip = new BoundLabel();
            var inner = new List<BoundStat>();
            Jump(bin.L, !when, skip, inner);
            Jump(bin.R, when, target, inner);
            acc.Add(new BoundLabeled(skip, new BoundBlock(inner), cond.Pos));
            return;
        }
        var test = Pure(cond, acc);
        acc.Add(when ? LeaveIf(test, target, cond.Pos) : LeaveUnless(test, target, cond.Pos));
    }

    private static BoundStat LeaveUnless(BoundExpr cond, BoundLabel target, int origin)
    {
        return LeaveIf(new BoundUnary(BoundUnaryOp.BoolNot, cond, TypeSym.BoolType, cond.Pos), target, origin);
    }

    private static BoundStat LeaveIf(BoundExpr cond, BoundLabel target, int origin)
    {
        var leave = new List<BoundStat>();
        leave.Add(new BoundLeave(target, origin));
        return new BoundIf(cond, new BoundBlock(leave), null, origin);
    }

    // The operators that evaluate their right operand only when the left one does not decide the value
    private static bool Lazy(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.BoolAnd || op == BoundBinaryOp.BoolOr;
    }

    // `l && r` and `l || r`: r is evaluated only when l does not decide. When r has an operation, it goes under an if that writes the value to a temporary
    private BoundExpr ShortCircuit(BoundBinary bin, List<BoundStat> acc)
    {
        if (!EffectTable.Holds(bin.R)) return bin with { L = Pure(bin.L, acc), R = Value(bin.R, acc) };
        var left = Value(bin.L, acc);
        var inner = new List<BoundStat>();
        var right = Value(bin.R, inner);
        var result = Pin(left, acc);
        inner.Add(new BoundExprStat(new BoundAssign(result, right, bin.Type, bin.Pos), bin.Pos));
        BoundExpr test = result;
        if (bin.Op == BoundBinaryOp.BoolOr) test = new BoundUnary(BoundUnaryOp.BoolNot, result, bin.Type, bin.Pos);
        acc.Add(new BoundIf(test, new BoundBlock(inner), null, bin.Pos));
        return result;
    }

    // `c ? a : b`: only the chosen arm is evaluated. When an arm has an operation, the arms go under an if and the value to a temporary
    private BoundExpr Conditional(BoundConditional choice, List<BoundStat> acc)
    {
        if (!EffectTable.Holds(choice.WhenTrue) && !EffectTable.Holds(choice.WhenFalse))
            return choice with { Cond = Pure(choice.Cond, acc), WhenTrue = Value(choice.WhenTrue, acc), WhenFalse = Value(choice.WhenFalse, acc) };
        var result = Declare(choice.Type, choice.Pos, acc);
        var whenTrue = new List<BoundStat>();
        var whenFalse = new List<BoundStat>();
        whenTrue.Add(new BoundExprStat(new BoundAssign(result, choice.WhenTrue, choice.Type, choice.Pos), choice.Pos));
        whenFalse.Add(new BoundExprStat(new BoundAssign(result, choice.WhenFalse, choice.Type, choice.Pos), choice.Pos));
        If(new BoundIf(choice.Cond, new BoundBlock(whenTrue), new BoundBlock(whenFalse), choice.Pos), acc);
        return result;
    }

    // ---- Expressions ----

    // The expression that gives the value of e after the statements added to acc have run
    private BoundExpr Value(BoundExpr e, List<BoundStat> acc)
    {
        // The nodes a body is mostly made of come first. A node with no operand has nothing to order
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return e;
        if (e is BoundSequence seq)
        {
            foreach (var s in seq.Before) Stat(s, acc);
            return Value(seq.Value, acc);
        }
        if (e is BoundConditional choice) return Conditional(choice, acc);
        if (e is BoundBinary lazy && Lazy(lazy.Op)) return ShortCircuit(lazy, acc);
        if (e is BoundAssign assign) return AssignValue(assign, acc);
        if (e is BoundCompoundAssign coalesce && IsCoalesce(coalesce)) return CoalesceAssign(coalesce, acc, true)!;
        if (e is BoundCompoundAssign compound) return CompoundValue(compound, acc);
        if (e is BoundOutCall outs) return OutCall(outs, acc)!;
        // The body of a function value is a body of its own: its statements stay in it
        if (e is BoundLambda function) return function with { Body = Block(function.Body) };
        // The copy of the value an operation gives is of the value it gives: the operation stays its operand
        if (e is BoundCopy own) return own with { E = Value(own.E, acc) };
        // A check is the operation of its own node: what it checks does nothing
        if (e is BoundNonNull check) return check with { E = Pure(check.E, acc) };
        return Construct(e, acc);
    }

    // A construct by its steps: the operands it locates its place or its receiver by, its check, its values and the read of its variable, in the order
    // of the steps; then the node made of the ordered operands
    private BoundExpr Construct(BoundExpr e, List<BoundStat> acc)
    {
        if (e is FieldPlace field)
        {
            // A field of a struct value is part of it: the value is the operand
            if (field.Recv.Type.IsValueType) return field with { Recv = Pure(field.Recv, acc) };
            return field with { Recv = Receiver(field.Recv, StepTable.Of(e, _places), None, acc, Slot.Receiver, out List<BoundExpr> no) };
        }
        // The operations on an object or a variable read their steps; the other nodes evaluate their operands, then operate
        if (e is BoundCall || e is PropertyPlace || e is BoundInvoke || e is BoundBuiltinCall || e is BoundClone) return OnObject(e, StepTable.Of(e, _places), acc);
        if (e is BoundBinary bin)
        {
            var ops = Operands(Two(bin.L, bin.R), acc);
            return bin with { L = ops[0], R = ops[1] };
        }
        if (e is BoundLifted lifted)
        {
            var ops = Operands(Two(lifted.L, lifted.R), acc);
            return lifted with { L = ops[0], R = ops[1] };
        }
        if (e is ElementPlace element)
        {
            var ops = Operands(Two(element.Recv, element.Index), acc);
            return element with { Recv = ops[0], Index = ops[1] };
        }
        if (e is IndexerPlace indexed)
        {
            var ops = Operands(Two(indexed.Recv, indexed.Index), acc);
            return indexed with { Recv = ops[0], Index = ops[1] };
        }
        if (e is BoundTuple tuple) return tuple with { Items = Operands(tuple.Items, acc) };
        if (e is BoundNew made) return made with { Args = Operands(made.Args, acc) };
        if (e is BoundOp op) return op with { Args = Operands(op.Args, acc) };
        if (e is BoundHostOperator computed) return computed with { Operands = Operands(computed.Operands, acc) };
        // A node with one operand that it does nothing to but read: the operand does nothing
        if (e is BoundFormat format) return format with { E = Pure(format.E, acc) };
        if (e is BoundPad pad) return pad with { E = Pure(pad.E, acc) };
        if (e is BoundLiftedUnary lone) return lone with { E = Pure(lone.E, acc) };
        if (e is BoundUnary unary) return unary with { E = Pure(unary.E, acc) };
        if (e is BoundConversion conv) return conv with { E = Pure(conv.E, acc) };
        if (e is BoundTypeTest test) return test with { E = Pure(test.E, acc) };
        if (e is BoundBuiltinMember member) return member with { Recv = Pure(member.Recv, acc) };
        if (e is BoundNewArray array) return array with { Length = Pure(array.Length, acc) };
        if (e is BoundListCopy copy) return copy with { Source = Pure(copy.Source, acc) };
        if (e is BoundCount count) return count with { E = Pure(count.E, acc) };
        return e;
    }

    // An operation on an object or on a variable of a struct, by its steps
    private BoundExpr OnObject(BoundExpr e, Steps steps, List<BoundStat> acc)
    {
        if (e is PropertyPlace property)
        {
            if (property.Recv == null) return property;
            if (Variable(property.Recv, steps) is Place variable)
            {
                OnVariable(variable, steps, None, acc, out BoundExpr on);
                return property with { Recv = on };
            }
            return property with { Recv = Receiver(property.Recv, steps, None, acc, Slot.Receiver, out List<BoundExpr> no) };
        }
        if (e is BoundClone clone) return clone with { E = Receiver(clone.E, steps, None, acc, Slot.Receiver, out List<BoundExpr> no) };
        if (e is BoundCall call)
        {
            if (call.Recv == null) return call with { Args = Operands(call.Args, acc) };
            if (Variable(call.Recv, steps) is Place variable)
            {
                var given = OnVariable(variable, steps, call.Args, acc, out BoundExpr on);
                return call with { Recv = on, Args = given };
            }
            var recv = Receiver(call.Recv, steps, call.Args, acc, Slot.Receiver, out List<BoundExpr> args);
            return call with { Recv = recv, Args = args };
        }
        if (e is BoundInvoke invoke)
        {
            var callee = Receiver(invoke.Callee, steps, invoke.Args, acc, Slot.Receiver, out List<BoundExpr> args);
            return invoke with { Callee = callee, Args = args };
        }
        if (e is BoundBuiltinCall builtin)
        {
            if (builtin.Recv != null && Variable(builtin.Recv, steps) is Place variable)
            {
                var given = OnVariable(variable, steps, builtin.Args, acc, out BoundExpr on);
                return builtin with { Recv = on, Args = given };
            }
            if (builtin.Recv != null && steps.Locates)
            {
                // The receiver is an argument of the runtime operation: a new one is made into a temporary first
                var recv = Receiver(builtin.Recv, steps, builtin.Args, acc, Slot.Value, out List<BoundExpr> args);
                return builtin with { Recv = recv, Args = args };
            }
            // The operation finds a null receiver itself. A function it is given is checked where it is given: that check is the operation's own
            var parts = new List<BoundExpr>();
            if (builtin.Recv != null) parts.Add(builtin.Recv);
            foreach (var a in builtin.Args) parts.Add(a);
            var kinds = new List<Slot>();
            foreach (var p in parts) kinds.Add((p is BoundNonNull) ? Slot.Check : Slot.Value);
            var ops = Ordered(parts, kinds, acc, null, 0);
            if (builtin.Recv == null) return builtin with { Args = ops };
            var taken = Take(ops);
            return builtin with { Recv = taken, Args = ops };
        }
        return e;
    }

    private static readonly List<BoundExpr> None = new List<BoundExpr>();

    private static List<BoundExpr> Two(BoundExpr a, BoundExpr b)
    {
        var r = new List<BoundExpr>();
        r.Add(a);
        r.Add(b);
        return r;
    }

    // e as the variable an operation runs on, when its steps take one (a struct that is in a variable: it is located and checked before the values), and else null
    private Place? Variable(BoundExpr e, Steps steps)
    {
        if (!steps.Locates || !steps.ChecksBeforeValue) return null;
        return VariableOf(e);
    }

    // An operation on an object (a receiver): the receiver is located, then the values. The check of the receiver comes where the steps put it:
    // before the values (an operand of its own), or on the step that reads or runs on the object. Gives the ordered receiver, and the ordered values in values.
    // kind is what the receiver is to the operation when it is not checked already: the object it runs on (Receiver), or one more operand (Value)
    private BoundExpr Receiver(BoundExpr recv, Steps steps, List<BoundExpr> after, List<BoundStat> acc, Slot kind, out List<BoundExpr> values)
    {
        bool before = steps.ChecksBeforeValue && EffectTable.MayBeNull(recv);
        if (after.Count == 0 && !before)
        {
            // The receiver alone (a read): what Ordered gives for one operand, without its lists
            values = after;
            if (recv is BoundNonNull own) return own with { E = Pure(own.E, acc) };
            var value = Value(recv, acc);
            if (kind == Slot.Receiver && IsNewObject(value)) return value;
            return Checked(EffectTable.Holds(value) ? Pin(value, acc) : value);
        }
        var parts = new List<BoundExpr>();
        var kinds = new List<Slot>();
        // A check it has already is its own
        if (before) Add(new BoundNonNull(recv, recv.Type, recv.Pos), Slot.Check, parts, kinds);
        else Add(recv, (recv is BoundNonNull) ? Slot.Check : kind, parts, kinds);
        foreach (var a in after) Add(a, Slot.Value, parts, kinds);
        var ops = Ordered(parts, kinds, acc, null, 0);
        var ordered = Take(ops);
        values = ops;
        return before ? ordered : Checked(ordered);
    }

    // An operation on a variable of a struct: the operands that find the variable (with the check of what it is in), then the values; and for an operation that
    // is an expression over the value of the variable, the read of the variable after the values. Gives the ordered values, and in on the variable or its value
    private List<BoundExpr> OnVariable(Place variable, Steps steps, List<BoundExpr> after, List<BoundStat> acc, out BoundExpr on)
    {
        var values = Located(variable, steps, after, acc, out Place place);
        on = place;
        // The read of the variable is an operand of the expression: a read that can fault is an operation of its own
        if (steps.ReadsAfterValue && EffectTable.Holds(place)) on = Pin(place, acc);
        return values;
    }

    // ---- Places ----

    // A place is where an assignment writes and what a method of a struct is called on: a local, a static field, a field of an object, a property,
    // an element of a collection, and a field or a property of a struct that is in a variable.
    // Its operands are the values that find it: the receiver of a field or of a property of an object, the receiver and the index of an element.
    // inside says the check of the object the place is in is an operand of its own (its step comes before the values), not made by the step that reads, writes
    // or runs on the place. The object a variable of a struct is in is always checked where the variable is found: C# takes the place of the struct first
    private void PlaceOperands(BoundExpr place, bool inside, List<BoundExpr> r, List<Slot> kinds)
    {
        if (place is FieldPlace field)
        {
            if (field.Recv.Type.IsValueType)
            {
                if (_places.IsVariable(field.Recv)) PlaceOperands(field.Recv, true, r, kinds);
                else Add(field.Recv, Slot.Value, r, kinds);
            }
            else if (inside && !(field.Recv is ThisValue)) Add(new BoundNonNull(field.Recv, field.Recv.Type, field.Recv.Pos), Slot.Check, r, kinds);
            else Add(field.Recv, Slot.Value, r, kinds);
        }
        else if (place is PropertyPlace property)
        {
            if (property.Recv == null) return;
            if (property.Recv.Type.IsValueType && _places.IsVariable(property.Recv)) PlaceOperands(property.Recv, true, r, kinds);
            else Add(property.Recv, Slot.Value, r, kinds);
        }
        else if (place is ElementPlace element)
        {
            Add(element.Recv, Slot.Value, r, kinds);
            Add(element.Index, Slot.Value, r, kinds);
        }
        else if (place is IndexerPlace indexed)
        {
            Add(indexed.Recv, Slot.Value, r, kinds);
            Add(indexed.Index, Slot.Value, r, kinds);
        }
    }

    private static void Add(BoundExpr e, Slot kind, List<BoundExpr> r, List<Slot> kinds)
    {
        r.Add(e);
        kinds.Add(kind);
    }

    // The place with its operands ordered (ops has them in the order PlaceOperands gave them, and the ones used are taken from its front).
    // The receiver of a field or of a property of an object is checked here, unless it is checked already
    private Place PlaceOf(Place place, List<BoundExpr> ops)
    {
        if (place is FieldPlace field)
        {
            if (!field.Recv.Type.IsValueType) return field with { Recv = Checked(Take(ops)) };
            return field with { Recv = VariableOf(field.Recv) is Place inner ? PlaceOf(inner, ops) : Take(ops) };
        }
        if (place is PropertyPlace property)
        {
            if (property.Recv == null) return property;
            if (!property.Recv.Type.IsValueType) return property with { Recv = Checked(Take(ops)) };
            return property with { Recv = VariableOf(property.Recv) is Place inner ? PlaceOf(inner, ops) : Take(ops) };
        }
        if (place is ElementPlace element)
        {
            var recv = Take(ops);
            var index = Take(ops);
            return element with { Recv = recv, Index = index };
        }
        if (place is IndexerPlace indexed)
        {
            var recv = Take(ops);
            var index = Take(ops);
            return indexed with { Recv = recv, Index = index };
        }
        return place;
    }

    // e as a place when it is a variable (a struct a method or a field of it is in), and else null
    private Place? VariableOf(BoundExpr e)
    {
        if (!e.Type.IsValueType || !_places.IsVariable(e)) return null;
        return e is Place place ? place : null;
    }

    private static BoundExpr Take(List<BoundExpr> ops)
    {
        var first = ops[0];
        ops.RemoveAt(0);
        return first;
    }

    // The element of an array that a place is inside (`a[i]` of `a[i].X`), or null: for the place asked for itself (inside false) it is not one
    private ElementPlace? InnerElement(BoundExpr place, bool inside)
    {
        if (place is ElementPlace element) return inside ? element : null;
        if (place is FieldPlace field && field.Recv.Type.IsValueType && _places.IsVariable(field.Recv)) return InnerElement(field.Recv, true);
        if (place is PropertyPlace property && property.Recv != null && property.Recv.Type.IsValueType && _places.IsVariable(property.Recv)) return InnerElement(property.Recv, true);
        return null;
    }

    // The operands of a place, then what comes after it (the value of an assignment, the arguments of a call on it), in the order of the steps:
    // gives the ordered place in ordered and returns what comes after, ordered. When the steps check the place before the values, the element of an array
    // the place is inside is found there: it is read and dropped when something that acts comes after it
    private List<BoundExpr> Located(Place place, Steps steps, List<BoundExpr> after, List<BoundStat> acc, out Place ordered)
    {
        bool inside = steps.ChecksBeforeValue;
        var parts = new List<BoundExpr>();
        var kinds = new List<Slot>();
        PlaceOperands(place, inside, parts, kinds);
        int n = parts.Count;
        var element = InnerElement(place, inside);
        if (element != null) Add(element, Slot.Probe, parts, kinds);
        foreach (var a in after) Add(a, Slot.Value, parts, kinds);
        var ops = Ordered(parts, kinds, acc, place, n);
        var rest = new List<BoundExpr>();
        for (int i = element != null ? n + 1 : n; i < ops.Count; i++) rest.Add(ops[i]);
        ordered = PlaceOf(place, ops);
        return rest;
    }

    // A place that is read and then written: its operands are evaluated once, into temporaries unless they are stable across what runs between the read and the
    // write (between, the read and what comes after it). The check of the object it is in is made by the read
    private Place Twice(Place place, Writes between, List<BoundStat> acc)
    {
        var parts = new List<BoundExpr>();
        var kinds = new List<Slot>();
        PlaceOperands(place, false, parts, kinds);
        var found = Ordered(parts, kinds, acc, null, 0);
        for (int i = 0; i < found.Count; i++)
        {
            if (!Stable(found[i], between)) found[i] = Pin(found[i], acc);
        }
        return PlaceOf(place, found);
    }

    // What runs between the read of a place and its write: the read, and the expressions that come after it
    private static Writes Between(Place place, BoundExpr after)
    {
        var all = new List<BoundExpr>();
        all.Add(place);
        all.Add(after);
        return Writes.OfAll(all);
    }

    // ---- Assignments ----

    // `target = value`, by the steps of its target: the operands of the target, then the value, then the write (with the check of the receiver of a field or
    // of a property). The write to an element faults after the value too: it is the write itself that finds a null collection and an index out of range.
    // A write that is an operation takes a value that does nothing; a local takes the value of an operation as it is made
    private BoundAssign Assign(BoundAssign assign, List<BoundStat> acc)
    {
        if (EffectTable.OfWrite(assign.Target) != Effect.Operation) return assign with { Value = Value(assign.Value, acc) };
        var given = new List<BoundExpr>();
        given.Add(assign.Value);
        var values = Located(assign.Target, StepTable.Of(assign, _places), given, acc, out Place place);
        return assign with { Target = place, Value = values[0] };
    }

    // The value written to a place: a write that is itself an operation (to a field of an object, an element, a static field, a property) takes a value that does nothing
    private BoundExpr Stored(Place target, BoundExpr value, List<BoundStat> acc)
    {
        return EffectTable.OfWrite(target) == Effect.Operation && EffectTable.Holds(value) ? Pin(value, acc) : value;
    }

    // `target = value` whose value is used: the assignment becomes a statement, and its value is the value assigned (not a second read of the target).
    // The value goes to a temporary unless it is stable across the write. A null goes to one too: where the value is used it is a null of the type of the target,
    // and a null literal has no type in the IL. What comes after the assignment in the expression that uses the value is ordered as any later operand is
    private BoundExpr AssignValue(BoundAssign assign, List<BoundStat> acc)
    {
        var ordered = Assign(assign, acc);
        var value = ordered.Value;
        var write = new BoundExprStat(ordered, assign.Pos);
        if (!Stable(value, Written(write)) || value is BoundConst lit && lit.Value.Kind == ConstKind.Null)
        {
            value = Pin(value, acc);
            write = new BoundExprStat(ordered with { Value = value }, assign.Pos);
        }
        acc.Add(write);
        return value;
    }

    private static Writes Written(BoundStat s)
    {
        var one = new List<BoundStat>();
        one.Add(s);
        return Writes.Of(one);
    }

    private static bool IsCoalesce(BoundCompoundAssign compound)
    {
        return compound.Op == BoundBinaryOp.Coalesce && compound.Operator == null;
    }

    // `target op= value`: the operands of the target once, then the read of the target (which finds a null receiver, a bad index), then the value,
    // then the operation and the write. With pinRead the value read from the target is stable in the result (a temporary): what the value of `x++` is. read is that value
    private BoundAssign Compound(BoundCompoundAssign compound, List<BoundStat> acc, bool pinRead, out BoundExpr read)
    {
        // An operator the program declares runs between the read and the write too
        var target = Twice(compound.Target, Between(compound.Target, compound.Operator != null ? compound : compound.Value), acc);
        var ops = Operands(Two(target, compound.Value), acc);
        // The value read is the value of `x++` after the write
        if (pinRead && !Stable(ops[0], Written(new BoundExprStat(new BoundAssign(target, ops[0], compound.Type, compound.Pos), compound.Pos)))) ops[0] = Pin(ops[0], acc);
        read = ops[0];
        BoundExpr written;
        // An operator the program declares is a call of its method; on a `T?` the operator of T is lifted
        if (compound.Operator != null) written = new BoundCall(null, compound.Operator, ops, null, null, compound.Type, compound.Pos);
        else if (compound.Type.Kind == TypeKind.Nullable) written = new BoundLifted(compound.Op, ops[0], ops[1], compound.Type, compound.Pos);
        else written = new BoundBinary(compound.Op, ops[0], ops[1], compound.Type, compound.Pos);
        return new BoundAssign(target, Stored(target, written, acc), compound.Type, compound.Pos);
    }

    // `target op= value`, `++` and `--` whose value is used: the assignment becomes a statement. Its value is the value written, or the value read (`x++`)
    private BoundExpr CompoundValue(BoundCompoundAssign compound, List<BoundStat> acc)
    {
        var opened = Compound(compound, acc, compound.ValueIsOld, out BoundExpr read);
        if (compound.ValueIsOld)
        {
            acc.Add(new BoundExprStat(opened, compound.Pos));
            return read;
        }
        var written = opened.Value;
        if (!Stable(written, Written(new BoundExprStat(opened, compound.Pos)))) written = Pin(written, acc);
        acc.Add(new BoundExprStat(opened with { Value = written }, compound.Pos));
        return written;
    }

    // `target ??= value`: the operands of the target once, then the read of the target; when it is null (a `T?`: has no value) the value is evaluated and written.
    // With used the result is what the target has afterwards (a temporary); otherwise null
    private BoundExpr? CoalesceAssign(BoundCompoundAssign compound, List<BoundStat> acc, bool used)
    {
        var target = Twice(compound.Target, Between(compound.Target, compound.Value), acc);
        // The test reads the target: a read that is an operation goes to a temporary
        Place held = used || EffectTable.Holds(target) ? Pin(target, acc) : target;
        var origin = compound.Pos;
        BoundExpr none;
        if (compound.Type.Kind == TypeKind.Nullable) none = new BoundUnary(BoundUnaryOp.BoolNot, new BoundUnary(BoundUnaryOp.HasValue, held, TypeSym.BoolType, origin), TypeSym.BoolType, origin);
        else none = new BoundBinary(compound.Type.Kind == TypeKind.String ? BoundBinaryOp.StringEq : BoundBinaryOp.RefEq, held, new BoundConst(new ConstValue(ConstKind.Null), compound.Type, origin), TypeSym.BoolType, origin);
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

    // A deconstruction, by the steps of each target: the operands of every target, in order (each one evaluated now, into a temporary unless it is stable),
    // with its check when it comes before the value (an element of an array that is a target, or that a target is inside, is found here: a null array and
    // an index out of range fault before the right side is evaluated); then the right side; then one assignment for each target, in order
    private void Deconstruct(BoundDeconstruct multi, List<BoundStat> acc)
    {
        // What runs between a target is found and it is written: the other targets, the right side and the writes
        var between = Written(multi);
        var places = new List<Place>();
        foreach (var target in multi.Targets)
        {
            if (target is DiscardPlace)
            {
                places.Add(target);
                continue;
            }
            var place = Twice(target, between, acc);
            var element = place is ElementPlace whole ? whole : InnerElement(place, false);
            if (element != null && StepTable.OfTarget(target).ChecksBeforeValue) acc.Add(Dropped(element));
            places.Add(place);
        }
        foreach (var b in multi.Before.Stats) Stat(b, acc);
        for (int i = 0; i < places.Count; i++)
        {
            if (places[i] is DiscardPlace) continue;
            var value = Stored(places[i], Value(multi.Values[i], acc), acc);
            acc.Add(new BoundExprStat(new BoundAssign(places[i], value, places[i].Type, multi.Pos), multi.Pos));
        }
    }

    // The statement that reads an element and drops it: it faults on a null array and an index out of range
    private static BoundStat Dropped(ElementPlace element)
    {
        return new BoundExprStat(new BoundAssign(new DiscardPlace(element.Type, element.Pos), element, element.Type, element.Pos), element.Pos);
    }

    // A call that also writes places: the operands of the call, then one statement that calls and writes the value of the call to a temporary and the other values to the places.
    // The value is the temporary (null for a call that gives none). What a discard drops goes to a temporary nothing reads
    private BoundExpr? OutCall(BoundOutCall call, List<BoundStat> acc)
    {
        var ordered = Value(call.Call, acc);
        var places = new List<Place>();
        foreach (var place in call.Outs) places.Add((place is DiscardPlace) ? Declare(place.Type, place.Pos, acc) : place);
        var written = call with { Call = ordered, Outs = places };
        if (call.Type.Kind == TypeKind.Void)
        {
            acc.Add(new BoundExprStat(written, call.Pos));
            return null;
        }
        var result = Declare(call.Type, call.Pos, acc);
        acc.Add(new BoundExprStat(new BoundAssign(result, written, call.Type, call.Pos), call.Pos));
        return result;
    }

    // A temporary with no value yet
    private LocalPlace Declare(TypeSym type, int origin, List<BoundStat> acc)
    {
        var temp = new LocalSym(Names.Temp("t" + _temps), type);
        _temps++;
        acc.Add(new BoundLocalDecl(temp, null, type, origin));
        return new LocalPlace(temp, type, origin);
    }

    // ---- Operands ----

    // What an operand of a construct is to it. A check (Check) is the construct's own: the check of the object a place or a receiver is in, or of a function
    // a built-in operation is given; it stays where it is when nothing that acts comes after it. A probe (Probe) is the element of an array a place is inside,
    // read only to fault: it is read and dropped when something that acts comes after it, and else left to the step that reads or writes the place.
    // A receiver (Receiver) is the object an operation runs on: a new one stays where it is when nothing that acts comes after it (it is made, then the operation runs on it)
    private enum Slot
    {
        Value,
        Check,
        Probe,
        Receiver,
    }

    // The operands of one node, in the order C# evaluates them: each one an expression that does nothing
    private List<BoundExpr> Operands(List<BoundExpr> parts, List<BoundStat> acc)
    {
        return Ordered(parts, null, acc, null, 0);
    }

    // The operands of a construct in the order of its steps. An operation goes to a temporary, after the operands to its left that it could change.
    // place and n: the place whose operands are the first n parts, which a probe among the parts is the element of (null when there is no probe)
    private List<BoundExpr> Ordered(List<BoundExpr> parts, List<Slot>? kinds, List<BoundStat> acc, Place? place, int n)
    {
        var ops = new List<BoundExpr>();
        // Whether the probe has been read: it is read at most once
        bool probed = false;
        // The statements of one operand. Most operands have none, and the next operand takes the list that is still empty
        var before = new List<BoundStat>();
        for (int i = 0; i < parts.Count; i++)
        {
            if (kinds != null && kinds[i] == Slot.Probe)
            {
                ops.Add(parts[i]);
                continue;
            }
            var value = Value(parts[i], before);
            // The statements of this operand run after the operands to its left are evaluated
            if (before.Count > 0)
            {
                var writes = Writes.Of(before);
                for (int j = 0; j < i; j++)
                {
                    if (kinds != null && kinds[j] == Slot.Probe) probed = Probe(probed, place!, ops, n, acc);
                    else if (!Stable(ops[j], writes)) ops[j] = Pin(ops[j], acc);
                }
                foreach (var b in before) acc.Add(b);
                before = new List<BoundStat>();
            }
            ops.Add(value);
        }
        int last = -1;
        for (int i = ops.Count - 1; i >= 0 && last < 0; i--)
        {
            if ((kinds == null || kinds[i] != Slot.Probe) && EffectTable.Holds(ops[i])) last = i;
        }
        if (last < 0) return ops;
        // A check of the construct's own, and a new object an operation runs on, that no operation comes after stays an operand
        int pinned = last;
        if (kinds != null && (kinds[last] == Slot.Check || kinds[last] == Slot.Receiver && IsNewObject(ops[last]))) pinned = last - 1;
        if (pinned < 0) return ops;
        // Each operand up to there that holds an operation goes to a temporary, and so does each one that does nothing but is not stable across
        // the operations to its right, which go to temporaries before the node
        for (int j = 0; j <= pinned; j++)
        {
            if (kinds != null && kinds[j] == Slot.Probe) probed = Probe(probed, place!, ops, n, acc);
            else if (j == last || EffectTable.Holds(ops[j]) || !Stable(ops[j], _everything) && !Stable(ops[j], Right(ops, kinds, j, pinned))) ops[j] = Pin(ops[j], acc);
        }
        return ops;
    }

    // The operations right of operand j, up to pinned: what runs after j is evaluated and before the node
    private static Writes Right(List<BoundExpr> ops, List<Slot>? kinds, int j, int pinned)
    {
        var right = new List<BoundExpr>();
        for (int k = j + 1; k <= pinned; k++)
        {
            if ((kinds == null || kinds[k] != Slot.Probe) && EffectTable.Holds(ops[k])) right.Add(ops[k]);
        }
        return Writes.OfAll(right);
    }


    // Reads the element a place is inside and drops it, once: its operands are the first n operands, ordered so far (each one in a temporary already
    // when what comes after the probe can change it)
    private bool Probe(bool probed, Place place, List<BoundExpr> ops, int n, List<BoundStat> acc)
    {
        if (probed) return true;
        var found = new List<BoundExpr>();
        for (int j = 0; j < n; j++) found.Add(ops[j]);
        acc.Add(Dropped(InnerElement(PlaceOf(place, found), true)!));
        return true;
    }

    private static bool IsNewObject(BoundExpr e)
    {
        return e is BoundNew && !e.Type.IsValueType;
    }

    // The value of e as an operand: an expression that does nothing (an operation goes to a temporary)
    private BoundExpr Pure(BoundExpr e, List<BoundStat> acc)
    {
        var value = Value(e, acc);
        return EffectTable.Holds(value) ? Pin(value, acc) : value;
    }

    private LocalPlace Pin(BoundExpr e, List<BoundStat> acc)
    {
        var temp = new LocalSym(Names.Temp("t" + _temps), e.Type);
        temp.IsTemp = true;
        _temps++;
        acc.Add(new BoundLocalDecl(temp, e, e.Type, e.Pos));
        return new LocalPlace(temp, e.Type, e.Pos);
    }

    private static BoundExpr Checked(BoundExpr recv)
    {
        return EffectTable.MayBeNull(recv) ? new BoundNonNull(recv, recv.Type, recv.Pos) : recv;
    }

    // ---- Stable operands ----

    /// <summary>e が何もせず、その値が writes の要約する code を走らせても変わらないか。local は、初期化の後に書かれない (WrittenAfterInit でなく
    /// CapturedAndWritten でない) か、writes がそれを書きえないときに stable。ReadsHeap の node は、writes が heap を書きえないときに stable。</summary>
    public bool Stable(BoundExpr e, Writes writes)
    {
        if (e is BoundConst) return true;
        if (e is LocalPlace local)
        {
            var l = local.Local;
            return !l.WrittenAfterInit && !l.CapturedAndWritten || !writes.MayWrite(l);
        }
        if (e is ThisPlace) return !_thisUnstable;
        // A function value made later is the same function over the same variables. Two evaluations make two objects, which only an operation
        // on the identity of a function value could tell apart, and the bound tree has none (no ==, no key of a Dictionary)
        if (e is BoundLambda) return true;
        var effect = EffectTable.Of(e);
        if (effect == Effect.Operation || effect == Effect.ReadsHeap && writes.MayWriteHeap()) return false;
        if (e is FieldPlace field) return Stable(field.Recv, writes);
        if (e is BoundBinary bin) return Stable(bin.L, writes) && Stable(bin.R, writes);
        if (e is BoundConversion conv) return Stable(conv.E, writes);
        if (e is BoundDefault || e is BoundMethodGroup) return true;
        foreach (var x in BoundNodes.Operands(e))
        {
            if (!Stable(x, writes)) return false;
        }
        return true;
    }

    // ---- Check of the exit form ----

    /// <summary>代入と place を書く call が、文の根の外に残っていないかを確かめる。残っている所の説明を返す (残っていなければ "")。
    /// order が開く kind が残っていないかは stage Ordered の BoundVerifier が、operation が statement であることは IL の上で IlOrderCheck が確かめる。</summary>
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
            else if (s is BoundLoop loop) v = Violation(loop.Body);
            else if (s is BoundScope scope) v = Violation(scope.Body);
            else if (s is BoundLabeled labeled) v = Violation(labeled.Body);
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

    // An assignment and a call that writes places are statements
    private static string Left(BoundExpr e)
    {
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return "";
        if (e is BoundAssign) return "an assignment in the position of a value is left";
        if (e is BoundOutCall) return "a call that writes places is left in the position of a value";
        if (e is BoundLambda function) return Violation(function.Body);
        foreach (var x in BoundNodes.Operands(e))
        {
            var inner = Left(x);
            if (inner != "") return inner;
        }
        return "";
    }
}
