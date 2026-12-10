using System.Collections.Generic;
using Tcs;

namespace TcsC;

/// <summary>式の operand の評価の順を、C の式になる前に一時の変数で固定する。
/// IL の operand は左から順に評価する。C は引数や演算子の両辺を評価する順を決めないので、何かをする operand がある式は、
/// それより前の operand を一時の変数に置いて IIFE の文の順にする。C の text に 2 回書く operand も、何かをするなら一時の変数に置く。
/// C の backend は式を描く入口でどの式もここに通すので、式を描く所は operand をそのまま並べてよく、順序のための一時の変数を自分では作らない。</summary>
public sealed class CSequence
{
    private int _serial;

    // The instance methods of structs, as callees ("S.M"): their first operand is a place, not a value
    private readonly Dictionary<string, bool> _placeCallees = new Dictionary<string, bool>();

    private readonly Dictionary<string, bool> _placeOwners = new Dictionary<string, bool>();

    public CSequence(ExportResult program)
    {
        foreach (var st in program.Structs)
        {
            foreach (var m in st.Methods)
            {
                if (m.IsStatic) continue;
                _placeCallees[st.Name + "." + m.Name] = true;
                _placeOwners[st.Name] = true;
            }
        }
    }

    /// <summary>e が値の operand を並べる式か。そういう式の operand の順は、この変換が固定する。
    /// 遅延して評価する operand を持つ式 (`&&`、`||`、`??`、三項、nullable の既定値) と、operand が場所である式 (struct の instance method の受け手)、
    /// 文の並びに展開する式 (table、with など) は入らない: それらは描く所が C の文の順にする。</summary>
    public bool Orders(IlExpr e)
    {
        // Most expressions are these: they have one operand or none
        if (e is IlVar || e is IlLit || e is IlField || e is IlNonNull) return false;
        if (e is IlBin bin) return bin.Op != IlBinOp.And && bin.Op != IlBinOp.Or && bin.Op != IlBinOp.Coalesce;
        if (e is IlCall || e is IlStaticCall) return _placeCallees.Count == 0 || !TakesPlace(e);
        return e is IlLiftedBin || e is IlIndex || e is IlHostCall || e is IlDynCall
            || e is IlInvoke || e is IlNewObj || e is IlNewArray;
    }

    /// <summary>e の operand を、C がどの順に評価しても同じ結果になるか: 何かをする operand があるなら、他の operand はどれも定数か、この変換が置いた一時の変数である。</summary>
    public static bool IsSequenced(IlExpr e)
    {
        // The common shapes are read in place: this runs for every expression, twice (the pass and the check of the emitter)
        if (e is IlBin bin) return Pair(bin.L, bin.R);
        if (e is IlIndex index) return Pair(index.Recv, index.Idx);
        if (e is IlLiftedBin lifted) return Pair(lifted.L, lifted.R);
        if (e is IlCall call) return Operands(null, call.Args);
        if (e is IlStaticCall stat) return Operands(null, stat.Args);
        if (e is IlInvoke invoke) return Operands(invoke.Recv, invoke.Args);
        if (e is IlDynCall dyn) return Operands(dyn.Callee, dyn.Args);
        if (e is IlNewObj created) return Operands(null, created.Args);
        if (e is IlHostCall host) return Operands(null, host.Args);
        return Operands(null, IlTyped.Children(e));
    }

    private static bool Pair(IlExpr a, IlExpr b)
    {
        if (!IlTree.IsInert(b)) return IsHeld(a);
        return IlTree.IsInert(a) || IsHeld(b);
    }

    private static bool Operands(IlExpr? first, List<IlExpr> rest)
    {
        // The last operand that does something
        int acting = -2;
        for (int i = rest.Count - 1; i >= 0 && acting == -2; i--)
        {
            if (!IlTree.IsInert(rest[i])) acting = i;
        }
        if (acting == -2 && first != null && !IlTree.IsInert(first)) acting = -1;
        if (acting == -2) return true;
        if (first != null && acting != -1 && !IsHeld(first)) return false;
        for (int i = 0; i < rest.Count; i++)
        {
            if (i != acting && !IsHeld(rest[i])) return false;
        }
        return true;
    }

