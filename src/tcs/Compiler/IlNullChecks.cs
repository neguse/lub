using System.Collections.Generic;

namespace Tcs;

/// <summary>参照を辿る操作の受け手に null の検査 (IlNonNull) を置く。検査をいつするかは C# の順序に従う: field の読みは受け手を読んだ直後、field への代入は値を評価した後、
/// 呼び出し (method、interface、delegate) は引数を評価した後、record の with と、組み込みが呼ぶ関数の値は読んだ直後。
/// 検査が値や引数の評価の後に来るときは、受け手と値を一時の変数に置いて、その順序を IL に書く。
/// backend は受け手を確かめない。IL の検査 (IlTypeCheck) が、受け手が検査済みか null にならない式であることを確かめる。</summary>
public sealed class IlNullChecks : IlMap
{
    // Grows with every check placed: a tree with no check placed in it is kept as it is, not copied
    private int _changes;

    public int Changes()
    {
        return _changes;
    }

    /// <summary>export したすべての本体に検査を置く。</summary>
    public static void Apply(ExportResult program)
    {
        var pass = new IlNullChecks();
        foreach (var c in program.Classes)
        {
            foreach (var f in c.Fields) pass.Field(f);
            foreach (var m in c.Methods) pass.Method(m);
            foreach (var ctor in c.Ctors) pass.Ctor(ctor);
        }
        foreach (var s in program.Structs)
        {
            foreach (var f in s.Fields) pass.Field(f);
            foreach (var f in s.StaticFields) pass.Field(f);
            foreach (var m in s.Methods) pass.Method(m);
            foreach (var ctor in s.Ctors) pass.Ctor(ctor);
        }
    }

    /// <summary>field の受け手 e を辿る前に検査が要るか: 参照 (class) の値で、null にならないと分かる式ではない。</summary>
    public static bool NeedsCheck(IlExpr e)
    {
        return FollowsReference(e.Ty) && !CannotBeNull(e);
    }

    /// <summary>呼び出しの受け手 (IlInvoke の Recv、IlDynCall の Callee) e に検査が要るか。呼び出しの受け手はどれも参照である。</summary>
    public static bool CallNeedsCheck(IlExpr e)
    {
        return !CannotBeNull(e);
    }

    // A value whose fields are behind a reference
    private static bool FollowsReference(IlType? t)
    {
        if (t == null) return false;
        if (t.Kind == IlTypeKind.Nullable && !t.IsNullableValue) t = t.Elem;
        return t.Kind == IlTypeKind.Class;
    }

    // An expression whose value is never null: a checked one, a new object, a function made here, and the receiver of the running method
    private static bool CannotBeNull(IlExpr e)
    {
        if (e is IlNonNull || e is IlNewObj || e is IlClosure || e is IlMethodGroup) return true;
        if (e is IlVar v) return v.Name == "self";
        if (e is IlParen p) return CannotBeNull(p.E);
        return false;
    }

    private void Field(ExField f)
    {
        if (f.Init != null) f.Init = Expr(f.Init);
    }

    private void Method(ExMethod m)
    {
        if (m.Body != null) m.Body = IlTyped.MapBlock(m.Body, this);
        Defaults(m.ParameterDefaults);
    }

    private void Ctor(ExCtor ctor)
    {
        if (ctor.Body != null) ctor.Body = IlTyped.MapBlock(ctor.Body, this);
        for (int i = 0; i < ctor.BaseArgs.Count; i++) ctor.BaseArgs[i] = Expr(ctor.BaseArgs[i]);
        Defaults(ctor.ParameterDefaults);
    }

    private void Defaults(List<IlExpr?> defaults)
    {
        for (int i = 0; i < defaults.Count; i++)
        {
            var d = defaults[i];
            if (d != null) defaults[i] = Expr(d);
        }
    }

