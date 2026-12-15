using System.Collections.Generic;

namespace Tcs;

// The two tables the order pass (Order.cs) decides by. No other pass reads them.
//
// The effect table says what one node does by itself, its operands not counted:
// Pure: its value depends only on its operands; it cannot fault, write anything, or run code of the program.
// ReadsHeap: it reads what a write can change (a field of an object that is not null, the members of two records); it cannot fault.
// Operation: it may fault, write something, or run code of the program.
// An expression holds an operation when it or one of its operands is one. The body of a function value is a body of its own: making the value does nothing.
public static class EffectTable
{
    /// <summary>node が自身ですること (operand がすることは数えない)。</summary>
    public static Effect Of(BoundExpr e)
    {
        // The nodes a body is mostly made of come first
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return Effect.Pure;
        // A field of a struct is part of the value of the struct. A field of an object is found through the object, which every object but `this` has
        // checked for null first: that check is the operation of the read (an object made in place is made by it)
        if (e is StructFieldPlace) return Effect.Pure;
        if (e is FieldPlace field) return (field.Recv is ThisValue) ? Effect.ReadsHeap : Effect.Operation;
        // A call of an accessor runs it (from the stage Explicit, where a property is its accessors)
        if (e is BoundCall || e is BoundNonNull || e is BoundInvoke || e is BoundGet || e is BoundSet || e is BoundEquality) return Effect.Operation;
        if (e is BoundBinary bin)
        {
            // The equality of two records, and of two record structs, is a call of the equality member of their type
            if (Faults(bin.Op) || BoundTypes.ComparesByMember(bin)) return Effect.Operation;
            return Effect.Pure;
        }
        // A receiver passed by reference is its place, which the operation it is the receiver of reads and writes
        if (e is BoundDefault || e is BoundLambda || e is BoundMethodGroup || e is BoundTuple || e is BoundCopy || e is BoundConditional || e is PlaceArg) return Effect.Pure;
        // A static field read may run the initializers of its type, a property runs its accessor; an element faults on a null collection, an index out of range, a key that is not there
        if (e is StaticPlace || e is PropertyPlace || e is ElementPlace || e is IndexerPlace) return Effect.Operation;
        // What writes, and what a lowering pass made of statements
        if (e is BoundAssign || e is BoundCompoundAssign || e is BoundOutCall || e is BoundSequence) return Effect.Operation;
        // The Key and the Value of a pair read a value that is never null. Any other member of a built-in type finds a null receiver
        if (e is BoundBuiltinMember member) return member.Recv.Type.Kind == TypeKind.KeyValuePair ? Effect.Pure : Effect.Operation;
        // A built-in method is the runtime operation of its row (BuiltinTable). A method with no row becomes other nodes, and acts as a call does
        if (e is BoundBuiltinCall builtin) return builtin.Method.Row == null ? Effect.Operation : builtin.Method.Row.Effect;
        if (e is BoundOp op) return BuiltinTable.Row(op.Op).Effect;
        // A constructor runs, and each evaluation makes another object. An array faults on a negative length, a copy and a count on a null source
        if (e is BoundNew || e is BoundNewCollection || e is BoundNewArray || e is BoundClone || e is BoundListCopy || e is BoundCount) return Effect.Operation;
        if (e is BoundLifted lifted) return Faults(lifted.Op) ? Effect.Operation : Effect.Pure;
        if (e is BoundUnary unary) return unary.Op == BoundUnaryOp.IntNegChecked ? Effect.Operation : Effect.Pure;
        if (e is BoundConversion conv) return Faults(conv.Kind) ? Effect.Operation : Effect.Pure;
        // The explicit forms of the conversions that fault (from the stage Explicit): a cast, an unbox, the value of a `T?`
        if (e is BoundCast || e is BoundUnbox || e is BoundNullableValue) return Effect.Operation;
        // The text of a value in a format and with spaces added, a test of a type, an operator the host computes from its operands, a lifted operator on one `T?`
        return Effect.Pure;
    }

    /// <summary>e が operation を持つか: e 自身か、その operand のどれかが operation か。関数値の body は数えない。</summary>
    public static bool Holds(BoundExpr e)
    {
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return false;
        // The nodes a body is mostly made of are decided here as Of decides them, and walked without a list of their operands
        if (e is FieldPlace field) return !(field.Recv is ThisValue);
        if (e is StructFieldPlace part) return Holds(part.Recv);
        if (e is BoundCall || e is BoundNonNull || e is ElementPlace || e is PropertyPlace || e is StaticPlace) return true;
        if (e is BoundBinary bin) return Faults(bin.Op) || BoundTypes.ComparesByMember(bin) || Holds(bin.L) || Holds(bin.R);
        if (e is BoundConversion conv) return Faults(conv.Kind) || Holds(conv.E);
        if (e is BoundCopy copy) return Holds(copy.E);
        if (Of(e) == Effect.Operation) return true;
        if (e is BoundUnary unary) return Holds(unary.E);
        if (e is BoundLambda || e is BoundDefault || e is BoundMethodGroup) return false;
        foreach (var x in BoundNodes.Operands(e))
        {
            if (Holds(x)) return true;
        }
        return false;
    }