    // A call of an instance method of a struct: its first operand is the place of the struct
    private bool TakesPlace(IlExpr e)
    {
        if (e is IlCall call) return _placeCallees.ContainsKey(call.Callee);
        return e is IlStaticCall s && _placeOwners.ContainsKey(s.Owner) && _placeCallees.ContainsKey(s.Owner + "." + s.Method);
    }

    /// <summary>C に描く式 e を、operand の順が固定された式にする。固定されていればそのまま返す。</summary>
    public IlExpr Enter(IlExpr e)
    {
        if (Orders(e)) return IsSequenced(e) ? e : InOrder(e);
        // `a ?? b` reads a twice in C (the test and the value)
        if (e is IlBin bin && bin.Op == IlBinOp.Coalesce)
            return IlTree.IsInert(bin.L) || bin.L.Ty == null ? e : Held(e, 0);
        // A type test reads its operand twice in C (null, then the type)
        if (e is IlIsType test && !IlTree.IsInert(test.E)) return Held(e, 0);
        return e;
    }

    /// <summary>out 引数つきの呼び出し call を、operand の順が固定された呼び出しにする。呼び出しは文の呼び出しのままなので、一時の変数は文の前 (before) に置く。
    /// 文が同じ block に行き先を宣言することがあるので、一時の変数は block の文で、それぞれ固有の名前を持つ。</summary>
    public IlExpr OutCall(IlExpr call, List<IlStat> before)
    {
        if (!Orders(call) || IsSequenced(call)) return call;
        return Sequenced(call, "__tcs_op" + (_serial++) + "_", before);
    }

    // The operands before the last one that does something go to temps, in order, and so does that one when a variable follows it:
    // what is left in the expression is one operand that does something among constants and temps, or nothing that does anything
    private static IlExpr InOrder(IlExpr e)
    {
        var stats = new List<IlStat>();
        return Iife(stats, Sequenced(e, "__tcs_op", stats));
    }

    private static IlExpr Sequenced(IlExpr e, string prefix, List<IlStat> stats)
    {
        var ops = IlTyped.Children(e);
        int acting = LastActing(ops);
        // The last one that does something stays in the expression when only constants follow it: the others are in temps by then
        bool last = true;
        for (int i = acting + 1; i < ops.Count; i++)
        {
            if (!IsConstant(ops[i])) last = false;
        }
        var held = new List<IlExpr>();
        for (int i = 0; i < ops.Count; i++)
        {
            if (i > acting || IsConstant(ops[i]) || (i == acting && last)) held.Add(ops[i]);
            else held.Add(Hold(ops[i], prefix + i, e.Origin, stats));
        }
        return IlTyped.WithChildren(e, held);
    }

    // The operand at index goes to a temp, so that the expression can name it more than once
    private static IlExpr Held(IlExpr e, int index)
    {
        var ops = IlTyped.Children(e);
        var stats = new List<IlStat>();
        ops[index] = Hold(ops[index], "__tcs_op" + index, e.Origin, stats);
        return Iife(stats, IlTyped.WithChildren(e, ops));
    }

    private static IlExpr Hold(IlExpr operand, string name, IlPos? origin, List<IlStat> stats)
    {
        stats.Add(new IlLocal(name, operand, operand.Ty, origin));
        return new IlVar(name, operand.Ty, null);
    }

    private static IlExpr Iife(List<IlStat> stats, IlExpr value)
    {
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
        if (e is IlVar v && v.Name.StartsWith("__tcs_op")) return true;
        return IsConstant(e);
    }

    // A value no statement changes. The null literal has no type of its own, so it cannot go to a temp
    private static bool IsConstant(IlExpr e)
    {
        if (e is IlParen p) return IsConstant(p.E);
        // The object a method runs on: nothing assigns it (the self of a struct is a value that a later operand may change)
        if (e is IlVar v && v.Name == "self" && v.Ty != null && v.Ty.Kind == IlTypeKind.Class) return true;
        return e is IlLit || e is IlClosure || e is IlMethodGroup || e.Ty == null;
    }
}