    public IlExpr Expr(IlExpr e)
    {
        // Most expressions are these, and they hold nothing
        if (e is IlVar || e is IlLit || e is IlStaticField) return e;
        var mapped = IlTyped.MapChildren(e, this);
        // A read finds the null right after its receiver is read
        if (mapped is IlField field && NeedsCheck(field.Recv)) return field with { Recv = Checked(field.Recv) };
        // `o with { .. }` copies o before the new values are evaluated
        if (mapped is IlWith copy && NeedsCheck(copy.Src)) return copy with { Src = Checked(copy.Src) };
        if (mapped is IlCall builtin) return FunctionArguments(builtin);
        if (!IsReceiverCall(mapped)) return mapped;
        var before = new List<IlStat>();
        var call = CheckedCall(mapped, before);
        if (before.Count == 0) return call;
        if (call.Ty != null && call.Ty.Kind == IlTypeKind.Void) before.Add(new IlCallStat(call, call.Origin));
        else before.Add(new IlReturn(call, call.Origin));
        return new IlIife(before, call.Ty, call.Origin);
    }

    // A built-in that calls a function it is given (a comparison, a predicate) finds a null one where it is given
    private IlExpr FunctionArguments(IlCall call)
    {
        List<IlExpr>? args = null;
        for (int i = 0; i < call.Args.Count; i++)
        {
            var a = call.Args[i];
            if (!IlBuiltins.TakesFunction(call, i) || !CallNeedsCheck(a)) continue;
            if (args == null)
            {
                args = new List<IlExpr>();
                foreach (var x in call.Args) args.Add(x);
            }
            args[i] = Checked(a);
        }
        return args == null ? call : call with { Args = args };
    }

    // A call finds a null receiver at the call, after its arguments. When an argument does something, the receiver and the arguments
    // go to temps (statements added to before) and the check is on the temp; otherwise the check goes first.
    // call has its children mapped already. An expression that is not a call of a receiver comes back as it is
    private IlExpr CheckedCall(IlExpr call, List<IlStat> before)
    {
        IlExpr recv;
        List<IlExpr> args;
        if (call is IlInvoke invoke)
        {
            recv = invoke.Recv;
            args = invoke.Args;
        }
        else if (call is IlDynCall dyn)
        {
            recv = dyn.Callee;
            args = dyn.Args;
        }
        else return call;
        if (!CallNeedsCheck(recv)) return call;
        int last = -1;
        for (int i = 0; i < args.Count; i++)
        {
            if (!IlTree.IsInert(args[i])) last = i;
        }
        if (last < 0) return WithReceiver(call, Checked(recv), args);
        before.Add(new IlLocal("__tcs_recv", recv, recv.Ty, call.Origin));
        var held = new List<IlExpr>();
        for (int i = 0; i < args.Count; i++)
        {
            var a = args[i];
            // An argument after the last one that does something is read at the call either way, and a constant is the same anywhere
            if (i > last || IsConstant(a))
            {
                held.Add(a);
                continue;
            }
            string name = "__tcs_arg" + i;
            before.Add(new IlLocal(name, a, a.Ty, call.Origin));
            held.Add(new IlVar(name, a.Ty, null));
        }
        return WithReceiver(call, Checked(new IlVar("__tcs_recv", recv.Ty, null)), held);
    }

    private static IlExpr WithReceiver(IlExpr call, IlExpr recv, List<IlExpr> args)
    {
        if (call is IlInvoke invoke) return invoke with { Recv = recv, Args = args };
        var dyn = (IlDynCall)call;
        return dyn with { Callee = recv, Args = args };
    }

    // A value that no statement changes: a literal (the null literal has no type of its own, so it cannot go to a temp) and a function made here
    private static bool IsConstant(IlExpr e)
    {
        if (e is IlParen p) return IsConstant(p.E);
        return e is IlLit || e is IlClosure || e is IlMethodGroup;
    }

    public List<IlStat> Stats(List<IlStat> stats)
    {
        List<IlStat>? r = null;
        for (int i = 0; i < stats.Count; i++)
        {
            int before = _changes;
            var s = stats[i];
            IlStat mapped;
            if (s is IlAssign assign) mapped = Write(assign);
            else if (s is IlCallStat stat && IsReceiverCall(stat.Call)) mapped = CallStatement(stat);
            else if (s is IlMultiAssign multi && multi.Values.Count == 1 && IsReceiverCall(multi.Values[0])) mapped = OutCall(multi);
            else mapped = IlTyped.MapChildren(s, this);
            if (r == null && _changes != before)
            {
                r = new List<IlStat>();
                for (int j = 0; j < i; j++) r.Add(stats[j]);
            }
            if (r != null) r.Add(mapped);
        }
        return r != null ? r : stats;
    }