    /// <summary>place に書くことが operation か。関数の変数 (local、その中の struct の field、捨てる場所) に書くことは何もしない。ほかの place は fault するか、code を走らせる (static の初期化子、set accessor)。</summary>
    public static Effect OfWrite(Place target)
    {
        if (target is LocalPlace || target is DiscardPlace) return Effect.Pure;
        if (target is StructFieldPlace part && part.Recv is Place inner) return OfWrite(inner);
        return Effect.Operation;
    }

    /// <summary>順を決めた後の receiver が null でありうるか: 型が値の型でなく、`this`、検査済みの値、新しい object、その場で作る関数値のどれでもない。</summary>
    public static bool MayBeNull(BoundExpr recv)
    {
        return !recv.Type.IsValueType && !(recv is ThisValue || recv is BoundNonNull || recv is BoundNew || recv is BoundLambda || recv is BoundMethodGroup);
    }

    // An int operation that can fault: a division by zero or of MinValue by -1, a checked result that is not an int
    private static bool Faults(BoundBinaryOp op)
    {
        return op == BoundBinaryOp.IntDiv || op == BoundBinaryOp.IntRem || op == BoundBinaryOp.IntAddChecked || op == BoundBinaryOp.IntSubChecked || op == BoundBinaryOp.IntMulChecked;
    }

    // A conversion that can fault: a cast to a narrower type of object, the number in an object that holds another type, a float with no int, an int with no char, a `T?` with no value
    private static bool Faults(BoundConversionKind kind)
    {
        return kind == BoundConversionKind.Cast || kind == BoundConversionKind.Unbox || kind == BoundConversionKind.FloatToInt || kind == BoundConversionKind.IntToChar || kind == BoundConversionKind.FromNullable;
    }
}

// What running some code may change of a value an operand read before it (the design's MayWrite of an operation): the locals it writes (by an assignment,
// a compound assignment, an out argument, a declaration, a method or a get accessor that can change the struct it is called on), whether it runs code of the
// program (a call, an accessor, a constructor, a static initializer, a function value, an operator the program declares, a runtime operation that is an Operation),
// and whether it writes what a ReadsHeap node reads (a field of an object or of `this`, an element, a static field). Code of the program can write any local a
// function value writes (LocalSym.CapturedAndWritten), and anything a ReadsHeap node reads. Making a function value runs nothing.
// The summary is made on the first question, from the statements or the expressions it was given: most operands are stable whatever runs after them
public sealed class Writes
{
    private readonly List<BoundStat>? _stats;
    private readonly List<BoundExpr>? _exprs;
    private bool _done;

    // Whether it may write every local and the heap: what anything may do
    private bool _all;

    /// <summary>何でもしうる code の要約: これに対して stable な operand は、後に何が走っても stable。</summary>
    public static Writes Everything()
    {
        var w = new Writes(null, null);
        w._all = true;
        return w;
    }
    private readonly HashSet<LocalSym> _locals = new HashSet<LocalSym>();
    private bool _code;
    private bool _heap;

    private Writes(List<BoundStat>? stats, List<BoundExpr>? exprs)
    {
        _stats = stats;
        _exprs = exprs;
    }

    /// <summary>文の列を走らせることの要約。</summary>
    public static Writes Of(List<BoundStat> stats)
    {
        return new Writes(stats, null);
    }

    /// <summary>式の列を評価することの要約 (順を決める前の木でもよい)。</summary>
    public static Writes OfAll(List<BoundExpr> exprs)
    {
        return new Writes(null, exprs);
    }

    /// <summary>local l を書きうるか: l を書くか、l を書く関数値がありうる program の code を走らせる。</summary>
    public bool MayWrite(LocalSym l)
    {
        Ensure();
        return _all || _locals.Contains(l) || _code && l.CapturedAndWritten;
    }

    /// <summary>ReadsHeap の node が読むものを書きうるか: object や `this` の field、要素、static field を書くか、program の code を走らせる。</summary>
    public bool MayWriteHeap()
    {
        Ensure();
        return _all || _code || _heap;
    }

    /// <summary>もう 1 つの式を評価することを足す。</summary>
    public void Add(BoundExpr e)
    {
        if (_done) Expr(e);
        else _exprs!.Add(e);
    }

