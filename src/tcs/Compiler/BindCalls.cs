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
    private readonly TypeNames _names;

    public CallBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    private Operand No(string what, TypeSym type, int origin)
    {
        _b.Refuse(what, type);
        return new Operand(new BoundBad(type, origin), type, null);
    }

    // The number of arguments a call, a creation or a constructor initializer writes
    public static int ArgCount(List<ArgSyntax>? args) => args != null ? args.Count : 0;

    // Semantic: the arguments bind by position, so named ones in another order would differ from .NET. Each named argument is refused where its name is written
    /// <summary>引数 args のうち名前を付けたものを、表に行の無い形として断る (引数は位置で bind する)。</summary>
    public void RefuseNamedArguments(List<ArgSyntax>? args)
    {
        if (args == null) return;
        foreach (var a in args)
        {
            if (a.Name != "" && _b.Refusable) _b.RefuseRow(Refusal.Syntax("NamedArgument", Reason.Semantic), a);
        }
    }

    // Whether an argument is an expression the parser could not read (MissingSyntax), as the missing one of `f(1,)`.
    // That was reported where it is, and the arguments have no count and no types to check the call against
    public static bool HasErrorArg(List<ArgSyntax>? args)
    {
        if (args == null) return false;
        foreach (var a in args)
        {
            if (a.Value is MissingSyntax) return true;
        }
        return false;
    }

    // The name a NameSyntax or a MemberAccessSyntax writes ("" for another expression)
    private static string NameOf(ExprSyntax e)
    {
        if (e is NameSyntax name) return name.Name;
        if (e is MemberAccessSyntax member) return member.Name;
        return "";
    }

    public Operand Call(CallSyntax e, int origin)
    {
        RefuseNamedArguments(e.Args);
        // The argument of nameof has no out, so it is an expression
        if (IsNameofOperator(e) && e.Args![0].Value is ExprSyntax written) return Nameof(e, written, origin);
        var callee = e.Callee;
        int recvTemps = _b.Temps.Count;
        Operand calleeOp;
        if (callee is MemberAccessSyntax invoked && invoked.Name == "Invoke" && invoked.TypeArgs == null)
        {
            // d.Invoke(x) and d?.Invoke(x) are delegate invocations
            var target = _b.Exprs.Synthesize(invoked.Receiver, true);
            if (target.Type.Kind == TypeKind.Delegate) return Invoke(e, invoked.Receiver, target, invoked.Conditional, origin);
            // Invoke is a member of something else, named on the receiver that is bound
            calleeOp = _b.Access.MemberOn(invoked, target, _b.Pos(callee));
        }
        else calleeOp = _b.Exprs.Synthesize(callee, true);
        // list.Count(pred): for a member that cannot be called (a property), look for an extension method visible here
        if (callee is MemberAccessSyntax member && (_b.Access.Last.Kind == RefKind.Field || _b.Access.Last.Kind == RefKind.Property) && !(calleeOp.E is BoundMethods) && calleeOp.Type.Kind != TypeKind.Delegate
            && _c.Symbols.Extensions.TryGetValue(member.Name, out var extCands) && _b.Overloads.AnyVisibleExtension(extCands))
        {
            var chain = BinderState.Chain(calleeOp.E);
            var on = _b.Access.LastRecv;
            if (chain != null)
            {
                chain.Inner = on.E;
                chain.InnerType = on.Type;
            }
            calleeOp = new Operand(new BoundMethods(callee, chain != null ? chain : on.E, on.Type, extCands, true, TypeSym.MethodGroupType, calleeOp.E.Pos), TypeSym.MethodGroupType, null);
        }
        var ct = calleeOp.Type;
        if (calleeOp.E is BoundMethods group) return MethodCall(e, group, recvTemps, origin);
        if (ct.Kind == TypeKind.Delegate) return Invoke(e, callee, calleeOp, false, origin);
        if (calleeOp.E is BoundNamespace) Error("CS0234", "The type or namespace name '" + NameOf(callee) + "' does not exist in the namespace", callee);
        else if (!ct.IsError) Error("CS0149", "Method name expected", callee);
        if (e.Args != null)
        {
            foreach (var a in e.Args)
            {
                if (a.Value is ExprSyntax value) _b.Exprs.Synthesize(value);
            }
        }
        if (_b.Refusable) RefuseCall(e, null, null, null, TypeSym.ErrorType);
        return _b.Bad(TypeSym.ErrorType, origin);
    }

    // A call of one of the methods a name found
    private Operand MethodCall(CallSyntax e, BoundMethods group, int recvTemps, int origin)
    {
        var callee = e.Callee;
        ExprSyntax? receiver = callee is MemberAccessSyntax access ? access.Receiver : null;
        var chain = BinderState.Chain(group.Recv);
        TypeSym? recvType = receiver != null ? group.RecvType : null;
        // The receiver as a value: inside a chain, what the chain holds
        Operand recvOp = new Operand();
        if (receiver != null) recvOp = new Operand(chain != null ? chain.Inner : group.Recv!, group.RecvType!, null);
        bool isExt = group.Extension;
        bool typeReceiver = group.Recv is BoundTypeName;
        var cands = group.Cands;
        var explicitArgs = _b.Lookup.TypeArgsOf(callee);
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
            // The call is bound first with the members of the receiver's type, in a trial: when none applies and an extension method may, it is bound again with those
            var outer = _b.BeginTrial();
            int entryMark = _b.Facts.EntryReferences.Count;
            int outMark = _b.Facts.OutCalls.Count;
            int signMark = _b.Facts.Signs.Count;
            args = new ArgList(e, null);
            m = Resolve(cands, args, recvType, callee, explicitArgs);
            // Enum.ToString formats are only the constants "G" / "F" / "D" (lowercase too).
            // A format the parser kept nothing of was reported where it is (HasErrorArg)
            if (m != null && m.Builtin == "Enum.ToStringFormat" && !IsEnumFormatConstant(args.Ops[0]) && !HasErrorArg(e.Args))
                _b.RefuseRow(Refusal.Api("System.Enum.ToString", Reason.Runtime), receiver != null ? receiver : e);
            // Numeric ToString(format) accepts only constant standard formats (same as interpolation formats)
            else if (m != null && (m.Builtin == "Float.ToStringFormat" || m.Builtin == "Int.ToStringFormat") && !IsNumberFormatConstant(args.Ops[0], m.Builtin == "Float.ToStringFormat") && !HasErrorArg(e.Args))
                _b.RefuseRow(Refusal.Api((m.Builtin == "Float.ToStringFormat" ? "float" : "int") + ".ToString", Reason.Runtime), receiver != null ? receiver : e);
            // If no instance method applies, look for extension methods (C# §12.8.10.3)
            List<Symbol>? fallback = null;
            if (m == null && receiver != null && !typeReceiver && callee is MemberAccessSyntax named && !named.Conditional
                && _c.Symbols.Extensions.TryGetValue(named.Name, out var found) && _b.Overloads.AnyVisibleExtension(found)) fallback = found;
            _b.EndTrial(outer, fallback == null);
            if (fallback != null)
            {
                // The arguments are bound again: what the first binding noted about them and made goes with what it reported
                while (_b.Facts.EntryReferences.Count > entryMark) _b.Facts.EntryReferences.RemoveAt(_b.Facts.EntryReferences.Count - 1);
                while (_b.Facts.OutCalls.Count > outMark) _b.Facts.OutCalls.RemoveAt(_b.Facts.OutCalls.Count - 1);
                while (_b.Facts.Signs.Count > signMark) _b.Facts.Signs.RemoveAt(_b.Facts.Signs.Count - 1);
                _b.DropTemps(argTemps);
                args = new ArgList(e, receiver);
                m = ResolveExtension(fallback, args, recvOp, callee, explicitArgs);
                isExt = true;
            }
        }
        if (m == null)
        {
            if (_b.Refusable) RefuseCall(e, null, null, null, TypeSym.ErrorType);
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
        _b.NamesMethod(m, e);
        if (m.Builtin == "GC.Collect" && _b.Lambda == null && _b.Quiet == 0) _b.Facts.Collects = true;
        if (_b.Refusable)
        {
            RefuseCall(e, m, args, receiver != null ? recvOp.Type : null, ret);
            // Only the sign of string.CompareOrdinal's value is guaranteed: the value is for a comparison with 0 (decided when the bind of the body ends)
            if (m.Builtin == "String.CompareOrdinal" && e is CallSyntax compared) _b.Facts.Signs.Add(new SignValue(built.E, _b.File!, compared));
        }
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
    public bool IsNameofOperator(CallSyntax call)
    {
        if (!(call.Callee is NameSyntax callee && callee.Name == "nameof" && !_b.File!.Verbatim(callee) && callee.TypeArgs == null) || ArgCount(call.Args) != 1 || call.Args![0].Mods != 0) return false;
        if (_b.LookupLocal("nameof", null) != null) return false;
        var t = _b.Type;
        while (t != null)
        {
            if (HasInvocable(t.Lookup("nameof"), false)) return false;
            t = t.Outer;
        }
        foreach (var usingType in _names.StaticUsingTypes(_b.Scope!))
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

    // The argument is bound first, and its form is checked only when it binds to something (as Roslyn does): an argument that has an error is of the error type,
    // which nameof says nothing more of, so the error in the expression itself is what is reported instead of CS8081 / CS8082 / CS8084
    private Operand Nameof(CallSyntax e, ExprSyntax arg, int origin)
    {
        var nonName = NonNamePart(arg, true);
        int temps = _b.Temps.Count;
        int refusals = _b.Refusals;
        int excluded = _b.Excluded;
        Operand named = new Operand();
        // A target-typed expression (a lambda, default, new(), []) is never a name, and nameof gives it no target to bind to
        if (!Overloads.IsTargetTyped(arg))
        {
            // The argument is only named: no node of it is kept, and nameof reads the name without calling the API (BCL members not in the subset can be written too)
            var saveNameof = _b.Nameof;
            var saveNoNode = _b.NoNode;
            var saveApi = _b.Out.ApiRows;
            _b.Nameof = true;
            _b.NoNode = true;
            _b.Out.ApiRows = false;
            named = _b.Exprs.Synthesize(arg);
            _b.Out.ApiRows = saveApi;
            _b.Nameof = saveNameof;
            _b.NoNode = saveNoNode;
        }
        // What binding the argument made is not part of the body
        _b.DropTemps(temps);
        _b.Refusals = refusals;
        _b.Excluded = excluded;
        bool bindError = named.IsBound && (named.E is BoundBad || named.Type!.ContainsError());
        if (!bindError)
        {
            var group = named.IsBound ? BinderState.Methods(named.E) : null;
            if (nonName == arg) Error("CS8081", "Expression does not have a name.", arg);
            else if (nonName != null) Error("CS8082", "Sub-expression cannot be used in an argument to nameof.", nonName);
            else if (named.Type!.Kind == TypeKind.MethodGroup && TypeArgsWritten(arg)) Error("CS8084", "Type parameters are not allowed on a method group as an argument to 'nameof'.", arg);
            else if (group != null && group.Extension)
            {
                // The receiver's type has no member of this name, so the name is only that of extension methods, which nameof cannot name.
                // When none of them accepts the receiver, the name is not found at all
                var recvType = group.RecvType!;
                if (_b.Overloads.AnyExtensionAccepts(group.Cands, recvType)) Error("CS8093", "Extension method groups are not allowed as an argument to 'nameof'.", arg);
                else Error("CS1061", "'" + recvType.Display() + "' does not contain a definition for '" + NameOf(arg) + "'", arg);
            }
        }
        var c = ConstValue.OfString(nonName == null ? NameOf(arg) : "");
        if (_b.Refusable) RefuseCall(e, null, null, null, TypeSym.StringType);
        // nameof is the name, a constant
        return new Operand(new BoundConst(c, TypeSym.StringType, origin), TypeSym.StringType, c);
    }

    // The part of a nameof argument that keeps it from having the form of a name (C# §12.8.23), or null if it has that form.
    // A name is a simple name, or a member access whose receiver is a name, this, or a predefined type. With `!` or ?. it is not a name
    private ExprSyntax? NonNamePart(ExprSyntax e, bool top)
    {
        if (_b.File!.NullForgiving(e) || IsConditionalAccess(e)) return e;
        // A predefined type (int of int.MaxValue) names nothing on its own
        if (e is NameSyntax name) return top && name.Predef ? e : null;
        if (e is MemberAccessSyntax member) return NonNamePart(member.Receiver, false);
        if (e is ThisSyntax) return top ? e : null;
        return e;
    }

    // Whether the expression is a ?. / ?[ chain: C# makes the whole chain after the first ?. one conditional access, which is not a member access.
    // The chain goes on through calls (and `x with { }`, which counts as a call)
    private static bool IsConditionalAccess(ExprSyntax e)
    {
        var n = e;
        while (true)
        {
            if (n is MemberAccessSyntax member)
            {
                if (member.Conditional) return true;
                n = member.Receiver;
            }
            else if (n is IndexSyntax index)
            {
                if (index.Conditional) return true;
                n = index.Receiver;
            }
            else if (n is CallSyntax call) n = call.Callee;
            else if (n is WithSyntax copy) n = copy.Value;
            else return false;
        }
    }

    // Whether a name (a NameSyntax or a MemberAccessSyntax) is written with type arguments
    private static bool TypeArgsWritten(ExprSyntax e)
    {
        if (e is NameSyntax name) return name.TypeArgs != null;
        if (e is MemberAccessSyntax member) return member.TypeArgs != null;
        return false;
    }

    // ---- with ----

    // `src with { M = v, ... }` on a record class or a struct: each member is a field (an auto property is its field)
    public Operand With(WithSyntax e, int origin)
    {
        var src = _b.Exprs.Synthesize(e.Value);
        var t = src.Type;
        if (!t.IsError && (t.Decl == null || !t.Decl.IsRecord && !t.Decl.IsStruct))
            Error("CS8858", "The receiver type '" + t.Display() + "' is not a valid record type and is not a struct type", e);
        List<InitItem>? items = null;
        if (!t.IsError) items = _b.News.Initializer(e.Init, t);
        if (_b.Refusable) RefuseCall(e, null, null, null, t);
        if (!(IsObject(t) && t.Kind == TypeKind.Class && t.Decl!.IsRecord || IsStruct(t) && t.Kind == TypeKind.Struct)) return No("with on " + t.Name, t, origin);
        var copied = _b.Val(src, e.Value);
        if (copied.Type.Canon != t.Canon) return No("with on " + copied.Type.Name, t, origin);
        var members = new List<Symbol>();
        var values = new List<BoundExpr>();
        if (NewBinder.HasItems(e.Init))
        {
            if (!(e.Init is ObjectInitSyntax) || items == null) return No("with initializer", t, origin);
            foreach (var item in items)
            {
                var s = item.Member;
                if (!(item.Syntax is MemberInitSyntax) || s == null || s.IsStatic || s.Owner != t.Decl || !IsStorage(s)) return No("with member", t, origin);
                if (item.Nested != null || !item.Value.IsBound) return No("with member initializer", t, origin);
                var value = _b.Val(item.Value, item.ValueSyntax!);
                if (!IsPlain(s.Type) || value.Type.Canon != s.Type.Canon) return No("with member of " + value.Type.Name + " for " + s.Type.Name, t, origin);
                members.Add(s);
                values.Add(value);
            }
        }
        return new Operand(new BoundWith(copied, members, values, t, origin), t, null);
    }

    // ---- Arguments ----

    /// <summary>候補 cands から、args の引数に合う method を選び、引数をその parameter へ変換する。recvType は、method を持つ型 (型引数を parameter に入れる)。</summary>
    public Symbol? Resolve(List<Symbol> cands, ArgList args, TypeSym? recvType, Syntax at, List<TypeSym>? explicitArgs)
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
    private Symbol? ResolveExtension(List<Symbol> cands, ArgList args, Operand receiver, Syntax at, List<TypeSym>? explicitArgs)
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
                if (a is DeclPatternSyntax declaration)
                {
                    bool isVar = declaration.Type is TypeNameSyntax named && named.Name == "var" && named.Args == null && named.Qualifier == null;
                    args.Ops.Add(new Operand(null!, isVar ? null! : _names.ResolveType(declaration.Type, _b.Scope!), null));
                }
                else if (a is ExprSyntax target) args.Ops.Add(_b.Lvalues.Target(target));
                // `out _`
                else args.Ops.Add(new Operand());
                continue;
            }
            if (args.Has(i, Mods.Ref) || args.Has(i, Mods.In)) _b.RefuseRow(Refusal.Syntax(args.Has(i, Mods.Ref) ? "RefArgument" : "InArgument", Reason.Runtime), args.At(i));
            // An argument without out is an expression. A target-typed one is bound when its parameter is known
            if (a is ExprSyntax value && !Overloads.IsTargetTyped(value))
            {
                int first = _b.Temps.Count;
                args.Ops.Add(_b.Exprs.Synthesize(value));
                NoteTemps(args, i, first);
            }
            else args.Ops.Add(new Operand());
        }
    }

    // The arguments of a call no method was chosen for are bound for what they report
    private void BindRemaining(ArgList args)
    {
        for (int i = args.Recv != null ? 1 : 0; i < args.Count; i++)
        {
            var a = args.Value(i);
            bool bound = i < args.Ops.Count && (args.Ops[i].IsBound || args.Ops[i].Type != null);
            // A lambda that made no candidate apply is bound with the delegate type guessed for it, and reports what is wrong in its body
            if (!bound && a is ExprSyntax value && args.Guessed != null && args.Guessed[i] != null) _b.Exprs.Check(value, args.Guessed[i]!);
            else if (!bound && a is ExprSyntax other && !(other is LambdaSyntax)) _b.Exprs.Synthesize(other);
            if (a is DeclPatternSyntax declaration)
            {
                TypeSym? declared = i < args.Ops.Count ? args.Ops[i].Type : null;
                var l = new LocalSym(declaration.Name, declared ?? TypeSym.ErrorType);
                BinderState.Track(l);
                _b.Declare(declaration, l, BinderState.Typed(declaration.Type));
            }
        }
    }

    // Convert the arguments to the chosen method's parameters
    private void Apply(Symbol m, ArgList args, TypeSym? recvType, List<TypeSym>? margs)
    {
        int n = args.Count;
        bool joined = Builtins.IsJoin(m) && n == 2;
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
                if (a is DeclPatternSyntax declaration)
                {
                    var lt = args.Ops[i].Type ?? pt;
                    var l = new LocalSym(declaration.Name, lt);
                    BinderState.Track(l);
                    _b.Declare(declaration, l, BinderState.Typed(declaration.Type));
                    args.Ops[i] = new Operand(_b.Lvalues.Local(l, lt, _b.Pos(declaration)), lt, null);
                }
                else if (a is DiscardPatternSyntax)
                {
                    args.Ops[i] = new Operand(null!, pt, null);
                    if (_b.Refusable) _b.RefuseDouble(a, pt, null, null);
                }
                if (keep) args.Raw!.Add(args.Ops[i]);
                if (_b.Refusable) _b.RefuseDouble(at, pt, null, null);
                continue;
            }
            var op = args.Ops[i];
            // An argument that is bound already is only converted (rebinding is exponentially slow in nesting depth).
            // An argument for a parameter that is not out is an expression
            if (!op.IsBound && a is ExprSyntax value)
            {
                int first = _b.Temps.Count;
                op = _b.Exprs.Synthesize(value, pt);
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
            if (_b.Refusable) _b.RefuseDouble(at, pt, null, null);
        }
    }

    // Whether the row of out arguments (OutArgumentNotDeclaration, BinderState.EndBody) checks the out arguments of a call of m: a method of the program
    private static bool OutRow(Symbol? m) => m != null && m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef;

    // The place an out argument names, of the type of its parameter: a local (`out x`, or `out var x`, which declares it before the statement) or a discard.
    // row: the row of out arguments checks it, and says why one that is not a local has no node
    private Place OutPlace(ArgList args, int i, TypeSym type, bool row)
    {
        var x = args.Value(i);
        var op = args.Ops[i];
        var origin = _b.Pos(x);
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
        if (x is DiscardPatternSyntax || x is DeclPatternSyntax discarded && discarded.Name == "_") return _b.Lvalues.Discard(type, origin);
        if (x is DeclPatternSyntax)
        {
            var declared = op.IsBound ? BinderState.Local(op.E) : null;
            if (declared == null || declared.Local.Type.Canon != type.Canon)
            {
                _b.Refuse("out declaration");
                return new BoundBad(type, origin);
            }
            if (_b.Declared == null) _b.Declared = new List<BoundStat>();
            _b.Declared.Add(new BoundLocalDecl(declared.Local, null, declared.Local.Type, origin));
            return _b.Lvalues.Local(declared.Local, declared.Local.Type, origin);
        }
        var local = op.IsBound ? BinderState.Local(op.E) : null;
        if (!(x is NameSyntax) || local == null || local.Local.IsConst)
        {
            if (row && local == null) _b.Fail("out argument that is not a local");
            else _b.Refuse("out argument that is not a local");
            return new BoundBad(type, origin);
        }
        if (local.Local.Type.Canon != type.Canon)
        {
            _b.Refuse("out argument of " + local.Local.Type.Name + " for " + type.Name);
            return new BoundBad(type, origin);
        }
        return _b.Lvalues.Local(local.Local, local.Local.Type, origin);
    }

    // A value given for a place of the type given. A null literal has no type of its own: it has the type of the place
    public BoundExpr Given(Operand value, Syntax at, TypeSym place)
    {
        if (Conversions.IsUntypedNull(value) && (IsReference(place) || IsNullable(place))) return new BoundConst(new ConstValue(ConstKind.Null), place, _b.Pos(at));
        return _b.Val(value, at);
    }

    /// <summary>呼び出しの引数の node。各引数は parameter の型 (宣言する型の型引数 typeArgs と method の型引数 methodArgs を入れた型) で、先頭の skip 個の parameter は引数を持たない (extension method の receiver)。省いた引数は parameter の default の値。out の引数の場所は outs に入る (out を取らない呼び出しは null を渡す)。</summary>
    public List<BoundExpr>? Arguments(ArgList args, Symbol? method, List<ParamSym>? parameters, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs, int skip, List<Place>? outs, int origin)
    {
        int count = ArgCount(args.Args);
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
            var a = written ? args.Args![i - skip] : null;
            var p = parameters[i];
            var type = typeArgs != null || methodArgs != null ? p.Type.Subst(typeArgs, methodArgs) : p.Type;
            if (p.IsOut && outs != null && a != null)
            {
                outs.Add(OutPlace(args, i - skip + shift, type, OutRow(method)));
                continue;
            }
            if (a != null && a.Mods != 0 || p.IsByRef || p.IsOut)
            {
                _b.Refuse("out, ref or in argument");
                return null;
            }
            if (!IsPlain(type))
            {
                _b.Refuse("call argument of type " + type.Name);
                return null;
            }
            if (a == null && !p.HasDefault)
            {
                _b.Refuse("call with omitted arguments");
                return null;
            }
            BoundExpr arg;
            if (a != null) arg = Given(args.Ops[i - skip + shift], a.Value, type);
            // The default value of a parameter whose type has a type parameter in it is the default value of the type it has here
            else if (p.Type.ContainsTypeParam())
            {
                var zero = DefaultFor(type, origin);
                if (zero == null)
                {
                    _b.Refuse("default of " + type.Name, type);
                    return null;
                }
                arg = zero;
            }
            // C# takes only a constant, a default value or a new value of a struct as a default: the constants pass has its value
            else arg = ParameterDefault(p, type, origin);
            // The binder converts an argument to the type of its parameter: another type here is a form of call not built yet (a params array)
            if (arg.Type.Canon != type.Canon)
            {
                _b.Refuse("call argument of " + arg.Type.Name + " for " + type.Name);
                return null;
            }
            given.Add(arg);
        }
        return given;
    }

    // The value a call that leaves out the argument of the parameter p passes (a node of the type type, at the position at): the value the constants pass worked out
    private BoundExpr ParameterDefault(ParamSym p, TypeSym type, int at)
    {
        // The initial value being bound reads, through the call, the constants the default names: reload runs it again when one of them changes
        var bound = _b.Consts.DefaultBody(p);
        if (bound != null && bound.Reads != null)
        {
            foreach (var s in bound.Reads) _b.Read(s);
        }
        // A default that has no value has an error where it is written
        if (!_b.Consts.HasDefault(p)) return _b.Bad(type, at).E;
        var v = _b.Consts.Default(p);
        if (v == null)
        {
            var zero = BoundTypes.DefaultFor(type, at);
            return zero != null ? zero : _b.Bad(type, at).E;
        }
        if (v.Kind != ConstKind.Null && BoundTypes.IsNullable(type)) return Conversions.ToNullable(new BoundConst(v, type.Elem, at), type, at);
        return new BoundConst(v, type, at);
    }

    /// <summary>引数に書いたもの value を、型 target の場所の値として (null なら自分の型で) bind する。out の引数を取らない呼び出しに書いた `out var x` と `out _` は式ではない (CS1525)。</summary>
    public Operand Argument(Syntax value, TypeSym? target)
    {
        if (value is ExprSyntax e) return target != null ? _b.Exprs.Check(e, target) : _b.Exprs.Synthesize(e);
        var outer = _b.At;
        _b.At = value;
        Error("CS1525", "Invalid expression term", value);
        var op = _b.Bad(TypeSym.ErrorType, _b.Pos(value));
        _b.At = outer;
        return op;
    }

    // ---- Function values ----

    // `f(args)`: a call of a function value, each argument of the type of its parameter. link: `d?.Invoke(args)`, which holds d and calls it when it is not null
    private Operand Invoke(CallSyntax e, ExprSyntax calleeNode, Operand callee, bool link, int origin)
    {
        var chain = BinderState.Chain(callee.E);
        var ct = chain != null ? chain.InnerType : callee.Type;
        // A property with an accessor, named without a receiver, has no bound node as the callee
        bool property = calleeNode is NameSyntax && callee.E is PropertyPlace;
        // The callee is evaluated, and for `?.` held, before the arguments
        Operand on;
        if (link)
        {
            var receiver = chain != null ? chain.Inner : _b.Val(callee, calleeNode);
            if (chain == null) chain = new BoundChain(receiver, receiver.Type, _b.ChainPos);
            var held = _b.Access.Hold(chain, receiver);
            on = new Operand(held, held.Type, null);
        }
        else on = chain != null ? new Operand(chain.Inner, chain.InnerType, null) : callee;
        var ps = ct.Args!;
        int n = ArgCount(e.Args);
        if (n != ps.Count && !HasErrorArg(e.Args)) Error("CS1593", "Delegate '" + ct.Display() + "' does not take " + n + " arguments", e);
        var given = new List<Operand>();
        for (int i = 0; i < n; i++)
        {
            var arg = e.Args![i];
            var value = Argument(arg.Value, i < ps.Count ? ps[i] : null);
            given.Add(value);
            if (_b.Refusable) _b.RefuseDouble(arg, value.Type, null, null);
        }
        var type = ct.Ret!;
        if (_b.Refusable) RefuseCall(e, null, null, null, chain != null ? ExprBinder.Lift(_c.Interner, type) : type);
        var built = InvokeNode(e, calleeNode, on, property, given, type, origin);
        return chain != null ? _b.Access.Continue(chain, built) : built;
    }

    private Operand InvokeNode(CallSyntax call, ExprSyntax calleeNode, Operand on, bool property, List<Operand> given, TypeSym type, int origin)
    {
        var ft = on.Type;
        if (!IsFunction(ft)) return No("call of a delegate of type " + ft.Name, type, origin);
        if (property) return No("call of a delegate property", type, origin);
        if (type.Canon != ft.Ret!.Canon || type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (given.Count != ft.Args!.Count) return No("call arguments", type, origin);
        var target = _b.Val(on, calleeNode);
        if (target.Type.Canon != ft.Canon) return No("call of a delegate of type " + target.Type.Name, type, origin);
        var args = new List<BoundExpr>();
        for (int i = 0; i < given.Count; i++)
        {
            var a = call.Args![i];
            if (a.Mods != 0) return No("out, ref or in argument", type, origin);
            var arg = _b.Val(given[i], a.Value);
            if (arg.Type.Canon != ft.Args[i].Canon) return No("call argument of " + arg.Type.Name + " for " + ft.Args[i].Name, type, origin);
            args.Add(arg);
        }
        return new Operand(new BoundInvoke(target, args, type, origin), type, null);
    }

    // ---- Methods of the program and of the host ----

    // The type arguments of the generic type that declares the method a call names: those of the type of its receiver or of the type it is named on (`Box<int>.Of`),
    // and inside the type its own type parameters. Null when the type is not generic
    private static List<TypeSym>? CalleeOwnerArgs(CallSyntax call, Symbol m, TypeSym? recvType)
    {
        if (m.Owner == null || m.Owner.TypeParams.Count == 0) return null;
        if (call.Callee is MemberAccessSyntax && recvType != null && recvType.Args != null) return recvType.Args;
        return m.Owner.SelfType().Args;
    }

    private Operand UserCall(CallSyntax call, Symbol m, ArgList args, bool isExt, ExprSyntax? receiver, Operand recvOp, bool typeReceiver, TypeSym type, int origin)
    {
        if (m.Kind != SymKind.Method) return No("call", type, origin);
        var owner = m.Owner;
        if (owner == null) return No("callee", type, origin);
        if (owner.IsRef) return HostCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        var callee = call.Callee;
        if (m.TypeParams != null && m.TypeParams.Count > 0 && args.TypeArgs == null) return No("call of a generic method without type arguments", type, origin);
        // An extension method called on its first argument: `xs.Total(f)` is `Agg.Total(xs, f)`
        bool reduced = isExt && callee is MemberAccessSyntax && !typeReceiver;
        var ownerArgs = CalleeOwnerArgs(call, m, receiver != null ? recvOp.Type : null);
        var outs = new List<Place>();
        var given = Arguments(args, m, m.Params, ownerArgs, args.TypeArgs, reduced ? 1 : 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        BoundExpr? recv = null;
        if (reduced)
        {
            if (m.Params == null || m.Params.Count == 0 || !m.IsStatic) return No("call of an extension method", type, origin);
            var first = _b.Val(recvOp, receiver!);
            // The conversion of the receiver to the type of the first parameter is one that keeps the value (to object, to an interface, to a wider number)
            var to = m.Params[0].Type.Subst(ownerArgs, args.TypeArgs);
            if (first.Type.Canon != to.Canon)
            {
                var wide = Conversions.WidenedFor(first, to, origin) ?? Conversions.ForPlace(first, to, origin);
                if (wide == null) return No("extension receiver of " + first.Type.Name + " for " + to.Name, type, origin);
                first = wide;
            }
            given.Insert(0, first);
        }
        else if (!m.IsStatic)
        {
            if (callee is NameSyntax) recv = _b.Lvalues.This(owner.SelfType(), origin);
            else if (callee is MemberAccessSyntax member && IsReceiver(recvOp.Type)) recv = _b.Val(recvOp, member.Receiver);
            else return No("call receiver", type, origin);
        }
        else if (!(callee is NameSyntax) && !(callee is MemberAccessSyntax && typeReceiver)) return No("static callee", type, origin);
        BoundExpr built = new BoundCall(recv != null ? _b.Lvalues.Receiver(recv) : null, m, given, m.IsStatic ? ownerArgs : null, m.TypeParams != null && m.TypeParams.Count > 0 ? args.TypeArgs : null, type, origin);
        if (outs.Count > 0) built = new BoundOutCall(built, outs, type, origin);
        return new Operand(built, type, null);
    }

    // A call of a method the host declares (a --ref type). An argument the call omits is not given: the host has its own default.
    // A method of a host object is called on the object, and one of a host struct is a function of the host that takes the struct first
    private Operand HostCall(CallSyntax call, Symbol m, ArgList args, ExprSyntax? receiver, Operand recvOp, bool typeReceiver, TypeSym type, int origin)
    {
        var callee = call.Callee;
        if (m.TypeParams != null || m.IsExtension || m.Owner!.TypeParams.Count > 0) return No("call of a method of a host type", type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type) || type.Canon != m.Type.Canon) return No("call of type " + type.Name, type, origin);
        int count = ArgCount(call.Args);
        if (m.Params == null || count > m.Params.Count) return No("call arguments", type, origin);
        var parameters = new List<ParamSym>();
        for (int i = 0; i < count; i++) parameters.Add(m.Params[i]);
        var outs = new List<Place>();
        var given = Arguments(args, m, parameters, null, null, 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        BoundExpr? recv = null;
        if (m.IsStatic)
        {
            if (!(callee is NameSyntax) && !(callee is MemberAccessSyntax && typeReceiver)) return No("static callee", type, origin);
        }
        else
        {
            if (!(callee is MemberAccessSyntax) || !IsReceiver(recvOp.Type)) return No("call receiver", type, origin);
            recv = _b.Val(recvOp, receiver!);
        }
        // An out argument is given by a call that names the method on its receiver: the host gives the values after its result
        if (outs.Count > 0 && !(callee is MemberAccessSyntax)) return No("call of a method of a host type with out arguments", type, origin);
        BoundExpr built = new BoundCall(recv != null ? _b.Lvalues.Receiver(recv) : null, m, given, null, null, type, origin);
        if (outs.Count > 0) built = new BoundOutCall(built, outs, type, origin);
        return new Operand(built, type, null);
    }

    // ---- Methods of built-in types ----

    // A method of a built-in type called on a value: `list.Add(x)`, `x.CompareTo(y)`, `rng.Next(6)`, `n.ToString("F2")`
    private Operand BuiltinCall(CallSyntax call, Symbol m, ArgList args, bool isExt, ExprSyntax? receiver, Operand recvOp, bool typeReceiver, TypeSym type, int origin)
    {
        if (isExt || m.Kind != SymKind.Method) return No("call", type, origin);
        if (Builtins.HasOut(m)) return OutBuiltinCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (m.IsStatic) return StaticBuiltinCall(call, m, args, receiver, recvOp, typeReceiver, type, origin);
        if (!(call.Callee is MemberAccessSyntax) || receiver == null || typeReceiver) return No("call receiver", type, origin);
        int count = ArgCount(call.Args);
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
                if (count != 0 || rt.Kind == TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                return new Operand(_b.Conv.Text(recvOp, receiver, origin, "builtin " + m.Builtin + " on "), type, null);
            // ToString() of a value of a type parameter is the ToString() of its argument: the text of a value, the call of the method the argument declares.
            // It faults on null, which the text of a value in a concatenation does not: the value is marked as one that is not null
            case "TypeParam.ToString":
                {
                    if (count != 0 || rt.Kind != TypeKind.TypeParam) return No("builtin " + m.Builtin, type, origin);
                    // A struct the argument is runs its ToString() on the variable
                    return new Operand(Conversions.CalledText(_b.Lvalues.Receiver(_b.Val(recvOp, receiver)), origin), type, null);
                }
            case "Object.ToString":
                {
                    if (count != 0 || rt.Kind == TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                    if (rt.WithoutAnnotation().Kind != TypeKind.Object) return new Operand(_b.Conv.Text(recvOp, receiver, origin, "builtin " + m.Builtin + " on "), type, null);
                    return new Operand(Conversions.CalledText(_b.Val(recvOp, receiver), origin), type, null);
                }
            // `s.EnumerateRunes()` is what a foreach reads the characters of s from
            case "String.EnumerateRunes":
                if (count != 0 || rt.Kind != TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                return new Operand(new BoundRunes(_b.Val(recvOp, receiver), type, origin), type, null);
            case "String.ToString":
                {
                    if (count != 0 || rt.Kind != TypeKind.String) return No("builtin " + m.Builtin, type, origin);
                    var text = _b.Val(recvOp, receiver);
                    return new Operand(new BoundNonNull(text, text.Type, origin), type, null);
                }
            // `x.ToString("F2")`: the format is a constant. The empty format of a number is no format
            case "Enum.ToStringFormat":
            case "Float.ToStringFormat":
            case "Int.ToStringFormat":
                {
                    if (count != 1 || call.Args![0].Mods != 0) return No("builtin " + m.Builtin, type, origin);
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
                    if (!IsPlain(type) || type.Canon != (compare ? TypeSym.IntType : rt.Elem).Canon) return No("call of type " + type.Name, type, origin);
                    var on = _b.Val(recvOp, receiver);
                    if (on.Type.Canon != rt.Canon) return No("builtin " + m.Builtin + " on " + on.Type.Name, type, origin);
                    var given = Arguments(args, m, m.Params, rt.Args, null, 0, null, origin);
                    if (given == null) return new Operand(new BoundBad(type, origin), type, null);
                    if (given.Count != (m.Builtin == "Nullable.GetValueOrDefault" ? 0 : 1)) return No("builtin " + m.Builtin, type, origin);
                    return new Operand(new BoundBuiltinCall(_b.Lvalues.Receiver(on), m, given, null, type, origin), type, null);
                }
            case "Random.Next":
            case "Random.NextFloat":
            case "Random.Range":
                {
                    if (rt.Kind != TypeKind.Random || !IsPlain(type) || type.Canon != m.Type.Canon) return No("builtin " + m.Builtin, type, origin);
                    var on = _b.Val(recvOp, receiver);
                    var given = Arguments(args, m, m.Params, null, null, 0, null, origin);
                    if (given == null) return new Operand(new BoundBad(type, origin), type, null);
                    return new Operand(new BoundBuiltinCall(on, m, given, null, type, origin), type, null);
                }
        }
        if (m.Row == null) return No("builtin " + m.Builtin, type, origin);
        if (!IsPlain(rt) || BuiltinOwner(rt) == "" || m.BuiltinOwner != BuiltinOwner(rt)) return No("builtin " + m.Builtin + " on " + rt.Name, type, origin);
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (type.Kind != TypeKind.Void && type.Canon != m.Type.Subst(rt.Args, null).Canon) return No("call of type " + type.Name, type, origin);
        var recv = _b.Val(recvOp, receiver);
        var list = Arguments(args, m, m.Params, rt.Args, null, 0, null, origin);
        if (list == null) return new Operand(new BoundBad(type, origin), type, null);
        CheckFunctions(list, m.Row, 1);
        // A char argument of a string method is the string of that one character
        if (m.Builtin.StartsWith("String.") && m.Builtin.EndsWith("Char"))
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Type.Kind == TypeKind.Char) list[i] = Conversions.TextFor(_c.Interner, list[i], list[i].Pos, _b)!;
            }
        }
        return new Operand(new BoundBuiltinCall(_b.Lvalues.Receiver(recv), m, list, null, type, origin), type, null);
    }

    // A runtime operation that calls a function it is given (a comparison, a predicate) finds a null one where it is given.
    // first is the position the first of these arguments has in the call of the operation
    private static void CheckFunctions(List<BoundExpr> args, BuiltinRow runtime, int first)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (IsFunction(args[i].Type) && !(args[i] is BoundLambda) && !(args[i] is BoundMethodGroup) && TakesFunction(runtime, i + first)) args[i] = new BoundNonNull(args[i], args[i].Type, args[i].Pos);
        }
    }

    // Whether the index-th argument of the operation is a function it calls
    private static bool TakesFunction(BuiltinRow row, int index)
    {
        return index < row.Params.Length && row.Params[index] == BuiltinParam.Fn;
    }

    // The TinySystem types whose static methods are the methods of the runtime under the name of the type (`TinySystem.Math.Sqrt`)
    private static bool IsFacade(TypeSym? on)
    {
        if (on == null || on.Kind != TypeKind.StaticRef) return false;
        return on.Name == "TinySystem.Math" || on.Name == "TinySystem.String" || on.Name == "TinySystem.List" || on.Name == "TinySystem.Dict";
    }

    // A static method of a built-in type, called on the name of the type: `Console.WriteLine(x)`, `string.Join(sep, list)`, `char.IsDigit(c)`, `MathF.Sqrt(x)`
    private Operand StaticBuiltinCall(CallSyntax call, Symbol m, ArgList args, ExprSyntax? receiver, Operand recvOp, bool typeReceiver, TypeSym type, int origin)
    {
        if (!(call.Callee is MemberAccessSyntax) || receiver == null || !typeReceiver) return No("builtin " + m.Builtin, type, origin);
        var on = recvOp.Type;
        TypeSym? facade = IsFacade(on) ? on : null;
        if (type.Kind != TypeKind.Void && !IsPlain(type)) return No("call of type " + type.Name, type, origin);
        if (facade == null && (m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write"))
        {
            var printed = new List<BoundExpr>();
            if (call.Args != null)
            {
                for (int i = 0; i < call.Args.Count; i++)
                {
                    var a = call.Args[i];
                    if (a.Mods != 0) return No("builtin " + m.Builtin, type, origin);
                    var text = PrintOperand(args.Raw![i], args.Ops[i], a.Value, origin);
                    if (text == null) return new Operand(new BoundBad(type, origin), type, null);
                    printed.Add(text);
                }
            }
            if (printed.Count > 1) return No("builtin " + m.Builtin, type, origin);
            return new Operand(new BoundBuiltinCall(null, m, printed, null, type, origin), type, null);
        }
        if (Builtins.IsJoin(m) && ArgCount(call.Args) == 2) return Join(call, m, args, facade, type, origin);
        if (m.Row == null && !Builtins.IsJoin(m)) return No("builtin " + m.Builtin, type, origin);
        var given = Arguments(args, m, m.Params, null, args.TypeArgs, 0, null, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        if (m.Row != null) CheckFunctions(given, m.Row, 0);
        return new Operand(new BoundBuiltinCall(null, m, given, facade, type, origin), type, null);
    }

    // What Console.WriteLine writes for an argument: an integer and a string are written as they are, and any other value as its text.
    // The argument is the value converted to object (given); the text is made from the value before that conversion (written)
    private BoundExpr? PrintOperand(Operand written, Operand given, Syntax at, int origin)
    {
        var inner = _b.Conv.IsBoxing(written.Type, given.Type) ? written : given;
        var t = inner.Type;
        if (written.Type.Canon != t.Canon)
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
        if (value.Type.Canon != t.Canon)
        {
            _b.Refuse("print of " + value.Type.Name);
            return null;
        }
        if ((IsInteger(t) && t.Kind != TypeKind.Char || t.Kind == TypeKind.String) && ToStringOf(t) == null) return value;
        // A value of a type that has no text is given as it is: the backends say which of them they write
        var text = Conversions.TextFor(_c.Interner, value, origin, _b);
        return text != null ? text : value;
    }

    // `string.Join(separator, values)`: values is a List, an array, or the keys or the values of a Dictionary
    private Operand Join(CallSyntax call, Symbol m, ArgList args, TypeSym? facade, TypeSym type, int origin)
    {
        var first = call.Args![0];
        var second = call.Args[1];
        if (first.Mods != 0 || second.Mods != 0) return No("builtin " + m.Builtin, type, origin);
        var separator = _b.Val(args.Ops[0], first.Value);
        if (separator.Type.Kind != TypeKind.String) return No("builtin " + m.Builtin + " with a separator of type " + separator.Type.Name, type, origin);
        // The values as written: a conversion that keeps them as they are is not part of the call
        var joined = args.Raw![1];
        var vt = joined.Type;
        if (!IsPlain(vt)) return No("builtin " + m.Builtin + " of " + vt.Name, type, origin);
        var values = _b.Val(joined, second.Value);
        if (values.Type.Canon != vt.Canon) return No("builtin " + m.Builtin + " of " + values.Type.Name, type, origin);
        var list = new List<BoundExpr>();
        list.Add(separator);
        list.Add(values);
        return new Operand(new BoundBuiltinCall(null, m, list, facade, type, origin), type, null);
    }

    // A built-in method that gives a second value through an out parameter: `d.TryGetValue(key, out v)`, `int.TryParse(s, out n)`, `float.TryParse(s, out f)`
    private Operand OutBuiltinCall(CallSyntax call, Symbol m, ArgList args, ExprSyntax? receiver, Operand recvOp, bool typeReceiver, TypeSym type, int origin)
    {
        if (type.Kind != TypeKind.Bool || ArgCount(call.Args) != 2 || m.Params == null || m.Params.Count != 2 || !m.Params[1].IsOut) return No("builtin " + m.Builtin, type, origin);
        if (!(call.Callee is MemberAccessSyntax) || receiver == null) return No("call receiver", type, origin);
        BoundExpr? recv = null;
        List<TypeSym>? typeArgs = null;
        if (m.Builtin == "Dict.TryGetValue")
        {
            var rt = recvOp.Type;
            if (m.IsStatic || typeReceiver || rt.Kind != TypeKind.Dict || !IsCollection(rt)) return No("builtin " + m.Builtin + " on " + rt.Name, type, origin);
            recv = _b.Val(recvOp, receiver);
            if (recv.Type.Canon != rt.Canon) return No("builtin " + m.Builtin + " on " + recv.Type.Name, type, origin);
            typeArgs = rt.Args;
        }
        else if (!m.IsStatic || !typeReceiver) return No("builtin " + m.Builtin, type, origin);
        var outs = new List<Place>();
        var given = Arguments(args, m, m.Params, typeArgs, null, 0, outs, origin);
        if (given == null) return new Operand(new BoundBad(type, origin), type, null);
        if (given.Count != 1 || outs.Count != 1) return No("builtin " + m.Builtin, type, origin);
        return new Operand(new BoundOutCall(new BoundBuiltinCall(recv, m, given, null, type, origin), outs, type, origin), type, null);
    }

    // ---- The rows of the catalog the subset leaves out ----

    // A call: m the method chosen (null for none), args its arguments, recvType the type of the receiver, type the type of the call
    private void RefuseCall(ExprSyntax call, Symbol? m, ArgList? args, TypeSym? recvType, TypeSym type)
    {
        // Only a call written as one has a method chosen (`with` has none)
        if (m != null && args != null && call is CallSyntax written) RefuseMethod(written, m, args, recvType);
        _b.RefuseDouble(call, type, null, args != null ? args.TypeArgs : null);
    }

    // A call, after overload resolution chose its method and converted its arguments
    private void RefuseMethod(CallSyntax call, Symbol m, ArgList args, TypeSym? recvType)
    {
        int shift = args.Recv != null ? 1 : 0;
        // GC.Collect() is written in the body of a static Main or in top-level statements, outside lambdas:
        // the only place where every reference the running code holds is a local of one known function (il-spec §13).
        // Runtime, C output only: the collection of the C output knows only those locals. The VM saves its frames, whose registers are roots
        if (m.Builtin == "GC.Collect")
        {
            bool main = _b.Member != null && _c.DeclOf(_b.Member) is MethodSyntax declared && declared.Name == "Main" && (declared.Mods & Mods.Static) != 0;
            bool topLevel = _b.Member == null && _b.Type == null;
            if (_b.Lambda != null || !(topLevel || main)) _b.RefuseRow(Refusal.Syntax("GcCollectOutsideMain", Reason.Runtime, Outputs.C), call);
        }
        // The `out` arguments of a method of the program are decided when the bind of the body ends, when every capture is known (BinderState.EndBody)
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && !m.Owner.IsRef && call.Args != null && AnyOut(call.Args))
        {
            var outs = new List<LocalSym?>();
            for (int i = 0; i < call.Args.Count; i++)
            {
                var op = args.Ops[i + shift];
                outs.Add((call.Args[i].Mods & Mods.Out) != 0 && op.IsBound && op.E is LocalPlace named ? named.Local : null);
            }
            _b.Facts.OutCalls.Add(new OutCall(_b.File!, call, outs));
        }
        // `?.ToString()` on Rune? is outside the subset
        if (m.Builtin == "Rune.ToString" && call.Callee is MemberAccessSyntax conditional && conditional.Conditional) _b.RefuseRow(Refusal.Syntax("UnsupportedToString(System.Text.Rune)", Reason.Semantic), call);
        // Console.WriteLine writes its arguments as text
        if ((m.Builtin == "Console.WriteLine" || m.Builtin == "Console.Write") && call.Args != null && args.Raw != null)
        {
            for (int i = 0; i < call.Args.Count; i++)
            {
                var a = call.Args[i];
                if (!args.Raw[i].IsBound) continue;
                var written = args.Raw[i].Type;
                var given = args.Ops[i].Type;
                _b.Conv.RefuseText(a.Value, written, written.Canon != given.Canon && Subset.IsReferenceTarget(given));
            }
        }
        // string.Join elements must be of a type that has a text
        if ((m.Builtin == "String.Join" || m.Builtin == "String.JoinAny") && call.Args != null && call.Args.Count == 2 && args.Raw != null)
        {
            var values = args.Raw[1].Type;
            // A type parameter is decided when the method is closed (assemble checks each instance)
            var elem = values != null ? Builtins.JoinElementWithoutText(values) : null;
            if (elem != null) _b.RefuseRow(Refusal.Syntax("UnsupportedToString(" + elem.FullDisplay() + ")", Reason.Semantic), call.Args[1].Value);
        }
        // An operation that compares elements is left out on elements that hold a Utf8Bytes (.NET equality compares the byte[] inside Utf8Bytes by reference).
        // The collection is the receiver, or the first argument of the method of TinySystem that names it
        if (m.Row != null && Builtins.ComparesElements(m.Row))
        {
            var collection = recvType != null && recvType.Kind != TypeKind.StaticRef ? recvType : args.Ops[shift].Type;
            if (Subset.ContainsUtf8Bytes(collection.Elem))
            {
                var bcl = Builtins.BclKey(Builtins.OwnerKey(collection, false));
                var owner = recvType != null && recvType.Kind == TypeKind.StaticRef ? recvType.Name : bcl != null ? BclCatalog.TypeDisplay(bcl) : null;
                _b.RefuseRow(Refusal.Api(owner + "." + m.Name, Reason.Semantic), call.Callee);
            }
        }
        if (m.Kind == SymKind.Method && m.Builtin == "" && m.Owner != null && m.Owner.IsRef && Subset.HostOverloadCount(m) > 1) _b.RefuseRow(Refusal.Syntax("MethodOverload", Reason.Runtime), call.Callee);
    }

    private static bool AnyOut(List<ArgSyntax> args)
    {
        foreach (var a in args)
        {
            if ((a.Mods & Mods.Out) != 0) return true;
        }
        return false;
    }
}
