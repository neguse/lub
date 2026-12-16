using System.Collections.Generic;

namespace Tcs;

// The arguments of one call while its method is chosen. Args are the arguments as written by the call, the creation or the constructor initializer;
// Recv is the receiver of an extension method called on it, which is the first argument. Ops has what each argument was bound to:
// a target-typed argument (a lambda, null, `default`, `new()`, `[...]`) is bound when its parameter is known, and until then is not bound (Operand.IsBound);
// of an `out` declaration only the type is known (null for `out var` and `out _`)
public sealed class ArgList
{
    public readonly List<ArgSyntax>? Args;
    public readonly ExprSyntax? Recv;
    public readonly List<Operand> Ops = new List<Operand>();
    // The arguments as bound before they were converted to their parameters, for a method that reads them as written (null: not kept)
    public List<Operand>? Raw;
    // The type arguments of the method chosen (inferred, or as written)
    public List<TypeSym>? TypeArgs;
    // The temporaries each argument made, as (argument, first, end) triples, in the order the arguments were bound (null: none made any)
    public List<int>? Temps;
    // When no method applies because a lambda's body has an error with the parameter types of every candidate: the delegate type each such lambda
    // is bound with, so that it reports what is wrong in it (Overloads.GuessLambdas). Null for none
    public TypeSym?[]? Guessed;

    // call is a CallSyntax, a NewSyntax or a CtorInitSyntax
    public ArgList(Syntax call, ExprSyntax? recv)
    {
        Args = Written(call);
        Recv = recv;
    }

    private static List<ArgSyntax>? Written(Syntax call)
    {
        if (call is CallSyntax c) return c.Args;
        if (call is NewSyntax n) return n.Args;
        if (call is CtorInitSyntax init) return init.Args;
        return null;
    }

    public int Count => CallBinder.ArgCount(Args) + (Recv != null ? 1 : 0);

    // What is written for argument i: an expression, or for `out` a DeclPatternSyntax or a DiscardPatternSyntax
    public Syntax Value(int i)
    {
        if (Recv == null) return Args![i].Value;
        return i == 0 ? Recv : Args![i - 1].Value;
    }

    // The argument as written (for the receiver of an extension method, the receiver)
    public Syntax At(int i)
    {
        if (Recv == null) return Args![i];
        return i == 0 ? Recv : Args![i - 1];
    }

    public bool Has(int i, int flag)
    {
        if (Recv == null) return (Args![i].Mods & flag) != 0;
        return i != 0 && (Args![i - 1].Mods & flag) != 0;
    }
}

