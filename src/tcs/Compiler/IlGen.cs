using System.Collections.Generic;

namespace Tcs;

// Ordered bound tree → IL. Each bound node becomes the IL node of the same meaning: this makes no decision about order, copies or checks.
public sealed class IlGen
{
    private readonly IlBuild _names;

    public IlGen(IlBuild names)
    {
        _names = names;
    }

    public IlBlock Block(BoundBlock block)
    {
        var acc = new List<IlStat>();
        foreach (var s in block.Stats) acc.Add(Stat(s));
        return new IlBlock(acc);
    }

    private IlStat Stat(BoundStat s)
    {
        if (s is BoundLocalDecl decl)
            return new IlLocal(decl.Local.IlName, decl.Init != null ? Expr(decl.Init) : null, IlTypes.Type(decl.DeclaredType), decl.Origin);
        if (s is BoundExprStat stat)
        {
            if (stat.E is BoundOutCall dropped) return OutCall(null, dropped, stat.Origin);
            if (stat.E is BoundAssign assign)
            {
                if (assign.Value is BoundOutCall valued) return OutCall(assign.Target, valued, stat.Origin);
                // An assignment to a property is a call of its set accessor
                if (assign.Target is BoundProperty set) return new IlCallStat(IlBuild.PropSet(set.Recv != null ? Expr(set.Recv) : null, _names.N(set.Property), StaticOwner(set), Expr(assign.Value), null, new List<IlExpr>()), stat.Origin);
                return new IlAssign(Expr(assign.Target), Expr(assign.Value), stat.Origin);
            }
            return new IlCallStat(Expr(stat.E), stat.Origin);
        }
        if (s is BoundIf branch) return If(branch);
        if (s is BoundWhile loop) return new IlWhile(Expr(loop.Cond), Block(loop.Body), loop.Step != null ? Block(loop.Step) : null, loop.Origin);
        // The condition is evaluated after the body, at its own position
        if (s is BoundDoWhile repeat) return new IlRepeat(Block(repeat.Body), IlTyped.WithOrigin(Expr(repeat.Cond), repeat.Cond.Origin), repeat.Origin);
        if (s is BoundCount count) return new IlNumericFor(count.Local.IlName, Expr(count.Start), Expr(count.Limit), count.Inclusive, Block(count.Body), count.Origin);
        if (s is BoundScope scope) return new IlDo(Block(scope.Body), scope.Origin);
        if (s is BoundBreakScope breaks) return new IlBreakScope(Block(breaks.Body), breaks.Origin);
        if (s is BoundNoMatch) return IlBuild.NoMatch();
        if (s is BoundForeach each)
        {
            var collection = Expr(each.Collection);
            if (each.Collection.Type.Kind == TypeKind.Dict) return new IlForeachDict(each.Local.IlName, collection, Block(each.Body), each.Origin);
            if (each.Collection.Type.Kind == TypeKind.HashSet) collection = IlBuild.HashSetElements(collection);
            return new IlForeachList(each.Local.IlName, collection, Block(each.Body), each.Origin);
        }
        if (s is BoundReturn ret) return new IlReturn(ret.Value != null ? Expr(ret.Value) : null, ret.Origin);
        if (s is BoundBreak) return new IlBreak(s.Origin);
        return new IlContinue(s.Origin);
    }

    // A call that also writes places is a multiple assignment: the targets are the place of the value of the call (when it gives one), then the places of the out arguments
    private IlStat OutCall(BoundExpr? result, BoundOutCall call, IlPos? origin)
    {
        var targets = new List<IlExpr>();
        if (result != null) targets.Add(Expr(result));
        foreach (var place in call.Outs) targets.Add(Expr(place));
        return new IlMultiAssign(targets, One(Expr(call.Call)), false, origin);
    }

    // An else that is one if becomes the next arm. The condition of a later arm is evaluated at its own position
    private IlStat If(BoundIf first)
    {
        var arms = new List<IlArm>();
        IlBlock? otherwise = null;
        var current = first;
        while (true)
        {
            var cond = Expr(current.Cond);
            arms.Add(new IlArm(current == first ? cond : IlTyped.WithOrigin(cond, current.Cond.Origin), Block(current.Then)));
            if (current.Else == null) break;
            if (current.Else.Stats.Count == 1 && current.Else.Stats[0] is BoundIf next)
            {
                current = next;
                continue;
            }
            otherwise = Block(current.Else);
            break;
        }
        return new IlIf(arms, otherwise, first.Origin);
    }

