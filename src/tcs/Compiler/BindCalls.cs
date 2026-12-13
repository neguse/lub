using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// Calls. The callee is bound (the methods a name finds, or a function value), the arguments are bound, Overloads chooses the method, and the arguments are converted
// to its parameters. The call is then the node of what the method is: a method of the program (BoundCall), of the host, of a built-in type (BoundBuiltinCall,
// or the node of what the built-in does: the text of a value, a conversion), or a function value (BoundInvoke). `nameof` and `with` are written as calls and bound here.
public sealed class CallBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly Declarer _d;

    public CallBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _d = b.D;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    private Operand No(string what, TypeSym type, IlPos origin)
    {
        _b.Refuse(what);
        return new Operand(new BoundBad(type, origin), type, null);
    }

    public Operand Call(Node e, IlPos origin, int mark)
    {
        if (e.Text == "with") return With(e, origin, mark);
        if (IsNameofOperator(e)) return Nameof(e, origin, mark);
        var callee = e.A!;
        int recvTemps = _b.Temps.Count;
        Operand calleeOp;
        if (callee.Kind == NodeKind.Member && callee.Text == "Invoke" && callee.List == null)
        {
            // d.Invoke(x) and d?.Invoke(x) are delegate invocations
            var target = _b.Exprs.BindOpen(callee.A!, null);
            if (target.Type.Kind == TypeKind.Delegate) return Invoke(e, callee.A!, target, callee.Value == 1, origin, mark);
            // Invoke is a member of something else, named on the receiver that is bound
            calleeOp = _b.Access.MemberOn(callee, target, false, _c.Diags.Items.Count, BinderState.Origin(callee));
        }
        else calleeOp = _b.Exprs.BindOpen(callee, null);
        // list.Count(pred): for a member that cannot be called (a property), look for an extension method
        if (callee.Kind == NodeKind.Member && (_b.Access.Last.Kind == RefKind.Field || _b.Access.Last.Kind == RefKind.Property) && !(calleeOp.E is BoundMethods) && calleeOp.Type.Kind != TypeKind.Delegate
            && _c.Extensions.TryGetValue(callee.Text, out var extCands))
        {
            var chain = BinderState.Chain(calleeOp.E);
            var on = _b.Access.LastRecv;
            if (chain != null)
            {
                chain.Inner = on.E;
                chain.InnerType = on.Type;
            }
            calleeOp = new Operand(new BoundMethods(callee, chain != null ? chain : on.E, on.Type, extCands, true, TypeSym.MethodGroupType, calleeOp.E.Origin), TypeSym.MethodGroupType, null);
        }
        var ct = calleeOp.Type;
        if (calleeOp.E is BoundMethods group) return MethodCall(e, group, recvTemps, origin, mark);
        if (ct.Kind == TypeKind.Delegate) return Invoke(e, callee, calleeOp, false, origin, mark);
        if (calleeOp.E is BoundNamespace) Error("CS0234", "The type or namespace name '" + callee.Text + "' does not exist in the namespace", callee);
        else if (!ct.IsError) Error("CS0149", "Method name expected", callee);
        if (e.List != null)
        {
            foreach (var a in e.List)
            {
                if (a.A != null && a.A.Kind != NodeKind.PatDecl && a.A.Kind != NodeKind.PatDiscard) _b.Exprs.Synthesize(a.A);
            }
        }
        if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, null, null, null, TypeSym.ErrorType);
        return _b.Bad(TypeSym.ErrorType, origin);
    }

    // A call of one of the methods a name found
    private Operand MethodCall(Node e, BoundMethods group, int recvTemps, IlPos origin, int mark)
    {
        var callee = e.A!;
        Node? receiver = callee.Kind == NodeKind.Member ? callee.A : null;
        var chain = BinderState.Chain(group.Recv);
        TypeSym? recvType = receiver != null ? group.RecvType : null;
        // The receiver as a value: inside a chain, what the chain holds
        Operand recvOp = new Operand();
        if (receiver != null) recvOp = new Operand(chain != null ? chain.Inner : group.Recv!, group.RecvType!, null);
        bool isExt = group.Extension;
        bool typeReceiver = group.Recv is BoundTypeName;
        var cands = group.Cands;
        var explicitArgs = callee.List != null ? _b.Lookup.TypeArgsOf(callee) : null;
        int argTemps = _b.Temps.Count;
        Symbol? m;
        ArgList args;
        if (isExt)
        {
            args = new ArgList(e, receiver!);
            m = ResolveExtension(cands, args, recvOp, callee, explicitArgs);
        }
        else
        {
            int diagMark = _c.Diags.Items.Count;
            int foundMark = _b.Checks.Mark();
            int mainMark = _b.Checks.MainMark();
            int refused = _b.Refused != null ? _b.Refused.Count : 0;
            bool refusedHere = _b.RefusedHere;
            args = new ArgList(e, null);
            m = Resolve(cands, args, recvType, callee, explicitArgs);
            // Enum.ToString formats are only the constants "G" / "F" / "D" (lowercase too)
            if (m != null && m.Builtin == "Enum.ToStringFormat" && !IsEnumFormatConstant(args.Ops[0]))
                _c.Refuse(Refusal.Api("System.Enum.ToString", Reason.Runtime), receiver != null ? receiver : e);
            // Numeric ToString(format) accepts only constant standard formats (same as interpolation formats)
            else if (m != null && (m.Builtin == "Float.ToStringFormat" || m.Builtin == "Int.ToStringFormat") && !IsNumberFormatConstant(args.Ops[0], m.Builtin == "Float.ToStringFormat"))
                _c.Refuse(Refusal.Api((m.Builtin == "Float.ToStringFormat" ? "float" : "int") + ".ToString", Reason.Runtime), receiver != null ? receiver : e);
            // If no instance method applies, look for extension methods (C# §12.8.10.3)
            if (m == null && receiver != null && !typeReceiver && callee.Kind == NodeKind.Member && callee.Value != 1
                && _c.Extensions.TryGetValue(callee.Text, out var fallback) && _b.Overloads.AnyVisibleExtension(fallback))
            {
                _c.Diags.Truncate(diagMark);
                // The arguments are bound again: what the first binding noted about them, made and refused goes with its diagnostics
                _b.Checks.Truncate(foundMark, mainMark);
                _b.DropTemps(argTemps);
                if (_b.Refused != null)
                {
                    while (_b.Refused.Count > refused) _b.Refused.RemoveAt(_b.Refused.Count - 1);
                }
                _b.RefusedHere = refusedHere;
                args = new ArgList(e, receiver);
                m = ResolveExtension(fallback, args, recvOp, callee, explicitArgs);
                isExt = true;
            }
        }
        if (m == null)
        {
            if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, null, null, null, TypeSym.ErrorType);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        _b.UseOfHost(e, m, null, 0);
        if (m.Owner != null && !m.IsStatic && receiver == null && _b.Static && !isExt)
        {
            Error("CS0120", "An object reference is required for the non-static field, method, or property '" + m.Owner.Name + "." + m.Name + "'", callee);
        }
        else if (m.Owner != null && !m.IsStatic && receiver == null && !isExt) _b.Lookup.CheckThisInLambda(callee);
        if (receiver != null && typeReceiver && !m.IsStatic && !isExt)
        {
            Error("CS0120", "An object reference is required for the non-static field, method, or property '" + m.Name + "'", callee);
        }
        if (receiver != null && !typeReceiver && m.IsStatic && m.Builtin == "" && !isExt)
        {
            Error("CS0176", "Member '" + m.Name + "' cannot be accessed with an instance reference; qualify it with a type name instead", callee);
        }
        var ret = m.Type;
        ret = ret.Subst(recvType != null ? recvType.Args : null, args.TypeArgs);
        if (m.Builtin == "Delegate.Invoke" && recvType != null) ret = recvType.Ret!;
        Operand built;
        bool recvFirst = true;
        if (m.Builtin != "") built = BuiltinCall(e, m, args, isExt, receiver, recvOp, typeReceiver, ret, origin);
        else
        {
            built = UserCall(e, m, args, isExt, receiver, recvOp, typeReceiver, ret, origin);
            recvFirst = false;
        }
        OrderTemps(args, recvTemps, argTemps, recvFirst);
        if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, m, args, receiver != null ? recvOp.Type : null, ret);
        return chain != null ? _b.Access.Continue(chain, built) : built;
    }

    // The temporaries of a call are numbered in the order its parts are evaluated: the arguments as they are written, and the receiver before them
    // (recvFirst) or after. The receiver made those of [recv, first), and the arguments those from first on, in the order they were bound
    private void OrderTemps(ArgList args, int recv, int first, bool recvFirst)
    {
        if (args.Temps == null) return;
        if (recvFirst || first == recv)
        {
            _b.OrderTemps(args.Temps);
            return;
        }
        args.Temps.Add(args.Count + 1);
        args.Temps.Add(recv);
        args.Temps.Add(first);
        _b.OrderTemps(args.Temps);
    }

    private static bool IsNumberFormatConstant(Operand arg, bool isFloat)
    {
        if (arg.Const == null || arg.Const.Kind != ConstKind.String) return false;
        return arg.Const.S == "" || Constants.IsSupportedNumberFormat(arg.Const.S, isFloat);
    }

    private static bool IsEnumFormatConstant(Operand arg)
    {
        if (arg.Const == null || arg.Const.Kind != ConstKind.String) return false;
        string f = arg.Const.S;
        return f == "G" || f == "g" || f == "F" || f == "f" || f == "D" || f == "d";
    }

    // ---- nameof ----

    // nameof is not a keyword, so nameof(x) is also a call of the simple name nameof.
    // It is the nameof operator only when it has one plain argument and the name, looked up as invoked, finds nothing (C# §12.8.23).
    // A verbatim @nameof is never the operator: @ makes it an identifier with no contextual meaning (§6.4.3).
    // A lookup for an invocation drops members that cannot be invoked (§12.5.1), so only a local, a method, or a field or property of delegate type makes it an ordinary call
    public bool IsNameofOperator(Node call)
    {
        var callee = call.A!;
        if (callee.Kind != NodeKind.Name || callee.Text != "nameof" || callee.Verbatim || callee.List != null || call.Count != 1 || call.Item(0).Flags != 0) return false;
        if (_b.LookupLocal("nameof", null) != null) return false;
        var t = _b.Type;
        while (t != null)
        {
            if (HasInvocable(t.Lookup("nameof"), false)) return false;
            t = t.Outer;
        }
        foreach (var usingType in _d.StaticUsingTypes(_b.Scope!))
        {
            if (HasInvocable(usingType.Lookup("nameof"), true)) return false;
        }
        return true;
    }

    // Whether the members include one that can be invoked: a method, or a field or property of delegate type (using static imports only static ones)
    private static bool HasInvocable(List<Symbol>? members, bool staticOnly)
    {
        if (members == null) return false;
        foreach (var m in members)
        {
            if (staticOnly && !m.IsStatic) continue;
            if (m.Kind == SymKind.Method || (m.Kind == SymKind.Field || m.Kind == SymKind.Property) && m.Type.Kind == TypeKind.Delegate) return true;
        }
        return false;
    }

    // The argument is bound first, and its form is checked only when it binds without a C# error (as Roslyn does),
    // so an error in the expression itself is reported instead of CS8081 / CS8082 / CS8084
    private Operand Nameof(Node e, IlPos origin, int mark)
    {
        var arg = e.Item(0).A!;
        var nonName = NonNamePart(arg, true);
        int save = _c.Diags.Items.Count;
        int temps = _b.Temps.Count;
        int refused = _b.Refused != null ? _b.Refused.Count : 0;
        bool refusedHere = _b.RefusedHere;
        int refusals = _b.Refusals;
        Operand named = new Operand();
        // A target-typed expression (a lambda, default, new(), []) is never a name, and nameof gives it no target to bind to
        if (!Overloads.IsTargetTyped(arg))
        {
            var saveNameof = _b.Nameof;
            _b.Nameof = true;
            named = _b.Exprs.Synthesize(arg);
            _b.Nameof = saveNameof;
        }
        // The argument is only named: what binding it made is not part of the body
        _b.DropTemps(temps);
        if (_b.Refused != null)
        {
            while (_b.Refused.Count > refused) _b.Refused.RemoveAt(_b.Refused.Count - 1);
        }
        _b.RefusedHere = refusedHere;
        _b.Refusals = refusals;
        // nameof only reads the name and does not call the API (BCL members not in the subset can be written too)
        var kept = new List<Diagnostic>();
        bool bindError = false;
        for (int i = save; i < _c.Diags.Items.Count; i++)
        {
            var d = _c.Diags.Items[i];
            if (d.Code == "TCS1002") continue;
            kept.Add(d);
            if (d.IsError && d.Code.StartsWith("CS")) bindError = true;
        }
        _c.Diags.Truncate(save);
        foreach (var d in kept)
        {
            _c.Diags.Items.Add(d);
            if (d.IsError) _c.Diags.ErrorCount++;
        }
        if (!bindError)
        {
            var group = named.IsBound ? BinderState.Methods(named.E) : null;
            if (nonName == arg) Error("CS8081", "Expression does not have a name.", arg);
            else if (nonName != null) Error("CS8082", "Sub-expression cannot be used in an argument to nameof.", nonName);
            else if (named.Type!.Kind == TypeKind.MethodGroup && arg.List != null) Error("CS8084", "Type parameters are not allowed on a method group as an argument to 'nameof'.", arg);
            else if (group != null && group.Extension)
            {
                // The receiver's type has no member of this name, so the name is only that of extension methods, which nameof cannot name.
                // When none of them accepts the receiver, the name is not found at all
                var recvType = group.RecvType!;
                if (_b.Overloads.AnyExtensionAccepts(group.Cands, recvType)) Error("CS8093", "Extension method groups are not allowed as an argument to 'nameof'.", arg);
                else Error("CS1061", "'" + recvType.Display() + "' does not contain a definition for '" + arg.Text + "'", arg);
            }
        }
        var c = ConstValue.OfString(nonName == null ? arg.Text : "");
        if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, null, null, null, TypeSym.StringType);
        // nameof is the name, a constant
        return new Operand(new BoundLiteral(c, TypeSym.StringType, origin), TypeSym.StringType, c);
    }

    // The part of a nameof argument that keeps it from having the form of a name (C# §12.8.23), or null if it has that form.
    // A name is a simple name, or a member access whose receiver is a name, this, or a predefined type. With `!` or ?. it is not a name
    private static Node? NonNamePart(Node e, bool top)
    {
        if (e.NullForgiving || IsConditionalAccess(e)) return e;
        switch (e.Kind)
        {
            case NodeKind.Name:
                // A predefined type (int of int.MaxValue) is a Name with Value = 1, and it names nothing on its own
                return top && e.Value == 1 ? e : null;
            case NodeKind.Member:
                return NonNamePart(e.A!, false);
            case NodeKind.This:
                return top ? e : null;
        }
        return e;
    }

    // Whether the expression is a ?. / ?[ chain: C# makes the whole chain after the first ?. one conditional access, which is not a member access
    private static bool IsConditionalAccess(Node e)
    {
        for (var n = e; n.Kind == NodeKind.Member || n.Kind == NodeKind.Index || n.Kind == NodeKind.Call; n = n.A!)
        {
            if (n.Kind != NodeKind.Call && n.Value == 1) return true;
        }
        return false;
    }

    // ---- with ----

    // `src with { M = v, ... }` on a record class or a struct: each member is a field (an auto property is its field)
    private Operand With(Node e, IlPos origin, int mark)
    {
        var src = _b.Exprs.Synthesize(e.A!);
        var t = src.Type;
        if (!t.IsError && (t.Decl == null || !t.Decl.IsRecord && !t.Decl.IsStruct))
            Error("CS8858", "The receiver type '" + t.Display() + "' is not a valid record type and is not a struct type", e);
        List<InitItem>? items = null;
        if (e.B != null && !t.IsError) items = _b.News.Initializer(e.B, t);
        if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, null, null, null, t);
        if (!(IsObject(t) && t.Kind == TypeKind.Class && t.Decl!.IsRecord || IsStruct(t) && t.Kind == TypeKind.Struct) || e.Value == 1) return No("with on " + t.Name, t, origin);
        var copied = _b.Val(src, e.A!);
        if (!SameType(copied.Type, t)) return No("with on " + copied.Type.Name, t, origin);
        var members = new List<Symbol>();
        var values = new List<BoundExpr>();
        if (e.B != null && e.B.List != null)
        {
            if (e.B.Kind != NodeKind.ObjectInit || items == null) return No("with initializer", t, origin);
            foreach (var item in items)
            {
                var s = item.Member;
                if (item.Syntax.Kind != NodeKind.MemberInit || item.Syntax.A == null || s == null || s.IsStatic || s.Owner != t.Decl || !IsStorage(s)) return No("with member", t, origin);
                if (item.Nested != null || !item.Value.IsBound) return No("with member initializer", t, origin);
                var value = _b.Val(item.Value, item.Syntax.A);
                if (!IsPlain(s.Type) || !SameType(value.Type, s.Type)) return No("with member of " + value.Type.Name + " for " + s.Type.Name, t, origin);
                members.Add(s);
                values.Add(value);
            }
        }
        return new Operand(new BoundWith(copied, members, values, t, origin), t, null);
    }

    // ---- Arguments ----

    /// <summary>候補 cands から、args.Call の引数に合う method を選び、引数をその parameter へ変換する。recvType は、method を持つ型 (型引数を parameter に入れる)。</summary>
    public Symbol? Resolve(List<Symbol> cands, ArgList args, TypeSym? recvType, Node at, List<TypeSym>? explicitArgs)
    {
        PreBind(args);
        var m = _b.Overloads.Choose(cands, args, recvType, at, explicitArgs);
        if (m == null)
        {
            BindRemaining(args);
            return null;
        }
        Apply(m, args, recvType, args.TypeArgs);
        return m;
    }

    // An extension method called on its receiver is resolved with the receiver as the first argument
    private Symbol? ResolveExtension(List<Symbol> cands, ArgList args, Operand receiver, Node at, List<TypeSym>? explicitArgs)
    {
        var visible = _b.Overloads.VisibleExtensions(cands, receiver.Type);
        if (visible.Count == 0)
        {
            Error("CS1061", "'" + receiver.Type.Display() + "' does not contain a definition for '" + cands[0].Name + "'", at);
            args.Ops.Add(receiver);
            BindRemaining(args);
            return null;
        }
        args.Ops.Add(receiver);
        return Resolve(visible, args, null, at, explicitArgs);
    }

    private void NoteTemps(ArgList args, int i, int first)
    {
        if (_b.Temps.Count == first) return;
        if (args.Temps == null) args.Temps = new List<int>();
        args.Temps.Add(i);
        args.Temps.Add(first);
        args.Temps.Add(_b.Temps.Count);
    }

    /// <summary>引数を先に bind する (target-typed な引数は、parameter が決まってから)。</summary>
    public void PreBind(ArgList args)
    {
        for (int i = args.Ops.Count; i < args.Count; i++)
        {
            var a = args.Value(i);
            if (args.Has(i, Mods.Out))
            {
                if (a.Kind == NodeKind.PatDecl)
                {
                    bool isVar = a.A!.Kind == NodeKind.TypeName && a.A.Text == "var" && a.A.List == null && a.A.A == null;
                    args.Ops.Add(new Operand(null!, isVar ? null! : _d.ResolveType(a.A, _b.Scope!), null));
                }
                else if (a.Kind == NodeKind.PatDiscard) args.Ops.Add(new Operand());
                else args.Ops.Add(_b.Lvalues.Target(a));
                continue;
            }
            if (args.Has(i, Mods.Ref) || args.Has(i, Mods.In)) _c.Refuse(Refusal.Syntax(args.Has(i, Mods.Ref) ? "RefArgument" : "InArgument", Reason.Runtime), args.At(i));
            if (Overloads.IsTargetTyped(a))
            {
                args.Ops.Add(new Operand());
                continue;
            }
            int first = _b.Temps.Count;
            args.Ops.Add(_b.Exprs.Synthesize(a));
            NoteTemps(args, i, first);
        }
    }

    // The arguments of a call no method was chosen for are bound for what they report
    private void BindRemaining(ArgList args)
    {
        for (int i = args.Recv != null ? 1 : 0; i < args.Count; i++)
        {
            var a = args.Value(i);
            bool bound = i < args.Ops.Count && (args.Ops[i].IsBound || args.Ops[i].Type != null);
            if (!bound && a.Kind != NodeKind.PatDecl && a.Kind != NodeKind.PatDiscard && a.Kind != NodeKind.Lambda) _b.Exprs.Synthesize(a);
            if (a.Kind == NodeKind.PatDecl)
            {
                TypeSym? declared = i < args.Ops.Count ? args.Ops[i].Type : null;
                var l = new LocalSym(a.Text, declared ?? TypeSym.ErrorType);
                BinderState.Track(l);
                _b.Declare(a, l);
            }
        }
    }

    // Convert the arguments to the chosen method's parameters
    private void Apply(Symbol m, ArgList args, TypeSym? recvType, List<TypeSym>? margs)
    {
        int n = args.Count;
        bool joined = IlBuiltins.IsJoin(m) && n == 2;
        bool keep = m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write" || joined;
        if (keep) args.Raw = new List<Operand>();
        for (int i = 0; i < n; i++)
        {
            var p = m.Params![i];
            var pt = p.Type.Subst(recvType != null ? recvType.Args : null, margs);
            var a = args.Value(i);
            var at = args.At(i);
            if (p.IsOut)
            {
                if (a.Kind == NodeKind.PatDecl)
                {
                    var lt = args.Ops[i].Type ?? pt;
                    var l = new LocalSym(a.Text, lt);
                    BinderState.Track(l);
                    _b.Declare(a, l);
                    args.Ops[i] = new Operand(new BoundLocal(l, lt, BinderState.Origin(a)), lt, null);
                }
                else if (a.Kind == NodeKind.PatDiscard)
                {
                    args.Ops[i] = new Operand(null!, pt, null);
                    if (_b.Checks.Checking(a)) _b.Checks.DoubleType(a, pt);
                }
                if (keep) args.Raw!.Add(args.Ops[i]);
                if (_b.Checks.Checking(at)) _b.Checks.DoubleType(at, pt);
                continue;
            }
            var op = args.Ops[i];
            // An argument that is bound already is only converted (rebinding is exponentially slow in nesting depth)
            if (!op.IsBound)
            {
                int first = _b.Temps.Count;
                op = _b.Exprs.Bind(a, pt);
                NoteTemps(args, i, first);
            }
            if (keep) args.Raw!.Add(op);
            // Console.WriteLine writes its arguments as text
            bool printed = m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write";
            _b.TextValue = printed;
            // What a method reads as written (the text of a value, the values joined, the receiver of an extension method) is converted where the call is built
            if (printed || joined && i == 1 || args.Recv != null && i == 0) args.Ops[i] = _b.Conv.Classify(op, pt, a);
            else args.Ops[i] = _b.Conv.Coerce(op, pt, a);
            _b.TextValue = false;
            if (_b.Checks.Checking(at)) _b.Checks.DoubleType(at, pt);
        }
    }

    // The place an out argument names, of the type of its parameter: a local (`out x`, or `out var x`, which declares it before the statement) or a discard
    private BoundExpr OutPlace(ArgList args, int i, TypeSym type)
    {
        var x = args.Value(i);
        var op = args.Ops[i];
        var origin = BinderState.Origin(x);
        if (!args.Has(i, Mods.Out) || args.Has(i, Mods.Ref) || args.Has(i, Mods.In))
        {
            _b.Refuse("out, ref or in argument");
            return new BoundBad(type, origin);
        }
        if (!IsPlain(type))
        {
            _b.Refuse("out argument of type " + type.Name);
            return new BoundBad(type, origin);
        }
        if (x.Kind == NodeKind.PatDiscard || x.Kind == NodeKind.PatDecl && x.Text == "_") return new BoundDiscard(type, origin);
        if (x.Kind == NodeKind.PatDecl)
        {
            var declared = op.IsBound ? BinderState.Local(op.E) : null;
            if (declared == null || !SameType(declared.Local.Type, type))
            {
                _b.Refuse("out declaration");
                return new BoundBad(type, origin);
            }
            if (_b.Declared == null) _b.Declared = new List<BoundStat>();
            _b.Declared.Add(new BoundLocalDecl(declared.Local, null, declared.Local.Type, origin));
            return new BoundLocal(declared.Local, declared.Local.Type, origin);
        }
        var local = op.IsBound ? BinderState.Local(op.E) : null;
        if (x.Kind != NodeKind.Name || local == null || local.Local.IsConst)
        {
            _b.Refuse("out argument that is not a local");
            return new BoundBad(type, origin);
        }
        if (!SameType(local.Local.Type, type))
        {
            _b.Refuse("out argument of " + local.Local.Type.Name + " for " + type.Name);
            return new BoundBad(type, origin);
        }
        return new BoundLocal(local.Local, local.Local.Type, origin);
    }

    // A value given for a place of the type given. A null literal has no type of its own: it has the type of the place
    public BoundExpr Given(Operand value, Node at, TypeSym place)
    {
        if (Conversions.IsUntypedNull(value) && (IsReference(place) || IsNullable(place))) return new BoundLiteral(new ConstValue(ConstKind.Null), place, BinderState.Origin(at));
        return _b.Val(value, at);
    }

    /// <summary>呼び出しの引数の node。各引数は parameter の型 (宣言する型の型引数 typeArgs と method の型引数 methodArgs を入れた型) で、先頭の skip 個の parameter は引数を持たない (extension method の receiver)。省いた引数は parameter の default の値。out の引数の場所は outs に入る (out を取らない呼び出しは null を渡す)。</summary>
    public List<BoundExpr>? Arguments(ArgList args, Symbol? method, List<ParamSym>? parameters, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs, int skip, List<BoundExpr>? outs, IlPos origin)
    {
        var call = args.Call;
        int count = call.List != null ? call.List.Count : 0;
        int shift = args.Recv != null ? 1 : 0;
        if (parameters == null || parameters.Count - skip < count)
        {
            _b.Refuse("call arguments");
            return null;
        }
        var given = new List<BoundExpr>();
        for (int i = skip; i < parameters.Count; i++)
        {
            bool written = i - skip < count;
            var a = written ? call.List![i - skip] : null;
            var p = parameters[i];
            var type = typeArgs != null || methodArgs != null ? p.Type.Subst(typeArgs, methodArgs) : p.Type;
            if (p.IsOut && outs != null && a != null && a.A != null)
            {
                outs.Add(OutPlace(args, i - skip + shift, type));
                continue;
            }
            if (a != null && a.Flags != 0 || p.IsByRef || p.IsOut || a != null && a.A == null)
            {
                _b.Refuse("out, ref or in argument");
                return null;
            }
            if (!IsPlain(type))
            {
                _b.Refuse("call argument of type " + type.Name);
                return null;
            }
            if (a == null && p.Default == null)
            {
                _b.Refuse("call with omitted arguments");
                return null;
            }
            BoundExpr arg;
            if (a != null) arg = Given(args.Ops[i - skip + shift], a.A!, type);
            // The default value of a parameter whose type has a type parameter in it is the default value of the type it has here
            else if (p.Type.ContainsTypeParam())
            {
                var zero = DefaultFor(type, origin);
                if (zero == null)
                {
                    _b.Refuse("default of " + type.Name);
                    return null;
                }
                arg = zero;
            }
            // C# takes only a constant, a default value or a new value of a struct as a default: it is built where the call is, as an argument written there would be
            else arg = _b.Val(_b.Decls.ParameterDefault(method, p), p.Default!);
            // The binder converts an argument to the type of its parameter: another type here is a form of call not built yet (a params array)
            if (!SameType(arg.Type, type))
            {
                _b.Refuse("call argument of " + arg.Type.Name + " for " + type.Name);
                return null;
            }
            given.Add(arg);
        }
        return given;
    }

    // ---- Function values ----

    // `f(args)`: a call of a function value, each argument of the type of its parameter. link: `d?.Invoke(args)`, which holds d and calls it when it is not null
    private Operand Invoke(Node e, Node calleeNode, Operand callee, bool link, IlPos origin, int mark)
    {
        var chain = BinderState.Chain(callee.E);
        var ct = chain != null ? chain.InnerType : callee.Type;
        // A property with an accessor, named without a receiver, has no bound node as the callee
        bool property = calleeNode.Kind == NodeKind.Name && callee.E is BoundProperty;
        // The callee is evaluated, and for `?.` held, before the arguments
        Operand on;
        if (link)
        {
            var receiver = chain != null ? chain.Inner : _b.Val(callee, calleeNode);
            if (chain == null) chain = new BoundChain(receiver, receiver.Type, _b.ChainOrigin);
            var held = _b.Access.Hold(chain, receiver);
            on = new Operand(held, held.Type, null);
        }
        else on = chain != null ? new Operand(chain.Inner, chain.InnerType, null) : callee;
        var ps = ct.Args!;
        int n = e.Count;
        if (n != ps.Count) Error("CS1593", "Delegate '" + ct.Display() + "' does not take " + n + " arguments", e);
        var given = new List<Operand>();
        for (int i = 0; i < n; i++)
        {
            var arg = e.Item(i);
            var value = i < ps.Count ? _b.Exprs.Check(arg.A!, ps[i]) : _b.Exprs.Synthesize(arg.A!);
            given.Add(value);
            if (_b.Checks.Checking(arg)) _b.Checks.DoubleType(arg, value.Type);
        }
        var type = ct.Ret!;
        if (_b.Checks.Checking(e)) _b.Checks.Call(e, mark, null, null, null, chain != null ? ExprBinder.Lift(type) : type);
        var built = InvokeNode(e, calleeNode, on, property, given, type, origin);
        return chain != null ? _b.Access.Continue(chain, built) : built;
    }

    private Operand InvokeNode(Node call, Node calleeNode, Operand on, bool property, List<Operand> given, TypeSym type, IlPos origin)
    {
        var ft = on.Type;
        if (!IsFunction(ft)) return No("call of a delegate of type " + ft.Name, type, origin);
        if (property) return No("call of a delegate property", type, origin);
        if (!SameType(type, ft.Ret!) || type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (given.Count != ft.Args!.Count) return No("call arguments", type, origin);
        var target = _b.Val(on, calleeNode);
        if (!SameType(target.Type, ft)) return No("call of a delegate of type " + target.Type.Name, type, origin);
        var args = new List<BoundExpr>();
        for (int i = 0; i < given.Count; i++)
        {
            var a = call.List![i];
            if (a.Flags != 0 || a.A == null) return No("out, ref or in argument", type, origin);
            var arg = _b.Val(given[i], a.A);
            if (!SameType(arg.Type, ft.Args[i])) return No("call argument of " + arg.Type.Name + " for " + ft.Args[i].Name, type, origin);
            args.Add(arg);
        }
        return new Operand(new BoundInvoke(target, args, type, origin), type, null);
    }

    // ---- Methods of the program and of the host ----

    // The type arguments of the generic type that declares the method a call names: those of the type of its receiver or of the type it is named on (`Box<int>.Of`),
    // and inside the type its own type parameters. Null when the type is not generic
    private static List<TypeSym>? CalleeOwnerArgs(Node call, Symbol m, TypeSym? recvType)
    {
        if (m.Owner == null || m.Owner.TypeParams.Count == 0) return null;
        var callee = call.A;
        if (callee != null && callee.Kind == NodeKind.Member && callee.A != null && recvType != null && recvType.Args != null) return recvType.Args;
        return m.Owner.SelfType().Args;
    }

    private Operand UserCall(Node call, Symbol m, ArgList args, bool isExt, Node? receiver, Operand recvOp, bool typeReceiver, TypeSym type, IlPos origin)
    {
        if (m.Kind != SymKind.Method) return No("call", type, origin);
        var owner = m.Owner;
        if (owner == null) return No("callee", type, origin);
        if (owner.IsRef) return HostCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        var callee = call.A!;
        if (m.TypeParams != null && m.TypeParams.Count > 0 && args.TypeArgs == null) return No("call of a generic method without type arguments", type, origin);
        // An extension method called on its first argument: `xs.Total(f)` is `Agg.Total(xs, f)`
        bool reduced = isExt && callee.Kind == NodeKind.Member && callee.A != null && !typeReceiver;
        var ownerArgs = CalleeOwnerArgs(call, m, receiver != null ? recvOp.Type : null);
        var outs = new List<BoundExpr>();
        var given = Arguments(args, m, m.Params, ownerArgs, args.TypeArgs, reduced ? 1 : 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        BoundExpr? recv = null;
        if (reduced)
        {
            if (m.Params == null || m.Params.Count == 0 || !m.IsStatic) return No("call of an extension method", type, origin);
            var first = _b.Val(recvOp, callee.A!);
            // The conversion of the receiver to the type of the first parameter is one that keeps the value (to object, to an interface, to a wider number)
            var to = m.Params[0].Type.Subst(ownerArgs, args.TypeArgs);
            if (!SameType(first.Type, to))
            {
                BoundExpr? wide = null;
                if (to.Kind == TypeKind.Object && !IsFunction(first.Type)) wide = new BoundConversion(IsReference(first.Type) ? BoundConversionKind.Reference : BoundConversionKind.Box, first, to, origin);
                else if (IsObject(to) && (IsObject(first.Type) || first.Type.Kind == TypeKind.TypeParam)) wide = new BoundConversion(BoundConversionKind.Reference, first, to, origin);
                else wide = Conversions.ForPlace(first, to, origin);
                if (wide == null) return No("extension receiver of " + first.Type.Name + " for " + to.Name, type, origin);
                first = wide;
            }
            given.Insert(0, first);
        }
        else if (!m.IsStatic)
        {
            if (callee.Kind == NodeKind.Name) recv = new BoundThis(owner.SelfType(), origin);
            else if (callee.Kind == NodeKind.Member && callee.A != null && IsReceiver(recvOp.Type)) recv = _b.Val(recvOp, callee.A);
            else return No("call receiver", type, origin);
        }
        else if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && typeReceiver)) return No("static callee", type, origin);
        BoundExpr built = new BoundCall(recv, m, given, m.IsStatic ? ownerArgs : null, m.TypeParams != null && m.TypeParams.Count > 0 ? args.TypeArgs : null, type, origin);
        if (outs.Count > 0) built = new BoundOutCall(built, outs, type, origin);
        return new Operand(built, type, null);
    }

    // A call of a method the host declares (a --ref type). An argument the call omits is not given: the host has its own default.
    // A method of a host object is called on the object, and one of a host struct is a function of the host that takes the struct first
    private Operand HostCall(Node call, Symbol m, ArgList args, Node? receiver, Operand recvOp, bool typeReceiver, TypeSym type, IlPos origin)
    {
        var callee = call.A!;
        if (m.TypeParams != null || m.IsExtension || m.Owner!.TypeParams.Count > 0) return No("call of a method of a host type", type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type) || !SameType(type, m.Type)) return No("call of type " + type.Name, type, origin);
        int count = call.List != null ? call.List.Count : 0;
        if (m.Params == null || count > m.Params.Count) return No("call arguments", type, origin);
        var parameters = new List<ParamSym>();
        for (int i = 0; i < count; i++) parameters.Add(m.Params[i]);
        var outs = new List<BoundExpr>();
        var given = Arguments(args, m, parameters, null, null, 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        BoundExpr? recv = null;
        if (m.IsStatic)
        {
            if (callee.Kind != NodeKind.Name && !(callee.Kind == NodeKind.Member && callee.A != null && typeReceiver)) return No("static callee", type, origin);
        }
        else
        {
            if (callee.Kind != NodeKind.Member || callee.A == null || !IsReceiver(recvOp.Type)) return No("call receiver", type, origin);
            recv = _b.Val(recvOp, callee.A);
        }
        // An out argument is given by a call that names the method on its receiver: the host gives the values after its result
        if (outs.Count > 0 && callee.Kind != NodeKind.Member) return No("call of a method of a host type with out arguments", type, origin);
        BoundExpr built = new BoundCall(recv, m, given, null, null, type, origin);
        if (outs.Count > 0) built = new BoundOutCall(built, outs, type, origin);
        return new Operand(built, type, null);
    }

    // ---- Methods of built-in types ----

    // A method of a built-in type called on a value: `list.Add(x)`, `x.CompareTo(y)`, `rng.Next(6)`, `n.ToString("F2")`
    private Operand BuiltinCall(Node call, Symbol m, ArgList args, bool isExt, Node? receiver, Operand recvOp, bool typeReceiver, TypeSym type, IlPos origin)
    {
        if (isExt || m.Kind != SymKind.Method) return No("call", type, origin);
        var callee = call.A!;
        if (IlBuiltins.OutCallee(m) != "") return OutBuiltinCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (m.IsStatic) return StaticBuiltinCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (callee.Kind != NodeKind.Member || receiver == null || typeReceiver) return No("call receiver", type, origin);
        var rt = recvOp.Type;
        switch (m.Builtin)
        {
            // ToString() of a value is its text. Of a string it is the string, and it faults on null; of an object it faults on null too
            case "Int.ToString":
            case "Float.ToString":
            case "Bool.ToString":
            case "Char.ToString":
            case "Enum.ToString":
            case "Nullable.ToString":
            case "Rune.ToString":
                if (call.Count != 0 || rt.Kind == TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                return new Operand(_b.Conv.Text(recvOp, receiver, origin, "builtin " + m.Builtin + " on "), type, null);
            // ToString() of a value of a type parameter is the ToString() of its argument: the text of a value, the call of the method the argument declares.
            // It faults on null, which the text of a value in a concatenation does not: the value is marked as one that is not null
            case "TypeParam.ToString":
                {
                    if (call.Count != 0 || rt.Kind != TypeKind.TypeParam) return No("builtin " + m.Builtin, type, origin);
                    var held = _b.Val(recvOp, receiver);
                    return new Operand(new BoundConversion(BoundConversionKind.HeldToText, new BoundNonNull(held, held.Type, origin), TypeSym.StringType, origin), type, null);
                }
            case "Object.ToString":
                {
                    if (call.Count != 0 || rt.Kind == TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                    if (rt.WithoutAnnotation().Kind != TypeKind.Object) return new Operand(_b.Conv.Text(recvOp, receiver, origin, "builtin " + m.Builtin + " on "), type, null);
                    var held = _b.Val(recvOp, receiver);
                    return new Operand(new BoundConversion(BoundConversionKind.HeldToText, new BoundNonNull(held, held.Type, origin), TypeSym.StringType, origin), type, null);
                }
            // `s.EnumerateRunes()` is what a foreach reads the characters of s from
            case "String.EnumerateRunes":
                if (call.Count != 0 || rt.Kind != TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                return new Operand(new BoundRunes(_b.Val(recvOp, receiver), type, origin), type, null);
            case "String.ToString":
                {
                    if (call.Count != 0 || rt.Kind != TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                    var text = _b.Val(recvOp, receiver);
                    return new Operand(new BoundNonNull(text, text.Type, origin), type, null);
                }
            // `x.ToString("F2")`: the format is a constant. The empty format of a number is no format
            case "Enum.ToStringFormat":
            case "Float.ToStringFormat":
            case "Int.ToStringFormat":
                {
                    if (call.Count != 1 || call.List![0].Flags != 0 || call.List[0].A == null) return No("builtin " + m.Builtin, type, origin);
                    var format = args.Ops[0].Const;
                    if (format == null || format.Kind != ConstKind.String) return No("builtin " + m.Builtin + " with a format that is not a constant", type, origin);
                    if (format.S == "" && m.Builtin != "Enum.ToStringFormat") return new Operand(_b.Conv.Text(recvOp, receiver, origin, "builtin " + m.Builtin + " on "), type, null);
                    return new Operand(_b.Conv.Formatted(recvOp, receiver, format.S, origin, "builtin " + m.Builtin), type, null);
                }
            // `x.CompareTo(y)` of two ints or two floats, and `n.GetValueOrDefault(d)`, `n.GetValueOrDefault()` of a `T?`
            case "Math.CompareTo":
            case "Nullable.GetValueOrDefault":
            case "Nullable.GetValueOrDefaultValue":
                {
                    bool compare = m.Builtin == "Math.CompareTo";
                    if (!IsPlain(rt) || (compare ? !IsInteger(rt) && !IsFloat(rt) : !IsNullable(rt))) return No("builtin " + m.Builtin + " on " + rt.Name, type, origin);
                    if (!IsPlain(type) || !SameType(type, compare ? TypeSym.IntType : rt.Elem)) return No("call of type " + type.Name, type, origin);
                    var on = _b.Val(recvOp, receiver);
                    if (!SameType(on.Type, rt)) return No("builtin " + m.Builtin + " on " + on.Type.Name, type, origin);
                    var given = Arguments(args, m, m.Params, rt.Args, null, 0, null, origin);
                    if (given == null) return new Operand(new BoundBad(type, origin), type, null);
                    if (given.Count != (m.Builtin == "Nullable.GetValueOrDefault" ? 0 : 1)) return No("builtin " + m.Builtin, type, origin);
                    return new Operand(new BoundBuiltinCall(on, m, given, null, type, origin), type, null);
                }
            case "Random.Next":
            case "Random.NextFloat":
            case "Random.Range":
                {
                    if (rt.Kind != TypeKind.Random || !IsPlain(type) || !SameType(type, m.Type)) return No("builtin " + m.Builtin, type, origin);
                    var on = _b.Val(recvOp, receiver);
                    var given = Arguments(args, m, m.Params, null, null, 0, null, origin);
                    if (given == null) return new Operand(new BoundBad(type, origin), type, null);
                    return new Operand(new BoundBuiltinCall(on, m, given, null, type, origin), type, null);
                }
        }
        if (IlBuiltins.Callee(m) == "") return No("builtin " + m.Builtin, type, origin);
        if (!IsPlain(rt) || BuiltinOwner(rt) == "" || m.BuiltinOwner != BuiltinOwner(rt)) return No("builtin " + m.Builtin + " on " + rt.Name, type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (type.Kind != TypeKind.Void && !SameType(type, m.Type.Subst(rt.Args, null))) return No("call of type " + type.Name, type, origin);
        var recv = _b.Val(recvOp, receiver);
        var list = Arguments(args, m, m.Params, rt.Args, null, 0, null, origin);
        if (list == null) return new Operand(new BoundBad(type, origin), type, null);
        CheckFunctions(list, IlBuiltins.Callee(m), 1);
        // A char argument of a string method is the string of that one character
        if (m.Builtin.StartsWith("String.") && m.Builtin.EndsWith("Char"))
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Type.Kind == TypeKind.Char) list[i] = new BoundConversion(BoundConversionKind.CharToText, list[i], TypeSym.StringType, list[i].Origin);
            }
        }
        return new Operand(new BoundBuiltinCall(recv, m, list, null, type, origin), type, null);
    }

    // A method of the runtime that calls a function it is given (a comparison, a predicate) finds a null one where it is given.
    // first is the position the first of these arguments has in the call of the runtime
    private static void CheckFunctions(List<BoundExpr> args, string runtime, int first)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (IsFunction(args[i].Type) && !(args[i] is BoundLambda) && !(args[i] is BoundMethodGroup) && IlBuiltins.TakesFunction(runtime, i + first)) args[i] = new BoundNonNull(args[i], args[i].Type, args[i].Origin);
        }
    }

    // The TinySystem types whose static methods are the methods of the runtime under the name of the type (`TinySystem.Math.Sqrt`)
    private static bool IsFacade(TypeSym? on)
    {
        if (on == null || on.Kind != TypeKind.StaticRef) return false;
        return on.Name == "TinySystem.Math" || on.Name == "TinySystem.String" || on.Name == "TinySystem.List" || on.Name == "TinySystem.Dict";
    }

    // A static method of a built-in type, called on the name of the type: `Console.WriteLine(x)`, `string.Join(sep, list)`, `char.IsDigit(c)`, `MathF.Sqrt(x)`
    private Operand StaticBuiltinCall(Node call, Symbol m, ArgList args, Node? receiver, Operand recvOp, bool typeReceiver, TypeSym type, IlPos origin)
    {
        var callee = call.A!;
        if (callee.Kind != NodeKind.Member || receiver == null || !typeReceiver) return No("builtin " + m.Builtin, type, origin);
        var on = recvOp.Type;
        TypeSym? facade = IsFacade(on) ? on : null;
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (facade == null && (m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write"))
        {
            var printed = new List<BoundExpr>();
            if (call.List != null)
            {
                for (int i = 0; i < call.List.Count; i++)
                {
                    var a = call.List[i];
                    if (a.Flags != 0 || a.A == null) return No("builtin " + m.Builtin, type, origin);
                    var text = PrintOperand(args.Raw![i], args.Ops[i], a.A, origin);
                    if (text == null) return new Operand(new BoundBad(type, origin), type, null);
                    printed.Add(text);
                }
            }
            if (printed.Count > 1) return No("builtin " + m.Builtin, type, origin);
            return new Operand(new BoundBuiltinCall(null, m, printed, null, type, origin), type, null);
        }
        if (IlBuiltins.IsJoin(m) && call.Count == 2) return Join(call, m, args, facade, type, origin);
        string runtime = facade != null ? facade.Name + "." + m.Name : IlBuiltins.Callee(m);
        if (runtime == "" && !IlBuiltins.IsJoin(m)) return No("builtin " + m.Builtin, type, origin);
        var given = Arguments(args, m, m.Params, null, args.TypeArgs, 0, null, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        CheckFunctions(given, runtime, 0);
        return new Operand(new BoundBuiltinCall(null, m, given, facade, type, origin), type, null);
    }

    // What Console.WriteLine writes for an argument: an integer and a string are written as they are, and any other value as its text.
    // The argument is the value converted to object (given); the text is made from the value before that conversion (written)
    private BoundExpr? PrintOperand(Operand written, Operand given, Node at, IlPos origin)
    {
        var inner = _b.Conv.IsBoxing(written.Type, given.Type) ? written : given;
        var t = inner.Type;
        if (!SameType(written.Type, t))
        {
            _b.Refuse("print of a converted value");
            return null;
        }
        if (!IsPlain(t))
        {
            _b.Refuse("print of " + t.Name);
            return null;
        }
        var value = _b.Val(inner, at);
        if (!SameType(value.Type, t))
        {
            _b.Refuse("print of " + value.Type.Name);
            return null;
        }
        if ((IsInteger(t) && t.Kind != TypeKind.Char || t.Kind == TypeKind.String) && Conversions.ToStringOf(t) == null) return value;
        // A value of a type that has no text is given as it is: the backends say which of them they write
        var text = Conversions.TextFor(value, origin, _b);
        return text != null ? text : value;
    }

    // `string.Join(separator, values)`: values is a List, an array, or the keys or the values of a Dictionary
    private Operand Join(Node call, Symbol m, ArgList args, TypeSym? facade, TypeSym type, IlPos origin)
    {
        var first = call.List![0];
        var second = call.List[1];
        if (first.Flags != 0 || second.Flags != 0 || first.A == null || second.A == null) return No("builtin " + m.Builtin, type, origin);
        var separator = _b.Val(args.Ops[0], first.A);
        if (separator.Type.Kind != TypeKind.String) return No("builtin " + m.Builtin + " with a separator of type " + separator.Type.Name, type, origin);
        // The values as written: a conversion that keeps them as they are is not part of the call
        var joined = args.Raw![1];
        var vt = joined.Type;
        if (!IsPlain(vt)) return No("builtin " + m.Builtin + " of " + vt.Name, type, origin);
        var values = _b.Val(joined, second.A);
        if (!SameType(values.Type, vt)) return No("builtin " + m.Builtin + " of " + values.Type.Name, type, origin);
        var list = new List<BoundExpr>();
        list.Add(separator);
        list.Add(values);
        return new Operand(new BoundBuiltinCall(null, m, list, facade, type, origin), type, null);
    }

    // A built-in method that gives a second value through an out parameter: `d.TryGetValue(key, out v)`, `int.TryParse(s, out n)`, `float.TryParse(s, out f)`
    private Operand OutBuiltinCall(Node call, Symbol m, ArgList args, Node? receiver, Operand recvOp, bool typeReceiver, TypeSym type, IlPos origin)
    {
        var callee = call.A!;
        if (type.Kind != TypeKind.Bool || call.Count != 2 || m.Params == null || m.Params.Count != 2 || !m.Params[1].IsOut) return No("builtin " + m.Builtin, type, origin);
        if (callee.Kind != NodeKind.Member || receiver == null) return No("call receiver", type, origin);
        BoundExpr? recv = null;
        List<TypeSym>? typeArgs = null;
        if (m.Builtin == "Dict.TryGetValue")
        {
            var rt = recvOp.Type;
            if (m.IsStatic || typeReceiver || rt.Kind != TypeKind.Dict || !IsCollection(rt)) return No("builtin " + m.Builtin + " on " + rt.Name, type, origin);
            recv = _b.Val(recvOp, receiver);
            if (!SameType(recv.Type, rt)) return No("builtin " + m.Builtin + " on " + recv.Type.Name, type, origin);
            typeArgs = rt.Args;
        }
        else if (!m.IsStatic || !typeReceiver) return No("builtin " + m.Builtin, type, origin);
        var outs = new List<BoundExpr>();
        var given = Arguments(args, m, m.Params, typeArgs, null, 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        if (given.Count != 1 || outs.Count != 1) return No("builtin " + m.Builtin, type, origin);
        return new Operand(new BoundOutCall(new BoundBuiltinCall(recv, m, given, null, type, origin), outs, type, origin), type, null);
    }
}