    private void Ensure()
    {
        if (_done) return;
        _done = true;
        if (_stats != null)
        {
            foreach (var s in _stats) Stat(s);
        }
        if (_exprs != null)
        {
            foreach (var e in _exprs) Expr(e);
        }
    }

    private void Stat(BoundStat s)
    {
        if (s is BoundLocalDecl decl)
        {
            _locals.Add(decl.Local);
            if (decl.Init != null) Expr(decl.Init);
        }
        else if (s is BoundExprStat stat) Expr(stat.E);
        else if (s is BoundIf branch)
        {
            Expr(branch.Cond);
            Block(branch.Then);
            if (branch.Else != null) Block(branch.Else);
        }
        else if (s is BoundLoop loop) Block(loop.Body);
        else if (s is BoundScope scope) Block(scope.Body);
        else if (s is BoundLabeled labeled) Block(labeled.Body);
        else if (s is BoundReturn ret)
        {
            if (ret.Value != null) Expr(ret.Value);
        }
        else if (s is BoundDeconstruct multi)
        {
            foreach (var target in multi.Targets)
            {
                Written(target);
                Expr(target);
            }
            Block(multi.Before);
            foreach (var v in multi.Values) Expr(v);
        }
    }

    private void Block(BoundBlock block)
    {
        foreach (var s in block.Stats) Stat(s);
    }

    private void Expr(BoundExpr e)
    {
        // The nodes a body is mostly made of write nothing
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace || e is BoundLambda) return;
        if (e is BoundAssign assign) Written(assign.Target);
        else if (e is BoundCompoundAssign compound)
        {
            Written(compound.Target);
            if (compound.Operator != null) _code = true;
        }
        else if (e is BoundOutCall call)
        {
            foreach (var place in call.Outs) Written(place);
        }
        else if (e is BoundSequence seq)
        {
            foreach (var s in seq.Before) Stat(s);
        }
        else if (e is BoundCall called)
        {
            _code = true;
            if (called.Recv != null && called.Recv.Type.IsValueType && LocalFacts.Mutates(called.Method)) Written(called.Recv);
        }
        else if (e is PropertyPlace property)
        {
            _code = true;
            if (property.Recv != null && property.Recv.Type.IsValueType && LocalFacts.Mutates(property.Property)) Written(property.Recv);
        }
        else if (e is BoundInvoke || e is BoundNew || e is StaticPlace) _code = true;
        else if (e is BoundBuiltinCall || e is BoundOp) _code = _code || EffectTable.Of(e) == Effect.Operation;
        foreach (var x in BoundNodes.Operands(e)) Expr(x);
    }

    // A write of a place: of a local (or of a struct in one), or of something a ReadsHeap node reads
    private void Written(BoundExpr place)
    {
        var root = place;
        while (true)
        {
            if (root is PlaceArg variable) root = variable.Place;
            else if (root is StructFieldPlace part) root = part.Recv;
            else if (root is PropertyPlace property && property.Recv != null && property.Recv.Type.IsValueType) root = property.Recv;
            else break;
        }
        if (root is LocalPlace local) _locals.Add(local.Local);
        else if (root is PropertyPlace) _code = true;
        else if (!(root is DiscardPlace)) _heap = true;
    }
}

// The steps of a construct, in the order C# runs them. Locate evaluates the operands that find a place or the object an operation runs on (a receiver, an array and an index);
// CheckPlace finds the object a place is in missing (a null object, an index out of range); Read reads a place; Value evaluates the values (the value assigned,
// the arguments); Operate runs the operation; Write writes the place.
// A check that comes right before the step that reads, writes, or runs on its place is made by that step. A check before Value is a step of its own:
// it faults before the values are evaluated.
public enum Step
{
    Locate,
    CheckPlace,
    Read,
    Value,
    Operate,
    Write,
}