// Overload resolution: which of the methods a name found a call means. It chooses only when one is better than every other for the arguments given,
// and reports the call when none applies or none is best. It binds nothing but the lambdas it tries (to know what they return), and converts nothing:
// the caller binds the arguments before, and converts them to the parameters of the method chosen after.
public sealed class Overloads
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    public Overloads(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // For each lambda argument whose body has an error of C# with the parameter types of every non-generic candidate that takes a delegate of its parameter count there,
    // the delegate type it is bound with to report that error (ArgList.Guessed): the first of the candidates its body has the fewest errors with (C# too picks one of those).
    // A lambda whose body is valid with one of them is not why no candidate applies, and gets none. Whether any lambda got one
    private bool GuessLambdas(List<Symbol> cands, ArgList args, TypeSym? recvType)
    {
        bool any = false;
        int n = args.Count;
        for (int i = 0; i < n; i++)
        {
            var k = args.Value(i);
            while (k is ParenSyntax paren) k = paren.Inner;
            if (!(k is LambdaSyntax lambda)) continue;
            TypeSym? guess = null;
            int fewest = int.MaxValue;
            foreach (var m in cands)
            {
                if (m.Kind != SymKind.Method && m.Kind != SymKind.Ctor || n > m.ParamCount || n < m.RequiredParamCount || m.TypeParams != null) continue;
                var p = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
                if (p.Kind != TypeKind.Delegate || p.Args!.Count != ExprBinder.ParamCount(lambda) || p.ContainsTypeParam()) continue;
                _b.Exprs.LambdaReturnFor(lambda, p, out int errors);
                if (errors == 0)
                {
                    guess = null;
                    break;
                }
                if (errors < fewest)
                {
                    fewest = errors;
                    guess = p;
                }
            }
            if (guess == null) continue;
            if (args.Guessed == null) args.Guessed = new TypeSym?[n];
            args.Guessed[i] = guess;
            any = true;
        }
        return any;
    }

    // Whether an argument is an expression whose type is not determined on its own (target-typed)
    public static bool IsTargetTyped(Syntax a)
    {
        if (a is LambdaSyntax || a is NullLiteralSyntax || a is CollectionExprSyntax) return true;
        if (a is DefaultSyntax d) return d.Type == null;
        if (a is NewSyntax n) return n.Type == null;
        if (a is ParenSyntax p) return IsTargetTyped(p.Inner);
        return false;
    }

    // Whether argument i can be passed to parameter type p. among: whether the call has other candidates to choose from, so that a lambda whose body has an error
    // with p's parameter types does not apply (as C# has it); a lone candidate is the call's method whatever the body has, as C# recovers with it, and the body reports its errors
    private bool ArgApplicable(ArgList args, int i, TypeSym p, bool isOut, bool among)
    {
        var a = args.Value(i);
        var op = args.Ops[i];
        if (isOut != args.Has(i, Mods.Out)) return false;
        if (isOut)
        {
            if (a is DiscardPatternSyntax) return true;
            return op.Type == null || op.Type.Canon == p.Canon || op.Type.IsError || p.ContainsTypeParam();
        }
        if (IsTargetTyped(a))
        {
            // IsTargetTyped looks through every pair of parentheses, so the kind is read the same way: this argument is not bound yet, and it has no type to fall back on
            var k = a;
            while (k is ParenSyntax paren) k = paren.Inner;
            if (k is LambdaSyntax lambda)
            {
                if (p.Kind == TypeKind.TypeParam) return true;
                if (p.Kind != TypeKind.Delegate || p.Args!.Count != ExprBinder.ParamCount(lambda)) return false;
                return _b.Exprs.LambdaFits(lambda, p, among);
            }
            if (k is NullLiteralSyntax) return p.IsNullable || p.Kind == TypeKind.TypeParam;
            if (k is CollectionExprSyntax) return p.Kind == TypeKind.List || p.Kind == TypeKind.Array || p.Kind == TypeKind.HashSet || p.Kind == TypeKind.TypeParam;
            if (k is DefaultSyntax) return true;
            if (k is NewSyntax) return p.Kind == TypeKind.Class || p.Kind == TypeKind.Struct || p.Kind == TypeKind.List || p.Kind == TypeKind.Dict || p.Kind == TypeKind.HashSet || p.Kind == TypeKind.Queue;
        }
        var t = op.Type;
        if (t.Kind == TypeKind.MethodGroup)
        {
            if (p.Kind == TypeKind.TypeParam) return true;
            if (p.Kind != TypeKind.Delegate) return false;
            var group = BinderState.Methods(op.E);
            return group == null || FindMethodForDelegate(group.Cands, p) != null || p.ContainsTypeParam();
        }
        if (p.ContainsTypeParam()) return true;
        return _b.Conv.ImplicitKind(op.Const, t, p) >= 0;
    }

    /// <summary>候補 cands のうち、引数 args の呼び出しが指す method: 当てはまる候補のうち、ほかのどれよりも良いもの。当てはまるものが無いか、最良が 1 つに決まらなければ、診断を出して null。explicitArgs は、書かれた型引数 (`M&lt;int&gt;(x)`)。選んだ method の型引数は args.TypeArgs。</summary>
    public Symbol? Choose(List<Symbol> cands, ArgList args, TypeSym? recvType, Syntax at, List<TypeSym>? explicitArgs)
    {
        int n = args.Count;
        var applicable = new List<Symbol>();
        var inferred = new List<List<TypeSym>?>();
        int takers = 0;
        foreach (var m in cands)
        {
            if ((m.Kind == SymKind.Method || m.Kind == SymKind.Ctor) && n <= m.ParamCount && n >= m.RequiredParamCount) takers++;
        }
        foreach (var m in cands)
        {
            if (m.Kind != SymKind.Method && m.Kind != SymKind.Ctor) continue;
            if (n > m.ParamCount || n < m.RequiredParamCount) continue;
            List<TypeSym>? margs = null;
            if (explicitArgs != null)
            {
                if (m.TypeParams == null || m.TypeParams.Count != explicitArgs.Count) continue;
                margs = explicitArgs;
            }
            else if (m.TypeParams != null || HasMethodTypeParam(m))
            {
                margs = InferTypeArgs(m, args, recvType);
                if (margs == null) continue;
            }
            bool ok = true;
            for (int i = 0; i < n; i++)
            {
                var p = m.Params![i];
                var pt = p.Type.Subst(recvType != null ? recvType.Args : null, margs);
                if (!ArgApplicable(args, i, pt, p.IsOut, takers > 1))
                {
                    ok = false;
                    break;
                }
            }
            if (!ok) continue;
            applicable.Add(m);
            inferred.Add(margs);
        }
        // An argument the parser kept nothing of leaves the call nothing to choose by, and that was reported (CallBinder.HasErrorArg)
        if (applicable.Count == 0 && CallBinder.HasErrorArg(args.Args)) return null;
        if (applicable.Count == 0)
        {
            // What a refused declaration gives the call is not in the symbol table: no method is chosen, and nothing is reported
            if (AppliesThroughRefused(cands, args, recvType)) return null;
            // A lambda whose body has an error with the parameters of every candidate is what makes none apply: it reports that error, and the call reports nothing more
            if (takers > 1 && GuessLambdas(cands, args, recvType)) return null;
            string name = cands.Count > 0 ? cands[0].Name : "?";
            if (cands.Count > 0 && cands[0].Kind == SymKind.Ctor) name = cands[0].Owner != null ? cands[0].Owner!.Name : "?";
            bool anyArity = false;
            foreach (var m in cands)
            {
                if (n <= m.ParamCount && n >= m.RequiredParamCount) anyArity = true;
            }
            // An overload of a built-in method that is not in the subset (it exists in .NET)
            string? bclOwner = cands.Count > 0 ? BclOverloadOwner(cands[0], args) : null;
            // Passing Dictionary Keys / Values to string.Join: if the element type cannot be stringified, report that diagnostic first
            var joinElem = cands.Count > 0 && cands[0].Builtin.StartsWith("String.Join") && n == 2 ? CollectionElement(args.Ops[1]) : null;
            if (joinElem != null && (joinElem.Kind == TypeKind.Class || joinElem.Kind == TypeKind.Struct || joinElem.Kind == TypeKind.Interface))
                _b.RefuseRow(Refusal.Syntax("UnsupportedToString(" + joinElem.FullDisplay() + ")", Reason.Semantic), args.Value(1));
            else if (bclOwner != null) _b.RefuseRow(Refusal.Api(bclOwner + "." + cands[0].Name, Reason.Runtime), at);
            else if (!anyArity) Error("CS1501", "No overload for method '" + name + "' takes " + n + " arguments", at);
            else Error("CS1503", "Argument type mismatch for '" + name + "'", at);
            return null;
        }
        int best = 0;
        for (int i = 1; i < applicable.Count; i++)
        {
            int cmp = Better(applicable[i], applicable[best], args, recvType, inferred[i], inferred[best]);
            if (cmp > 0) best = i;
        }
        // The candidate the tournament kept is the one to choose only when it is better than every other: otherwise no candidate is best, and none is chosen
        for (int i = 0; i < applicable.Count; i++)
        {
            if (i == best) continue;
            if (Better(applicable[best], applicable[i], args, recvType, inferred[best], inferred[i]) <= 0)
            {
                if (CallBinder.HasErrorArg(args.Args)) return null;
                Error("CS0121", "The call is ambiguous between the following methods or properties: '" + applicable[best].Name + "'", at);
                return null;
            }
        }
        var chosen = applicable[best];
        // A built-in call that passes a BCL value not in the subset (StringComparison.Ordinal, Comparer<T>.Default, etc.) is a different .NET overload
        if (AnyBclArg(args))
        {
            string? bclOwner = BclOverloadOwner(chosen, args);
            if (bclOwner != null) _b.RefuseRow(Refusal.Api(bclOwner + "." + chosen.Name, Reason.Runtime), at);
        }
        args.TypeArgs = inferred[best];
        return chosen;
    }

    // Whether a candidate can apply to the arguments through a declaration the subset refused: in the expanded form of its `params` parameter,
    // or with an argument that converts to its parameter only through a refused base or a conversion operator (TypeFacts.ConvertsThroughRefused)
    private static bool AppliesThroughRefused(List<Symbol> cands, ArgList args, TypeSym? recvType)
    {
        int n = args.Count;
        foreach (var m in cands)
        {
            if (m.Params == null) continue;
            foreach (var p in m.Params)
            {
                if (p.IsParams) return true;
            }
            if (n > m.ParamCount) continue;
            for (int i = 0; i < n; i++)
            {
                var a = args.Ops[i];
                if (a.IsBound && a.Type != null && TypeFacts.ConvertsThroughRefused(a.Type, m.Params[i].Type.Subst(recvType != null ? recvType.Args : null, null))) return true;
            }
        }
        return false;
    }

    // If the name of a built-in method (or a TinySystem.Linq extension method) exists in the .NET BCL, the display name of the type that declares it
    private string? BclOverloadOwner(Symbol m, ArgList args)
    {
        if (m.Builtin != "")
        {
            string? key = Builtins.BclKey(m.BuiltinOwner);
            if (key != null) return Builtins.BclMemberOwner(key, m.Name);
            return null;
        }
        // With using System.Linq, overloads missing from TinySystem.Linq belong to System.Linq.Enumerable
        if (m.IsExtension && _b.Scope != null && _b.Scope.Usings.Contains("System.Linq") && args.Count > 0)
        {
            var first = args.Ops[0];
            if (first.IsBound && first.Type != null && Lookup.IsSequence(first.Type)) return BclCatalog.MemberOwner("System.Linq.Enumerable", m.Name);
        }
        return null;
    }

    // Element type of Dictionary Keys / Values (null for anything else)
    private static TypeSym? CollectionElement(Operand e)
    {
        if (!e.IsBound || e.Type == null || e.Type.Args == null || e.Type.Args.Count < 2) return null;
        if (e.Type.Kind == TypeKind.KeyCollection) return e.Type.Args[0];
        if (e.Type.Kind == TypeKind.ValueCollection) return e.Type.Args[1];
        return null;
    }

    private static bool AnyBclArg(ArgList args)
    {
        for (int i = 0; i < args.Count; i++)
        {
            var a = args.Ops[i];
            if (a.IsBound && a.Type != null && a.Type.IsBcl) return true;
        }
        return false;
    }

    private static bool HasMethodTypeParam(Symbol m)
    {
        if (m.Params == null) return false;
        foreach (var p in m.Params)
        {
            if (ContainsMethodParam(p.Type)) return true;
        }
        return ContainsMethodParam(m.Type);
    }

    private static bool ContainsMethodParam(TypeSym t)
    {
        if (t.Kind == TypeKind.TypeParam) return t.IsMethodParam;
        if (t.Args != null)
        {
            foreach (var a in t.Args)
            {
                if (ContainsMethodParam(a)) return true;
            }
        }
        if (t.Ret != null) return ContainsMethodParam(t.Ret);
        return false;
    }

    // 1 if a is better than b, -1 if worse, 0 if undecided
    private int Better(Symbol a, Symbol b, ArgList args, TypeSym? recvType, List<TypeSym>? ia, List<TypeSym>? ib)
    {
        int n = args.Count;
        bool aBetter = false;
        bool bBetter = false;
        for (int i = 0; i < n; i++)
        {
            var pa = a.Params![i].Type.Subst(recvType != null ? recvType.Args : null, ia);
            var pb = b.Params![i].Type.Subst(recvType != null ? recvType.Args : null, ib);
            if (pa.Canon == pb.Canon) continue;
            int c = BetterConversion(args.Value(i), args.Ops[i].IsBound || args.Has(i, Mods.Out) ? args.Ops[i].Type : null, pa, pb);
            if (c > 0) aBetter = true;
            else if (c < 0) bBetter = true;
        }
        if (aBetter && !bBetter) return 1;
        if (bBetter && !aBetter) return -1;
        if (aBetter && bBetter) return 0;
        // Non-generic is better
        bool ag = ia != null;
        bool bg = ib != null;
        if (!ag && bg) return 1;
        if (ag && !bg) return -1;
        // The one whose declared parameter type is not a type argument is more specific (Pick(T) and Pick(string) in G<string>)
        int ta = 0;
        int tb = 0;
        for (int i = 0; i < n; i++)
        {
            if (a.Params![i].Type.ContainsTypeParam()) ta++;
            if (b.Params![i].Type.ContainsTypeParam()) tb++;
        }
        if (ta < tb) return 1;
        if (tb < ta) return -1;
        // Not using omitted arguments is better
        bool aDefaults = a.ParamCount > n;
        bool bDefaults = b.ParamCount > n;
        if (!aDefaults && bDefaults) return 1;
        if (aDefaults && !bDefaults) return -1;
        return 0;
    }

    // arg is the argument as written, and s its type when it is bound
    public int BetterConversion(Syntax arg, TypeSym? s, TypeSym t1, TypeSym t2)
    {
        if (s != null && !IsTargetTyped(arg))
        {
            if (s.Canon == t1.Canon) return 1;
            if (s.Canon == t2.Canon) return -1;
        }
        if (arg is LambdaSyntax lambda && t1.Kind == TypeKind.Delegate && t2.Kind == TypeKind.Delegate)
        {
            // A delegate that returns a value is better than one that returns nothing. Inferred lambda return type X: Func<.., X> is better; otherwise the better conversion between the return types
            if (t1.Ret == null || t2.Ret == null || t1.Ret.Canon == t2.Ret.Canon) return 0;
            if (t2.Ret.Kind == TypeKind.Void) return 1;
            if (t1.Ret.Kind == TypeKind.Void) return -1;
            var x = _b.Exprs.LambdaReturnFor(lambda, t1, out _);
            if (x != null)
            {
                bool s1 = x.Canon == t1.Ret.Canon;
                bool s2 = x.Canon == t2.Ret.Canon;
                if (s1 && !s2) return 1;
                if (s2 && !s1) return -1;
            }
            bool r12 = _b.Conv.IsImplicitlyConvertible(t1.Ret, t2.Ret);
            bool r21 = _b.Conv.IsImplicitlyConvertible(t2.Ret, t1.Ret);
            if (r12 && !r21) return 1;
            if (r21 && !r12) return -1;
            return 0;
        }
        bool t1to2 = _b.Conv.IsImplicitlyConvertible(t1, t2);
        bool t2to1 = _b.Conv.IsImplicitlyConvertible(t2, t1);
        if (t1to2 && !t2to1) return 1;
        if (t2to1 && !t1to2) return -1;
        return 0;
    }

    // Maximum index + 1 of the method type arguments appearing in the type (at least at)
    private static int MethodParamCount(TypeSym t, int at)
    {
        if (t.Kind == TypeKind.TypeParam && t.IsMethodParam && t.Index + 1 > at) at = t.Index + 1;
        if (t.Args != null)
        {
            foreach (var a in t.Args) at = MethodParamCount(a, at);
        }
        if (t.Ret != null) at = MethodParamCount(t.Ret, at);
        return at;
    }

    // Infer method type arguments from the arguments. null if they cannot be inferred
    private List<TypeSym>? InferTypeArgs(Symbol m, ArgList args, TypeSym? recvType)
    {
        int count = m.TypeParams != null ? m.TypeParams.Count : 1;
        if (m.TypeParams == null)
        {
            // Built-in generic methods (string.Join<T>, <TKey, TValue> of TinySystem.Dict): number of type arguments in the parameters and return value
            count = MethodParamCount(m.Type, 0);
            if (m.Params != null)
            {
                foreach (var p in m.Params) count = MethodParamCount(p.Type, count);
            }
            if (count == 0) count = 1;
        }
        var result = new List<TypeSym?>();
        for (int i = 0; i < count; i++) result.Add(null);
        int n = args.Count;
        // Phase 1: arguments other than lambdas
        for (int i = 0; i < n && i < m.ParamCount; i++)
        {
            var a = args.Value(i);
            var op = args.Ops[i];
            if (IsTargetTyped(a) || op.Type == null) continue;
            if (args.Has(i, Mods.Out)) continue;
            var pt = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
            Unify(pt, op.Type, result);
        }
        // Phase 2: return types of lambdas and method groups
        for (int i = 0; i < n && i < m.ParamCount; i++)
        {
            var a = args.Value(i);
            var op = args.Ops[i];
            var group = op.IsBound ? BinderState.Methods(op.E) : null;
            if (group != null && op.Type.Kind == TypeKind.MethodGroup)
            {
                var mpt = m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null);
                if (mpt.Kind != TypeKind.Delegate || mpt.Ret == null || !ContainsMethodParam(mpt.Ret)) continue;
                var ps2 = new List<TypeSym>();
                bool ready2 = true;
                foreach (var pa in mpt.Args!)
                {
                    var s2 = SubstPartial(pa, result);
                    if (s2 == null)
                    {
                        ready2 = false;
                        break;
                    }
                    ps2.Add(s2);
                }
                if (!ready2) continue;
                foreach (var cm in group.Cands)
                {
                    if (cm.ParamCount != ps2.Count || cm.TypeParams != null) continue;
                    bool same = true;
                    for (int k = 0; k < ps2.Count; k++)
                    {
                        if (cm.Params![k].Type.Canon != ps2[k].Canon) same = false;
                    }
                    if (!same) continue;
                    Unify(mpt.Ret, cm.Type, result);
                    break;
                }
                continue;
            }
            if (a is LambdaSyntax lambda) InferFromLambda(lambda, m.Params![i].Type.Subst(recvType != null ? recvType.Args : null, null), result);
        }
        var final = new List<TypeSym>();
        foreach (var r in result)
        {
            if (r == null) return null;
            final.Add(r);
        }
        return final;
    }

    // Infers from what the lambda given for a parameter of type pt returns, once the types of its parameters are fixed
    private void InferFromLambda(LambdaSyntax lambda, TypeSym pt, List<TypeSym?> result)
    {
        if (pt.Kind != TypeKind.Delegate || pt.Ret == null) return;
        if (!ContainsMethodParam(pt.Ret)) return;
        // Whether the parameter types are fixed
        bool ready = true;
        var ps = new List<TypeSym>();
        foreach (var pa in pt.Args!)
        {
            var s = SubstPartial(pa, result);
            if (s == null)
            {
                ready = false;
                break;
            }
            ps.Add(s);
        }
        if (!ready || ps.Count != ExprBinder.ParamCount(lambda)) return;
        var retType = _b.Exprs.InferLambdaReturn(lambda, ps, out _);
        if (retType != null) Unify(pt.Ret, retType, result);
    }

    private static TypeSym? SubstPartial(TypeSym t, List<TypeSym?> inferred)
    {
        if (t.Kind == TypeKind.TypeParam && t.IsMethodParam)
        {
            if (t.Index < inferred.Count) return inferred[t.Index];
            return null;
        }
        if (!ContainsMethodParam(t)) return t;
        var args = new List<TypeSym>();
        foreach (var r in inferred)
        {
            if (r == null) return null;
            args.Add(r);
        }
        return t.Subst(null, args);
    }

    private static void Unify(TypeSym p, TypeSym a, List<TypeSym?> result)
    {
        if (p.Kind == TypeKind.TypeParam && p.IsMethodParam)
        {
            if (p.Index < result.Count && result[p.Index] == null && a.Kind != TypeKind.Null) result[p.Index] = a;
            return;
        }
        if (p.Args != null && a.Args != null && p.Kind == a.Kind && p.Args.Count == a.Args.Count)
        {
            for (int i = 0; i < p.Args.Count; i++) Unify(p.Args[i], a.Args[i], result);
        }
        if (p.Ret != null && a.Ret != null) Unify(p.Ret, a.Ret, result);
    }

    // ---- Extension methods ----

    /// <summary>extension method の候補 cands のうち、今の scope から見え、receiver の型 recv を受けるもの (C# が探す順で最初に見つかる組)。</summary>
    public List<Symbol> VisibleExtensions(List<Symbol> cands, TypeSym? recv)
    {
        var visible = new List<Symbol>();
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace)) visible.Add(c);
        }
        return InnermostExtensions(visible, recv);
    }

    public bool AnyVisibleExtension(List<Symbol> cands)
    {
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace)) return true;
        }
        return false;
    }

    // Whether the extension method's first parameter accepts a receiver of type recv. A first parameter with a type parameter accepts any receiver
    private bool ExtensionAccepts(Symbol ext, TypeSym recv)
    {
        if (ext.Params == null || ext.Params.Count == 0) return false;
        var pt = ext.Params[0].Type;
        return pt.ContainsTypeParam() || _b.Conv.IsImplicitlyConvertible(recv, pt);
    }

    public bool AnyExtensionAccepts(List<Symbol> cands, TypeSym recv)
    {
        foreach (var c in cands)
        {
            if (c.Owner != null && IsNamespaceVisible(c.Owner.Namespace) && ExtensionAccepts(c, recv)) return true;
        }
        return false;
    }

    // C# searches extension methods from the innermost namespace scope outward, and stops at the first set that has a candidate accepting the receiver.
    // Within one scope, it looks first at the set of types declared in that namespace, then at the set of types imported by the usings written in that namespace.
    // Arguments other than the receiver are not checked, so when the inner set's candidates do not match the arguments, it is an error (where C# would move outward)
    private List<Symbol> InnermostExtensions(List<Symbol> visible, TypeSym? recv)
    {
        if (visible.Count < 2 || recv == null) return visible;
        string level = _b.Scope!.Namespace;
        while (true)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var group = new List<Symbol>();
                bool accepts = false;
                foreach (var c in visible)
                {
                    string ns = c.Owner!.Namespace;
                    if (pass == 0 ? ns != level : !ImportedAt(ns, level)) continue;
                    group.Add(c);
                    if (ExtensionAccepts(c, recv)) accepts = true;
                }
                if (accepts) return group;
            }
            if (level == "") break;
            level = TypeNames.ParentNamespace(level);
        }
        return visible;
    }

    // Whether a using written in the namespace at level (the compilation unit is "") imports ns
    private bool ImportedAt(string ns, string level)
    {
        var levels = _b.Scope!.UsingLevels;
        for (int i = 0; i < _b.Scope.Usings.Count; i++)
        {
            string at = levels != null && i < levels.Count ? levels[i] : "";
            if (at == level && _b.Scope.Usings[i] == ns) return true;
        }
        return false;
    }

    private bool IsNamespaceVisible(string ns)
    {
        if (ns == "") return true;
        string cur = _b.Scope!.Namespace;
        while (true)
        {
            if (cur == ns) return true;
            if (cur == "") break;
            cur = TypeNames.ParentNamespace(cur);
        }
        foreach (var u in _b.Scope.Usings)
        {
            if (u == ns) return true;
        }
        return false;
    }

    // ---- Function values and operators ----

    // Method matching a delegate signature (same parameter types; return value the same or a reference conversion)
    public Symbol? FindMethodForDelegate(List<Symbol> cands, TypeSym del) => MethodForDelegate(cands, del, false);

    /// <summary>cands のうち、delegate の型 del の parameter を、参照の変換で受け取る parameter を持つ method (C# の method group の variance)。subset はこの変換を持たない。</summary>
    public Symbol? FindMethodForDelegateByVariance(List<Symbol> cands, TypeSym del) => MethodForDelegate(cands, del, true);

    // variance: a parameter of the method can take the delegate's by an implicit reference conversion
    private Symbol? MethodForDelegate(List<Symbol> cands, TypeSym del, bool variance)
    {
        foreach (var m in cands)
        {
            if (m.ParamCount != del.Args!.Count || m.TypeParams != null) continue;
            bool ok = true;
            for (int i = 0; i < m.ParamCount; i++)
            {
                var p = m.Params![i].Type;
                var d = del.Args[i];
                bool fits = p.Canon == d.Canon || variance && p.IsReferenceLike && d.IsReferenceLike && _b.Conv.IsImplicitlyConvertible(d, p);
                if (!fits || m.Params[i].IsOut) ok = false;
            }
            if (!ok) continue;
            if (m.Type.Canon != del.Ret!.Canon && !(del.Ret!.Kind == TypeKind.Void) && !(m.Type.IsReferenceLike && _b.Conv.IsImplicitlyConvertible(m.Type, del.Ret))) continue;
            return m;
        }
        return null;
    }

    // Type arguments of the type of the operator chosen by UserOperator
    public List<TypeSym>? OperatorOwnerArgs;

    /// <summary>型 lt と rt の operand に当てはまる、program が宣言する二項 operator name (両方の型の候補) のうち、ほかのどれよりも変換が良いもの。
    /// 当てはまるものが無ければ null。当てはまるものがあって最良が 1 つに決まらなければ、at に CS0034 を出し、ambiguous にして null。a、b は operand の構文、op は書いた operator。</summary>
    public Symbol? UserOperator(string name, string op, ExprSyntax a, Operand x, ExprSyntax b, Operand y, TypeSym lt, TypeSym rt, Syntax at, out bool ambiguous)
    {
        var cands = new List<Symbol>();
        AddOperatorCands(lt, name, cands);
        if (rt.Decl != lt.Decl) AddOperatorCands(rt, name, cands);
        var applicable = new List<Symbol>();
        var owners = new List<List<TypeSym>?>();
        foreach (var c in cands)
        {
            if (c.ParamCount != 2) continue;
            // For operators of a generic type, substitute the type's type arguments into the parameters
            var ownerArgs = c.Owner == lt.Decl ? lt.Args : c.Owner == rt.Decl ? rt.Args : null;
            if (_b.Conv.ImplicitKind(x.Const, lt, c.Params![0].Type.Subst(ownerArgs, null)) < 0 || _b.Conv.ImplicitKind(y.Const, rt, c.Params[1].Type.Subst(ownerArgs, null)) < 0) continue;
            applicable.Add(c);
            owners.Add(ownerArgs);
        }
        var operands = new List<ExprSyntax> { a, b };
        var types = new List<TypeSym> { x.Type, y.Type };
        int best = BestOperator(applicable, owners, operands, types);
        ambiguous = best < 0 && applicable.Count > 0;
        if (ambiguous) Error("CS0034", "Operator '" + op + "' is ambiguous on operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", at);
        OperatorOwnerArgs = best >= 0 ? owners[best] : null;
        return best >= 0 ? applicable[best] : null;
    }

    /// <summary>型 t の operand に当てはまる、t が宣言する単項 operator name のうち、ほかのどれよりも変換が良いもの。
    /// 当てはまるものが無ければ null。最良が 1 つに決まらなければ、at に CS0035 を出し、ambiguous にして null。</summary>
    public Symbol? UserUnaryOperator(string name, string op, ExprSyntax a, Operand x, TypeSym t, Syntax at, out bool ambiguous)
    {
        var cands = new List<Symbol>();
        AddOperatorCands(t, name, cands);
        var applicable = new List<Symbol>();
        var owners = new List<List<TypeSym>?>();
        foreach (var c in cands)
        {
            if (c.ParamCount != 1 || _b.Conv.ImplicitKind(x.Const, t, c.Params![0].Type.Subst(t.Args, null)) < 0) continue;
            applicable.Add(c);
            owners.Add(t.Args);
        }
        int best = BestOperator(applicable, owners, new List<ExprSyntax> { a }, new List<TypeSym> { x.Type });
        ambiguous = best < 0 && applicable.Count > 0;
        if (ambiguous) Error("CS0035", "Operator '" + op + "' is ambiguous on an operand of type '" + t.Display() + "'", at);
        return best >= 0 ? applicable[best] : null;
    }

    // The index of the operator of applicable whose parameters take the operands better than every other operator's (-1 if there is none):
    // better for some operand and worse for none. owners are the type arguments each operator's parameters are read with
    private int BestOperator(List<Symbol> applicable, List<List<TypeSym>?> owners, List<ExprSyntax> operands, List<TypeSym> types)
    {
        for (int i = 0; i < applicable.Count; i++)
        {
            bool best = true;
            for (int j = 0; j < applicable.Count && best; j++)
            {
                if (j == i) continue;
                bool better = false;
                for (int k = 0; k < operands.Count; k++)
                {
                    var pi = applicable[i].Params![k].Type.Subst(owners[i], null);
                    var pj = applicable[j].Params![k].Type.Subst(owners[j], null);
                    if (pi.Canon == pj.Canon) continue;
                    int c = BetterConversion(operands[k], types[k], pi, pj);
                    if (c < 0) best = false;
                    if (c > 0) better = true;
                }
                if (!better) best = false;
            }
            if (best) return i;
        }
        return -1;
    }

    private static void AddOperatorCands(TypeSym t, string name, List<Symbol> into)
    {
        if (t.Decl == null) return;
        var list = t.Decl.Lookup(name);
        if (list == null) return;
        foreach (var m in list) into.Add(m);
    }
}