    // A call that has a receiver to check
    private static bool IsReceiverCall(IlExpr e)
    {
        return e is IlInvoke || e is IlDynCall;
    }

    // A call as a statement puts its temps in a block of statements
    private IlStat CallStatement(IlCallStat stat)
    {
        int changes = _changes;
        var before = new List<IlStat>();
        var call = CheckedCall(IlTyped.MapChildren(stat.Call, this), before);
        if (_changes == changes) return stat;
        if (before.Count == 0) return stat with { Call = call };
        before.Add(stat with { Call = call });
        return new IlDo(new IlBlock(before), stat.Origin);
    }

    // A call with out arguments: the call stays the one value of the multiple assignment (its targets take the out values)
    private IlStat OutCall(IlMultiAssign multi)
    {
        int changes = _changes;
        var targets = IlTyped.MapList(multi.Targets, this);
        var before = new List<IlStat>();
        var call = CheckedCall(IlTyped.MapChildren(multi.Values[0], this), before);
        if (_changes == changes) return multi;
        var values = new List<IlExpr>();
        values.Add(call);
        var mapped = multi with { Targets = targets, Values = values };
        if (before.Count == 0) return mapped;
        before.Add(mapped);
        return new IlDo(new IlBlock(before), multi.Origin);
    }

    private IlStat Write(IlAssign assign)
    {
        if (assign.Target is IlField direct && FollowsReference(direct.Recv.Ty)) return FieldWrite(assign, direct);
        int before = _changes;
        var target = Expr(assign.Target);
        var value = Expr(assign.Value);
        if (_changes == before) return assign;
        var mapped = assign with { Target = target, Value = value };
        if (IlTree.IsInert(value)) return mapped;
        // `o.S.X = v` takes the place of the struct o.S before v, so a null o is found before the value: the checked object goes to a temp first
        var holder = Holder(target);
        if (holder == null) return mapped;
        var stats = new List<IlStat>();
        stats.Add(new IlLocal("__tcs_recv", holder, holder.Ty, assign.Origin));
        stats.Add(mapped with { Target = WithHolder(target, Checked(new IlVar("__tcs_recv", holder.Ty, null))) });
        return new IlDo(new IlBlock(stats), assign.Origin);
    }

    // The checked object that holds the struct a place is inside (`o` of `o.S.X`), or null when the place is not inside an object
    private static IlNonNull? Holder(IlExpr place)
    {
        if (place is IlParen p) return Holder(p.E);
        if (!(place is IlField f)) return null;
        if (f.Recv is IlNonNull check) return check;
        return Holder(f.Recv);
    }

    private static IlExpr WithHolder(IlExpr place, IlExpr holder)
    {
        if (place is IlParen p) return p with { E = WithHolder(p.E, holder) };
        var f = (IlField)place;
        if (f.Recv is IlNonNull) return f with { Recv = holder };
        return f with { Recv = WithHolder(f.Recv, holder) };
    }

    // `o.F = v` evaluates o, then v, and finds a null o at the write
    private IlStat FieldWrite(IlAssign assign, IlField target)
    {
        int before = _changes;
        var recv = Expr(target.Recv);
        var value = Expr(assign.Value);
        if (!NeedsCheck(recv)) return _changes == before ? assign : assign with { Target = target with { Recv = recv }, Value = value };
        // Nothing can be seen between the check and a value that does nothing, so the check goes first
        if (IlTree.IsInert(value)) return assign with { Target = target with { Recv = Checked(recv) }, Value = value };
        var stats = new List<IlStat>();
        stats.Add(new IlLocal("__tcs_recv", recv, recv.Ty, assign.Origin));
        stats.Add(new IlLocal("__tcs_stored", value, target.Ty, assign.Origin));
        var place = target with { Recv = Checked(new IlVar("__tcs_recv", recv.Ty, null)) };
        stats.Add(new IlAssign(place, new IlVar("__tcs_stored", target.Ty, null), assign.Origin));
        return new IlDo(new IlBlock(stats), assign.Origin);
    }

    private IlExpr Checked(IlExpr e)
    {
        _changes++;
        return new IlNonNull(e, e.Ty, e.Origin);
    }
}
