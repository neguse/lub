using System.Collections.Generic;

namespace Tcs;

/// <summary>参照を辿る操作の受け手に null の検査 (IlNonNull) を置く。検査をいつするかは C# の順序に従う: field の読みは受け手を読んだ直後、field への代入は値を評価した後。
/// 検査が値の評価の後に来るときは、受け手と値を一時の変数に置いて、その順序を IL に書く。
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

    /// <summary>受け手 e を辿る前に検査が要るか: 参照 (class) の値で、null にならないと分かる式ではない。</summary>
    public static bool NeedsCheck(IlExpr e)
    {
        return FollowsReference(e.Ty) && !CannotBeNull(e);
    }

    // A value whose fields are behind a reference
    private static bool FollowsReference(IlType? t)
    {
        if (t == null) return false;
        if (t.Kind == IlTypeKind.Nullable && !t.IsNullableValue) t = t.Elem;
        return t.Kind == IlTypeKind.Class;
    }

    // An expression whose value is never null: a checked one, a new object, and the receiver of the running method
    private static bool CannotBeNull(IlExpr e)
    {
        if (e is IlNonNull || e is IlNewObj) return true;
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
        return mapped;
    }

    public List<IlStat> Stats(List<IlStat> stats)
    {
        List<IlStat>? r = null;
        for (int i = 0; i < stats.Count; i++)
        {
            int before = _changes;
            var s = stats[i];
            IlStat mapped = s is IlAssign assign ? Write(assign) : IlTyped.MapChildren(s, this);
            if (r == null && _changes != before)
            {
                r = new List<IlStat>();
                for (int j = 0; j < i; j++) r.Add(stats[j]);
            }
            if (r != null) r.Add(mapped);
        }
        return r != null ? r : stats;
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
