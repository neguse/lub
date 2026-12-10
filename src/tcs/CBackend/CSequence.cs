using System.Collections.Generic;
using Tcs;

namespace TcsC;

/// <summary>式の operand の評価の順を、C の式になる前に一時の変数で固定する。
/// IL の operand は左から順に評価する。C は引数や演算子の両辺を評価する順を決めないので、何かをする operand がある式は、
/// それより前の operand を一時の変数に置いて IIFE の文の順にする。C の text に 2 回書く operand も、何かをするなら一時の変数に置く。
/// 式を描く所は operand をそのまま並べてよく、順序のための一時の変数を自分では作らない。</summary>
public sealed class CSequence : IlMap
{
    private int _changes;

    public int Changes()
    {
        return _changes;
    }

    public static void Apply(ExportResult program)
    {
        IlProgram.Map(program, new CSequence());
    }

    /// <summary>e の operand を、C がどの順に評価しても同じ結果になるか: 何かをする operand があるなら、他の operand はどれも定数か、この変換が置いた一時の変数である。</summary>
    public static bool IsSequenced(IlExpr e)
    {
        var ops = IlTyped.Children(e);
        int acting = LastActing(ops);
        if (acting < 0) return true;
        for (int i = 0; i < ops.Count; i++)
        {
            if (i != acting && !IsHeld(ops[i])) return false;
        }
        return true;
    }

    public IlExpr Expr(IlExpr e)
    {
        if (e is IlVar || e is IlLit || e is IlStaticField) return e;
        var mapped = IlTyped.MapChildren(e, this);
        if (mapped is IlBin bin)
        {
            // `a ?? b` reads a twice in C (the test and the value)
            if (bin.Op == IlBinOp.Coalesce) return IlTree.IsInert(bin.L) || bin.L.Ty == null ? mapped : Held(mapped, 0);
            // `&&` and `||` evaluate the right side only after the left, in C as in C#
            if (bin.Op == IlBinOp.And || bin.Op == IlBinOp.Or) return mapped;
            return InOrder(mapped);
        }
        if (mapped is IlLiftedBin) return InOrder(mapped);
        // A reference comparison is written as the C `==` of its two operands
        if (mapped is IlCall call && call.Callee == "__tcs_refeq") return InOrder(mapped);
        // A type test reads its operand twice in C (null, then the type)
        if (mapped is IlIsType test && !IlTree.IsInert(test.E)) return Held(mapped, 0);
        return mapped;
    }

    public List<IlStat> Stats(List<IlStat> stats)
    {
        List<IlStat>? r = null;
        for (int i = 0; i < stats.Count; i++)
        {
            int before = _changes;
            var mapped = IlTyped.MapChildren(stats[i], this);
            if (r == null && _changes != before)
            {
                r = new List<IlStat>();
                for (int j = 0; j < i; j++) r.Add(stats[j]);
            }
            if (r != null) r.Add(mapped);
        }
        return r != null ? r : stats;
    }

    // The operands before the last one that does something go to temps, in order, and so does that one when a variable follows it:
    // what is left in the expression is one operand that does something among constants and temps, or nothing that does anything
    private IlExpr InOrder(IlExpr e)
    {
        if (IsSequenced(e)) return e;
        var ops = IlTyped.Children(e);
        int acting = LastActing(ops);
        // The last one that does something stays in the expression when only constants follow it: the others are in temps by then
        bool last = true;
        for (int i = acting + 1; i < ops.Count; i++)
        {
            if (!IsConstant(ops[i])) last = false;
        }
        var stats = new List<IlStat>();
        var held = new List<IlExpr>();
        for (int i = 0; i < ops.Count; i++)
        {
            if (i > acting || IsConstant(ops[i]) || (i == acting && last)) held.Add(ops[i]);
            else held.Add(Hold(ops[i], i, e.Origin, stats));
        }
        return Iife(stats, IlTyped.WithChildren(e, held));
    }

    // The operand at index goes to a temp, so that the expression can name it more than once
    private IlExpr Held(IlExpr e, int index)
    {
        var ops = IlTyped.Children(e);
        var stats = new List<IlStat>();
        ops[index] = Hold(ops[index], index, e.Origin, stats);
        return Iife(stats, IlTyped.WithChildren(e, ops));
    }

    private static IlExpr Hold(IlExpr operand, int index, IlPos? origin, List<IlStat> stats)
    {
        string name = "__tcs_op" + index;
        stats.Add(new IlLocal(name, operand, operand.Ty, origin));
        return new IlVar(name, operand.Ty, null);
    }

    private IlExpr Iife(List<IlStat> stats, IlExpr value)
    {
        _changes++;
        stats.Add(new IlReturn(value, value.Origin));
        return new IlIife(stats, value.Ty, value.Origin);
    }

    private static int LastActing(List<IlExpr> ops)
    {
        int last = -1;
        for (int i = 0; i < ops.Count; i++)
        {
            if (!IlTree.IsInert(ops[i])) last = i;
        }
        return last;
    }

    // A constant, or a temp of this pass (nothing writes one after its declaration)
    private static bool IsHeld(IlExpr e)
    {
        if (e is IlParen p) return IsHeld(p.E);
        if (e is IlVar v) return v.Name.StartsWith("__tcs_op");
        return IsConstant(e);
    }

    // A value no statement changes. The null literal has no type of its own, so it cannot go to a temp
    private static bool IsConstant(IlExpr e)
    {
        if (e is IlParen p) return IsConstant(p.E);
        return e is IlLit || e is IlClosure || e is IlMethodGroup || e.Ty == null;
    }
}