// The step table: the sequence C# specifies for each construct, by the kind of its node and of its place
public static class StepTable
{
    // `x = v` (a local, a part of a struct in one), `S = v` (static: its initialization runs at the write), `F(out x)` (the out places hold their values after the call),
    // `a / b`, `new C(args)`, a static call, a built-in operation that finds a null receiver itself, an element read
    private static readonly Steps ValueOperate = new Steps(new Step[] { Step.Value, Step.Operate });
    private static readonly Steps ValueWrite = new Steps(new Step[] { Step.Value, Step.Write });
    // `o.F = v`, `p.P = v`: the null object is found at the write, after v
    private static readonly Steps ObjectWrite = new Steps(new Step[] { Step.Locate, Step.Value, Step.CheckPlace, Step.Write });
    // `a[i] = v`, `list[i] = v`, `d[k] = v`: the null collection and the index out of range are found at the write, after v
    private static readonly Steps ElementWrite = new Steps(new Step[] { Step.Locate, Step.Value, Step.Write });
    // `o.S.X = v`, `a[i].X = v`: the place of the struct is found before v (the null object, the index out of range)
    private static readonly Steps VariableWrite = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Value, Step.Write });
    // `place op= v`, `place++`, `place ??= v` (the value and the write only when the value read is null)
    private static readonly Steps Compound = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Read, Step.Value, Step.Operate, Step.Write });
    // A target of `(t1, t2) = v`: each target is located and checked, from left to right, before v; each is written after it, from left to right.
    // A field of an object is checked at its write
    private static readonly Steps Target = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Value, Step.Write });
    private static readonly Steps ObjectTarget = new Steps(new Step[] { Step.Locate, Step.Value, Step.CheckPlace, Step.Write });
    // `o.M(args)`, `d(args)`, a method of a Random: the receiver, the arguments, then the call, which finds a null receiver
    private static readonly Steps ObjectCall = new Steps(new Step[] { Step.Locate, Step.Value, Step.CheckPlace, Step.Operate });
    // `s.M(args)` on a variable of a struct: the variable is found (and its object checked) before the arguments, and the call reads and writes it as it is then
    private static readonly Steps VariableCall = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Value, Step.Operate });
    // A built-in on a variable of a value type whose operation is an expression over the value: the value the variable has after the arguments
    private static readonly Steps VariableValue = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Value, Step.Read, Step.Operate });
    // `o.F`, `o.P`, the copy a `with` makes: the object, its check, then the read (the get accessor, the copy)
    private static readonly Steps ObjectRead = new Steps(new Step[] { Step.Locate, Step.CheckPlace, Step.Read });

    /// <summary>構文 construct の手順。代入の先、呼び出しの受け手、読む place の種類で決まる。受け手が変数 (PlaceArg) なら、呼び出しは変数の上で走る。</summary>
    public static Steps Of(BoundExpr construct)
    {
        switch (construct)
        {
            case BoundAssign assign:
                return Write(assign.Target);
            case BoundCompoundAssign:
                return Compound;
            case BoundOutCall:
                return ValueWrite;
            case StructFieldPlace:
                return ValueOperate;
            case FieldPlace:
                return ObjectRead;
            case PropertyPlace property:
                if (property.Recv == null) return ValueOperate;
                return (property.Recv is PlaceArg) ? VariableCall : ObjectRead;
            case BoundClone:
                return ObjectRead;
            case BoundCall call:
                if (call.Recv == null) return ValueOperate;
                return (call.Recv is PlaceArg) ? VariableCall : ObjectCall;
            case BoundInvoke:
                return ObjectCall;
            case BoundBuiltinCall builtin:
                if (builtin.Recv == null) return ValueOperate;
                if (builtin.Recv is PlaceArg) return Builtins.IsExpression(builtin.Method) ? VariableValue : VariableCall;
                // A method of a Random is called on the object, as a method of the program is. Any other built-in operation finds a null receiver itself
                return builtin.Recv.Type.Kind == TypeKind.Random ? ObjectCall : ValueOperate;
        }
        return ValueOperate;
    }

    /// <summary>`(t1, t2) = v` の 1 つの target の手順。</summary>
    public static Steps OfTarget(Place target)
    {
        return (target is FieldPlace || target is PropertyPlace property && property.Recv != null && !property.Recv.Type.IsValueType) ? ObjectTarget : Target;
    }

    // `target = v` by the kind of the target
    private static Steps Write(Place target)
    {
        if (target is StructFieldPlace) return VariableWrite;
        if (target is FieldPlace) return ObjectWrite;
        if (target is PropertyPlace property) return property.Recv == null ? ValueWrite : property.Recv.Type.IsValueType ? VariableWrite : ObjectWrite;
        if (target is ElementPlace || target is IndexerPlace) return ElementWrite;
        return ValueWrite;
    }
}

// One row of the step table: the steps of a construct in order, and what the order pass reads of them
public sealed class Steps
{
    public readonly Step[] Sequence;
    // The steps start by locating a place or an object
    public readonly bool Locates;
    // The check of the place is a step before the values (not made by the step that reads, writes or runs on the place, which comes right after the check otherwise)
    public readonly bool ChecksBeforeValue;
    // The place is read after the values are evaluated (a built-in that is an expression over the value of a variable)
    public readonly bool ReadsAfterValue;

    public Steps(Step[] sequence)
    {
        Sequence = sequence;
        Locates = sequence[0] == Step.Locate;
        bool value = false;
        for (int i = 0; i < sequence.Length; i++)
        {
            if (sequence[i] == Step.CheckPlace && i + 1 < sequence.Length) ChecksBeforeValue = sequence[i + 1] == Step.Value;
            if (sequence[i] == Step.Value) value = true;
            if (sequence[i] == Step.Read && value) ReadsAfterValue = true;
        }
    }
}