    // A closure has its body as an expression when the body is one: the return of a value, or one call whose value is dropped.
    // The names it captures are found on the IL (IlCaptures)
    private IlExpr Lambda(BoundLambda function)
    {
        var parameters = new List<string>();
        foreach (var p in function.Params) parameters.Add(p.IlName);
        if (function.Body.Stats.Count == 1)
        {
            var only = function.Body.Stats[0];
            if (only is BoundReturn ret && ret.Value != null) return IlCaptures.Closure(parameters, null, Expr(ret.Value), null, null);
            if (only is BoundExprStat stat && !(stat.E is BoundAssign) && !(stat.E is BoundOutCall)) return IlCaptures.Closure(parameters, null, Expr(stat.E), null, null);
        }
        return IlCaptures.Closure(parameters, Block(function.Body), null, null, null);
    }

    // The type that has the accessors of a static property, or null for a property of an object
    private string? StaticOwner(BoundProperty property)
    {
        return property.Recv == null ? _names.TypeRef(property.Property.Owner!) : null;
    }

    private IlExpr Expr(BoundExpr e)
    {
        return IlBuild.TypedAs(Untyped(e), e.Type);
    }

    private IlExpr Untyped(BoundExpr e)
    {
        if (e is BoundLiteral lit)
        {
            if (lit.Value.Kind == ConstKind.Null) return IlLiterals.Null();
            // An enum member is its number, with the type of the enum
            if (lit.Type.Kind == TypeKind.Enum) return new IlLit(IlLitKind.Int, lit.Value.I, 0f, "", IlTypes.Type(lit.Type), null);
            return IlLiterals.Of(lit.Value);
        }
        if (e is BoundConditional choice) return IlTyping.Ternary(Expr(choice.Cond), Expr(choice.WhenTrue), Expr(choice.WhenFalse), null);
        if (e is BoundLocal local) return new IlVar(local.Local.IlName, IlTypes.ValueType(local.Type), null);
        if (e is BoundThis me) return new IlVar("self", IlTypes.Type(me.Type), null);
        if (e is BoundNonNull check)
        {
            var value = Expr(check.E);
            return new IlNonNull(value, value.Ty, value.Origin);
        }
        if (e is BoundTypeTest test) return IlBuild.TypeCheck(Expr(test.E), test.E.Type, test.Target)!;
        if (e is BoundField field) return new IlField(Expr(field.Recv), _names.N(field.Field), null, null);
        if (e is BoundProperty get) return IlBuild.PropGet(get.Recv != null ? Expr(get.Recv) : null, _names.N(get.Property), StaticOwner(get), null, new List<IlExpr>(), null);
        if (e is BoundStaticField stat) return new IlStaticField(_names.TypeRef(stat.Field.Owner!), _names.N(stat.Field), IlBuild.ValueTypeOf(stat.Field.Type), null);
        if (e is BoundCall call)
        {
            var args = new List<IlExpr>();
            foreach (var a in call.Args) args.Add(Expr(a));
            if (call.Recv == null) return _names.StaticCall(call.Method.Owner!, _names.N(call.Method), args, null, null);
            return new IlInvoke(Expr(call.Recv), _names.N(call.Method), args, null, null);
        }
        if (e is BoundInvoke invoke)
        {
            var args = new List<IlExpr>();
            foreach (var a in invoke.Args) args.Add(Expr(a));
            return new IlDynCall(Expr(invoke.Callee), args, null, null);
        }
        if (e is BoundMethodGroup group) return new IlMethodGroup(_names.TypeRef(group.Method.Owner!), _names.N(group.Method), null, null);
        if (e is BoundLambda function) return Lambda(function);
        if (e is BoundElement element) return IlBuild.Element(element.Recv.Type, Expr(element.Recv), Expr(element.Index));
        if (e is BoundBuiltinMember member) return IlBuild.BuiltinMember(member.Member, member.Recv.Type, Expr(member.Recv))!;
        if (e is BoundBuiltinCall builtin)
        {
            var args = new List<IlExpr>();
            foreach (var a in builtin.Args) args.Add(Expr(a));
            var joined = IlBuild.IsJoin(builtin.Method) && builtin.Args.Count == 2 ? builtin.Args[1].Type : null;
            return _names.BoundBuiltinCall(builtin.Method, builtin.Recv != null ? builtin.Recv.Type : null, builtin.Recv != null ? Expr(builtin.Recv) : null, args, joined);
        }
        if (e is BoundNew made)
        {
            var args = new List<IlExpr>();
            foreach (var a in made.Args) args.Add(Expr(a));
            if (IlTypes.IsUtf8Bytes(made.Type)) return IlBuild.NewUtf8Bytes(made.Type, args);
            return _names.NewObject(made.Type, made.Ctor, args);
        }
        if (e is BoundWith copied)
        {
            var overrides = new List<IlOverride>();
            for (int i = 0; i < copied.Members.Count; i++) overrides.Add(new IlOverride(_names.N(copied.Members[i]), Expr(copied.Values[i])));
            return new IlWith(Expr(copied.Src), overrides, null, null);
        }
        if (e is BoundNewCollection collection) return IlBuild.NewCollection(collection.Type);
        if (e is BoundNewArray array) return _names.NewArray(array.Type.Elem, Expr(array.Length));
        if (e is BoundItems items)
        {
            var entries = new List<IlTableEntry>();
            foreach (var item in items.Items) entries.Add(new IlTableEntry(null, Expr(item), null));
            return new IlTable(entries, IlTypes.Type(items.Type.Elem), null, items.Type.Kind == TypeKind.Array, null, null, null);
        }
        if (e is BoundListCopy copy) return new IlCall("List.Copy", One(Expr(copy.Source)), null, null);
        // Negation in a checked context faults on int.MinValue (il-spec §5)
        if (e is BoundUnary negated && negated.Op == BoundUnaryOp.IntNegChecked) return new IlCall("__tcs_cneg", One(Expr(negated.E)), null, null);
        if (e is BoundUnary has && has.Op == BoundUnaryOp.HasValue) return IlTyping.NullableHasValue(Expr(has.E), null);
        if (e is BoundUnary unary) return IlTyping.Un(unary.Op == BoundUnaryOp.BoolNot ? IlUnOp.Not : unary.Op == BoundUnaryOp.IntNot ? IlUnOp.BitNot : IlUnOp.Neg, Expr(unary.E), null);
        if (e is BoundConversion conv)
        {
            if (conv.Kind == BoundConversionKind.Reference || conv.Kind == BoundConversionKind.Box) return IlBuild.UpcastTo(conv.Type, Expr(conv.E));
            if (conv.Kind == BoundConversionKind.Cast) return IlBuild.ReferenceCast(Expr(conv.E), conv.E.Type, conv.Type, true);
            // A float as an int goes toward zero, and an int as a char is checked (il-spec §5, il-reference)
            if (conv.Kind == BoundConversionKind.FloatToInt) return new IlCall("__tcs_trunc", One(Expr(conv.E)), IlType.Int, null);
            if (conv.Kind == BoundConversionKind.IntToChar) return new IlCall("__tcs_char", One(Expr(conv.E)), null, null);
            if (conv.Kind == BoundConversionKind.ToNullable) return IlTyping.NullableWrap(Expr(conv.E), IlTypes.Type(conv.Type.Elem), null);
            if (conv.Kind == BoundConversionKind.FromNullable) return IlTyping.NullableValue(Expr(conv.E), null);
            if (conv.Kind == BoundConversionKind.As) return IlBuild.AsDesignated(Expr(conv.E), conv.Type);
            if (conv.Kind == BoundConversionKind.IntToText) return new IlCall("__tcs_str", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.FloatToText) return new IlCall("__tcs_fstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.BoolToText) return new IlCall("__tcs_bstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.CharToText) return new IlCall("__tcs_cstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.EnumToText) return IlBuild.FormatEnum(conv.E.Type, Expr(conv.E), "G")!;
            if (conv.Kind == BoundConversionKind.Integer) return AsInteger(Expr(conv.E), IlTypes.ValueType(conv.Type));
            return IlTyping.NumericConvert(Expr(conv.E), IlType.Float, false, null);
        }
        var bin = (BoundBinary)e;
        var l = Expr(bin.L);
        var r = Expr(bin.R);
        switch (bin.Op)
        {
            // Integer division and remainder fault on a zero divisor and on int.MinValue / -1 (il-spec §5)
            case BoundBinaryOp.IntDiv: return new IlCall("__tcs_idiv", Two(l, r), IlBuild.ValueTypeOf(bin.Type), null);
            case BoundBinaryOp.IntRem: return new IlCall("__tcs_irem", Two(l, r), IlBuild.ValueTypeOf(bin.Type), null);
            // + - * in a checked context fault when the result is not an int (il-spec §5)
            case BoundBinaryOp.IntAddChecked: return new IlCall("__tcs_cadd", Two(l, r), null, null);
            case BoundBinaryOp.IntSubChecked: return new IlCall("__tcs_csub", Two(l, r), null, null);
            case BoundBinaryOp.IntMulChecked: return new IlCall("__tcs_cmul", Two(l, r), null, null);
        }
        if (bin.Op == BoundBinaryOp.StringConcat) return IlTyping.Bin(IlBinOp.Concat, Text(bin.L, l), Text(bin.R, r), null);
        var op = IlOp(bin.Op);
        if (op != IlBinOp.Eq && op != IlBinOp.Ne) return IlTyping.Bin(op, l, r, null);
        // The identity of two values that may hold a record: == on the IL compares the fields of a record
        bool literal = bin.L is BoundLiteral || bin.R is BoundLiteral;
        if ((bin.Op == BoundBinaryOp.RefEq || bin.Op == BoundBinaryOp.RefNe) && !literal && IlBuild.IsReferenceEquality(bin.L.Type, bin.R.Type))
        {
            var same = new IlCall("__tcs_refeq", Two(l, r), IlType.Bool, null);
            if (op == IlBinOp.Eq) return same;
            return IlTyping.Paren(IlTyping.Un(IlUnOp.Not, same, null), null);
        }
        return IlTyping.Bin(op, IlBuild.EqualityOperand(l, r), IlBuild.EqualityOperand(r, l), null);
    }

    // The same integer as a value of another integer type: the type goes on the IL node, which runs as it did.
    // A conditional gives the value of one of its arms, and an arm is a value of the type of the conditional: the type goes on the arms too
    private static IlExpr AsInteger(IlExpr e, IlType type)
    {
        if (e is IlTernary choice) return new IlTernary(choice.Cond, AsInteger(choice.T, type), AsInteger(choice.F, type), type, choice.Origin);
        if (e is IlParen paren) return new IlParen(AsInteger(paren.E, type), type, paren.Origin);
        return IlTyped.With(e, type);
    }

    private static IlBinOp IlOp(BoundBinaryOp op)
    {
        switch (op)
        {
            case BoundBinaryOp.IntAdd:
            case BoundBinaryOp.FloatAdd:
                return IlBinOp.AddNum;
            case BoundBinaryOp.IntSub:
            case BoundBinaryOp.FloatSub:
                return IlBinOp.Sub;
            case BoundBinaryOp.IntMul:
            case BoundBinaryOp.FloatMul:
                return IlBinOp.Mul;
            case BoundBinaryOp.FloatDiv:
                return IlBinOp.DivNum;
            case BoundBinaryOp.IntEq:
            case BoundBinaryOp.FloatEq:
            case BoundBinaryOp.BoolEq:
            case BoundBinaryOp.EnumEq:
            case BoundBinaryOp.StringEq:
            case BoundBinaryOp.RefEq:
            // == on the IL compares the members of two records
            case BoundBinaryOp.RecordEq:
                return IlBinOp.Eq;
            case BoundBinaryOp.IntNe:
            case BoundBinaryOp.FloatNe:
            case BoundBinaryOp.BoolNe:
            case BoundBinaryOp.EnumNe:
            case BoundBinaryOp.StringNe:
            case BoundBinaryOp.RefNe:
            case BoundBinaryOp.RecordNe:
                return IlBinOp.Ne;
            case BoundBinaryOp.IntLt:
            case BoundBinaryOp.FloatLt:
                return IlBinOp.Lt;
            case BoundBinaryOp.IntLe:
            case BoundBinaryOp.FloatLe:
                return IlBinOp.Le;
            case BoundBinaryOp.IntGt:
            case BoundBinaryOp.FloatGt:
                return IlBinOp.Gt;
            case BoundBinaryOp.IntGe:
            case BoundBinaryOp.FloatGe:
                return IlBinOp.Ge;
            case BoundBinaryOp.IntAnd:
                return IlBinOp.BitAnd;
            case BoundBinaryOp.IntOr:
                return IlBinOp.BitOr;
            case BoundBinaryOp.IntXor:
                return IlBinOp.BitXor;
            case BoundBinaryOp.IntShl:
                return IlBinOp.Shl;
            case BoundBinaryOp.IntShr:
                return IlBinOp.Shr;
            case BoundBinaryOp.BoolAnd:
                return IlBinOp.And;
            case BoundBinaryOp.Coalesce:
                return IlBinOp.Coalesce;
        }
        return IlBinOp.Or;
    }

    // The IL of a string operand of a concatenation: a null string is the empty string. A literal, a concatenation and the text of a value are never null
    private static IlExpr Text(BoundExpr operand, IlExpr il)
    {
        if (operand is BoundLiteral lit && lit.Value.Kind == ConstKind.String) return il;
        if (operand is BoundBinary bin && bin.Op == BoundBinaryOp.StringConcat) return il;
        if (operand is BoundConversion conv && IsText(conv.Kind)) return il;
        return IlTyping.Paren(IlTyping.Bin(IlBinOp.Coalesce, il, IlLiterals.Str(""), null), null);
    }

    // The conversions that give the text of a value: a string that is never null
    private static bool IsText(BoundConversionKind kind)
    {
        return kind == BoundConversionKind.IntToText || kind == BoundConversionKind.FloatToText || kind == BoundConversionKind.BoolToText || kind == BoundConversionKind.CharToText || kind == BoundConversionKind.EnumToText;
    }

    private static List<IlExpr> One(IlExpr a)
    {
        var r = new List<IlExpr>();
        r.Add(a);
        return r;
    }

    private static List<IlExpr> Two(IlExpr a, IlExpr b)
    {
        var r = new List<IlExpr>();
        r.Add(a);
        r.Add(b);
        return r;
    }
}
