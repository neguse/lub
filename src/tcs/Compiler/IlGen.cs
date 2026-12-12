using System.Collections.Generic;

namespace Tcs;

// Ordered bound tree → IL. Each bound node becomes the IL node of the same meaning: this makes no decision about order, copies or checks.
// What a node means in IL that depends on its types is read here from the types of the node (a method of a struct is a function of its type that takes the struct,
// a static member of a host type is a value or a function of the host, an operator on an enum of a narrow type wraps to its range).
// Nothing here reads syntax.
public sealed class IlGen
{
    // The type the body is a member of (null for the top-level statements): a body of a generic type has what the type takes for each type argument in a variable
    private readonly TypeDeclSym? _decl;
    // The bound nodes that had no IL (a bug of the builder, which makes only nodes that have one)
    public readonly List<string> Unmapped = new List<string>();

    public IlGen(TypeDeclSym? decl)
    {
        _decl = decl;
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
        {
            // A double is computed as a float: a temporary that holds one is a float (no local is declared as a double; il-spec §3)
            var type = decl.DeclaredType.Kind == TypeKind.Double ? IlType.Float : IlTypes.Type(decl.DeclaredType);
            return new IlLocal(decl.Local.IlName, decl.Init != null ? Expr(decl.Init) : null, type, decl.Origin);
        }
        if (s is BoundExprStat stat)
        {
            if (stat.E is BoundOutCall dropped) return OutCall(null, dropped, stat.Origin);
            if (stat.E is BoundAssign assign)
            {
                if (assign.Value is BoundOutCall valued) return OutCall(assign.Target, valued, stat.Origin);
                // An assignment to a property is a call of its set accessor
                if (assign.Target is BoundProperty set) return new IlCallStat(PropSet(set.Recv != null ? Expr(set.Recv) : null, N(set.Property), StaticOwner(set), Expr(assign.Value), StructOwner(set), StaticArgs(set)), stat.Origin);
                // A value that is evaluated and dropped
                if (assign.Target is BoundDiscard) return new IlLocal("_", Expr(assign.Value), null, stat.Origin);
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
        if (s is BoundNoMatch) return new IlCallStat(new IlCall("__tcs_nomatch", new List<IlExpr>(), IlType.Void, null), null);
        if (s is BoundForeach each)
        {
            var collection = Expr(each.Collection);
            if (each.Collection.Type.Kind == TypeKind.Dict) return new IlForeachDict(each.Local.IlName, collection, Block(each.Body), each.Origin);
            if (each.Collection.Type.Kind == TypeKind.String) return new IlForeachRunes(each.Local.IlName, collection, Block(each.Body), each.Origin);
            if (each.Collection.Type.Kind == TypeKind.HashSet) collection = HashSetElements(collection);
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
        return property.Recv == null ? TypeRef(property.Property.Owner!) : null;
    }

    // The struct that has the accessors of a property of a struct (they are functions of the type that take the struct), or null
    private string? StructOwner(BoundProperty property)
    {
        return property.Recv != null && IlTypes.IsUserStruct(property.Recv.Type) ? TypeRef(property.Property.Owner!) : null;
    }

    // What the accessors of a static property of a generic type take after their own arguments: the default value of each type argument of the type
    private List<IlExpr> StaticArgs(BoundProperty property)
    {
        var r = new List<IlExpr>();
        if (property.Recv != null || property.TypeArgs == null || !IlTypes.PassesTypeArgDefaults(property.Property.Owner)) return r;
        foreach (var a in property.TypeArgs) r.Add(DefaultIl(a));
        return r;
    }

    private IlExpr Expr(BoundExpr e)
    {
        return TypedAs(Untyped(e), e.Type);
    }

    private IlExpr Untyped(BoundExpr e)
    {
        // The nodes a body is mostly made of come first
        if (e is BoundLiteral lit)
        {
            if (lit.Value.Kind == ConstKind.Null) return IlLiterals.Null();
            // An enum member is its number, with the type of the enum
            if (lit.Type.Kind == TypeKind.Enum) return new IlLit(IlLitKind.Int, lit.Value.I, 0f, "", IlTypes.Type(lit.Type), null);
            return IlLiterals.Of(lit.Value);
        }
        if (e is BoundLocal local) return new IlVar(local.Local.IlName, IlTypes.ValueType(local.Type), null);
        if (e is BoundThis me) return new IlVar("self", IlTypes.Type(me.Type), null);
        if (e is BoundField field) return new IlField(Expr(field.Recv), N(field.Field), null, null);
        if (e is BoundCall call)
        {
            var args = new List<IlExpr>();
            foreach (var a in call.Args) args.Add(Expr(a));
            // A generic method takes, after its own arguments, what it needs to know of each type argument: its default value, or for a struct how to make and copy one
            if (call.TypeArgs != null)
            {
                foreach (var t in call.TypeArgs) args.Add(TypeArgDefaultValue(t));
            }
            if (call.Recv == null) return StaticCall(call.Method.Owner!, CallName(call.Method), args, null, null);
            // A method of a struct is a function of the type that takes the struct first (il-spec §10)
            if (IlTypes.IsUserStruct(call.Recv.Type))
            {
                var all = new List<IlExpr>();
                all.Add(Expr(call.Recv));
                foreach (var a in args) all.Add(a);
                return StaticCall(call.Method.Owner!, N(call.Method), all, null, null);
            }
            return new IlInvoke(Expr(call.Recv), N(call.Method), args, null, null);
        }
        if (e is BoundBinary binary) return Binary(binary);
        if (e is BoundNonNull check)
        {
            var value = Expr(check.E);
            return new IlNonNull(value, value.Ty, value.Origin);
        }
        if (e is BoundConditional choice) return IlTyping.Ternary(Expr(choice.Cond), Expr(choice.WhenTrue), Expr(choice.WhenFalse), null);
        if (e is BoundTypeTest test) return TypeCheck(Expr(test.E), test.E.Type, test.Target)!;
        // The get accessor of a static property is a function of its type (of the host, for a property of a host type)
        if (e is BoundProperty shared && shared.Recv == null) return StaticCall(shared.Property.Owner!, "get_" + N(shared.Property), StaticArgs(shared), null, null);
        if (e is BoundProperty get) return PropGet(Expr(get.Recv!), N(get.Property), StructOwner(get));
        if (e is BoundDefault zero) return DefaultIl(zero.Type);
        if (e is BoundCopy own)
        {
            var value = Expr(own.E);
            // A value of a type parameter is copied by what its argument says (a struct is copied, and any other value is itself)
            if (own.Type.Kind == TypeKind.TypeParam)
            {
                var passed = TypeArgDefaultIl(own.Type);
                return passed != null ? new IlCall("__tcs_tc", Two(passed, value), value.Ty, null) : value;
            }
            return new IlStructCopy(value, own.Type.Kind == TypeKind.Nullable, value.Ty, null);
        }
        if (e is BoundStaticField stat) return StaticField(stat.Field);
        if (e is BoundRecord record)
        {
            var entries = new List<IlTableEntry>();
            for (int i = 0; i < record.Members.Count; i++) entries.Add(new IlTableEntry(null, Expr(record.Values[i]), N(record.Members[i])));
            return new IlTable(entries, null, null, false, IlTypes.Type(record.Type), null, null);
        }
        if (e is BoundHostOperator computed)
        {
            var first = Expr(computed.Operands[0]);
            if (computed.Operands.Count == 1) return IlTyping.Un(IlUnOp.Neg, first, null);
            var second = Expr(computed.Operands[1]);
            switch (computed.Op)
            {
                case "+": return IlTyping.Bin(IlBinOp.AddNum, first, second, null);
                case "-": return IlTyping.Bin(IlBinOp.Sub, first, second, null);
                case "*": return IlTyping.Bin(IlBinOp.Mul, first, second, null);
                case "/": return IlTyping.Bin(IlBinOp.DivNum, first, second, null);
                case "==": return IlTyping.Bin(IlBinOp.Eq, EqualityOperand(first, second), EqualityOperand(second, first), null);
                case "!=": return IlTyping.Bin(IlBinOp.Ne, EqualityOperand(first, second), EqualityOperand(second, first), null);
                case "<": return IlTyping.Bin(IlBinOp.Lt, first, second, null);
                case "<=": return IlTyping.Bin(IlBinOp.Le, first, second, null);
                case ">": return IlTyping.Bin(IlBinOp.Gt, first, second, null);
            }
            return IlTyping.Bin(IlBinOp.Ge, first, second, null);
        }
        if (e is BoundInvoke invoke)
        {
            var args = new List<IlExpr>();
            foreach (var a in invoke.Args) args.Add(Expr(a));
            return new IlDynCall(Expr(invoke.Callee), args, null, null);
        }
        if (e is BoundMethodGroup group) return MethodGroupAs(group.Method, group.Type, MethodGroup(group.Method, group.TypeArgs));
        if (e is BoundLambda function) return Lambda(function);
        if (e is BoundElement element) return Element(element.Recv.Type, Expr(element.Recv), Expr(element.Index));
        if (e is BoundBuiltinMember member) return BuiltinMember(member.Member, member.Recv.Type, Expr(member.Recv))!;
        if (e is BoundBuiltinCall builtin) return Builtin(builtin);
        if (e is BoundFormat format)
        {
            var value = Expr(format.E);
            var named = WrapEnumFormat(format.E.Type, value, format.Format);
            if (named != null) return named;
            var number = WrapNumberFormat(format.E.Type, value, format.Format);
            return number != null ? number : NoIl("format " + format.Format + " of " + format.E.Type.Name);
        }
        if (e is BoundPad pad) return new IlCall("String.Align", Two(Expr(pad.E), IlLiterals.Int(pad.Width)), IlType.String, null);
        if (e is BoundNew made)
        {
            var args = new List<IlExpr>();
            foreach (var a in made.Args) args.Add(Expr(a));
            if (IlTypes.IsUtf8Bytes(made.Type)) return NewUtf8Bytes(made.Type, args);
            // A Random is an object of the runtime (il-spec §13)
            if (made.Type.Kind == TypeKind.Random) return new IlNewObj("TinySystem.Random", args, "new", IlType.Random, null);
            if (made.Type.Kind == TypeKind.TypeParam)
            {
                var passed = TypeArgDefaultIl(made.Type);
                return passed != null ? new IlCall("__tcs_nt", One(passed), null, null) : NoIl("new of " + made.Type.Name);
            }
            // A generic type takes, after the arguments of the constructor, what it needs to know of each type argument
            if (IlTypes.PassesTypeArgDefaults(made.Type.Decl) && made.Type.Args != null)
            {
                foreach (var t in made.Type.Args) args.Add(TypeArgDefaultValue(t));
            }
            if (IlTypes.IsUserStruct(made.Type)) return NewStruct(made.Type, made.Ctor, args);
            return NewObject(made.Type, made.Ctor, args);
        }
        if (e is BoundWith copied)
        {
            var overrides = new List<IlOverride>();
            for (int i = 0; i < copied.Members.Count; i++) overrides.Add(new IlOverride(N(copied.Members[i]), Expr(copied.Values[i])));
            return new IlWith(Expr(copied.Src), overrides, null, null);
        }
        if (e is BoundTuple tuple)
        {
            var entries = new List<IlTableEntry>();
            for (int i = 0; i < tuple.Items.Count; i++) entries.Add(new IlTableEntry(null, Expr(tuple.Items[i]), "Item" + (i + 1)));
            return new IlTable(entries, null, null, false, null, null, null);
        }
        if (e is BoundNewCollection collection) return NewCollection(collection.Type);
        if (e is BoundNewArray array) return NewArray(array.Type.Elem, Expr(array.Length));
        if (e is BoundItems items)
        {
            // A HashSet takes each element as Add does: the IL has no table of a HashSet
            if (items.Type.Kind == TypeKind.HashSet)
            {
                var set = NewCollection(items.Type);
                var stats = new List<IlStat>();
                stats.Add(new IlLocal("__tcs_set", set, null, null));
                foreach (var item in items.Items) stats.Add(new IlCallStat(new IlCall("TcsHashSet.Add", Two(new IlVar("__tcs_set", set.Ty, null), Expr(item)), IlType.Void, null), null));
                stats.Add(new IlReturn(new IlVar("__tcs_set", set.Ty, null), null));
                return IlTyping.Iife(stats, null);
            }
            var entries = new List<IlTableEntry>();
            foreach (var item in items.Items) entries.Add(new IlTableEntry(null, Expr(item), null));
            return new IlTable(entries, IlTypes.Type(items.Type.Elem), null, items.Type.Kind == TypeKind.Array, null, null, null);
        }
        if (e is BoundEntries pairs)
        {
            var entries = new List<IlTableEntry>();
            for (int i = 0; i + 1 < pairs.Pairs.Count; i += 2) entries.Add(new IlTableEntry(Expr(pairs.Pairs[i]), Expr(pairs.Pairs[i + 1]), null));
            return new IlTable(entries, IlTypes.Type(pairs.Type.Arg(1)), IlTypes.Type(pairs.Type.Arg(0)), false, null, null, null);
        }
        if (e is BoundListCopy copy) return new IlCall("List.Copy", One(Expr(copy.Source)), null, null);
        // Negation in a checked context faults on int.MinValue (il-spec §5)
        if (e is BoundUnary negated && negated.Op == BoundUnaryOp.IntNegChecked) return new IlCall("__tcs_cneg", One(Expr(negated.E)), null, null);
        if (e is BoundUnary has && has.Op == BoundUnaryOp.HasValue) return IlTyping.NullableHasValue(Expr(has.E), null);
        // The bits of an enum flipped are a value of the enum: wrapped to the range of its underlying type (il-spec §2)
        if (e is BoundUnary flipped && flipped.Op == BoundUnaryOp.IntNot) return WrapToEnum(flipped.E.Type, IlTyping.Un(IlUnOp.BitNot, Expr(flipped.E), null));
        if (e is BoundUnary unary) return IlTyping.Un(unary.Op == BoundUnaryOp.BoolNot ? IlUnOp.Not : IlUnOp.Neg, Expr(unary.E), null);
        if (e is BoundConversion conv)
        {
            if (conv.Kind == BoundConversionKind.Reference || conv.Kind == BoundConversionKind.Box) return UpcastTo(conv.Type, Expr(conv.E));
            if (conv.Kind == BoundConversionKind.Cast) return ReferenceCast(Expr(conv.E), conv.E.Type, conv.Type);
            // A float as an int goes toward zero, and an int as a char is checked (il-spec §5, il-reference)
            if (conv.Kind == BoundConversionKind.FloatToInt) return new IlCall("__tcs_trunc", One(Expr(conv.E)), IlType.Int, null);
            if (conv.Kind == BoundConversionKind.IntToFloat && conv.E.Type.Kind == TypeKind.Nullable) return IlTyping.NumericConvert(Expr(conv.E), IlType.Float, false, null);
            if (conv.Kind == BoundConversionKind.IntToChar) return new IlCall("__tcs_char", One(Expr(conv.E)), null, null);
            if (conv.Kind == BoundConversionKind.ToNullable) return IlTyping.NullableWrap(Expr(conv.E), IlTypes.Type(conv.Type.Elem), null);
            if (conv.Kind == BoundConversionKind.FromNullable) return IlTyping.NullableValue(Expr(conv.E), null);
            if (conv.Kind == BoundConversionKind.As) return AsDesignated(Expr(conv.E), conv.Type);
            if (conv.Kind == BoundConversionKind.IntToText) return new IlCall("__tcs_str", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.FloatToText) return new IlCall("__tcs_fstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.BoolToText) return new IlCall("__tcs_bstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.CharToText) return new IlCall("__tcs_cstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.EnumToText) return FormatEnum(conv.E.Type, Expr(conv.E), "G")!;
            if (conv.Kind == BoundConversionKind.HeldToText) return StringifyByValue(conv.E.Type, Expr(conv.E));
            if (conv.Kind == BoundConversionKind.RuneToText) return RuneToString(Expr(conv.E));
            if (conv.Kind == BoundConversionKind.Same) return Expr(conv.E);
            if (conv.Kind == BoundConversionKind.Narrow)
            {
                var wrapped = WrapToEnum(conv.Type, Expr(conv.E));
                // The lifted operations are on `int?`: the value is a `T?` of the enum
                return conv.Type.Kind == TypeKind.Nullable ? IlTyped.With(wrapped, IlTypes.ValueType(conv.Type)) : wrapped;
            }
            if (conv.Kind == BoundConversionKind.Unbox) return IlTyping.NumericConvert(Expr(conv.E), IsFloating(conv.Type) ? IlType.Float : IlType.Int, true, null);
            if (conv.Kind == BoundConversionKind.LiftedIntToFloat) return IlTyping.LiftedUn(IlUnOp.ToFloat, Expr(conv.E), null);
            if (conv.Kind == BoundConversionKind.Integer) return AsInteger(Expr(conv.E), IlTypes.ValueType(conv.Type));
            return IlTyping.NumericConvert(Expr(conv.E), IlType.Float, false, null);
        }
        if (e is BoundLiftedUnary lone) return IlTyping.LiftedUn(lone.Op == BoundUnaryOp.BoolNot ? IlUnOp.Not : lone.Op == BoundUnaryOp.IntNot ? IlUnOp.BitNot : IlUnOp.Neg, Expr(lone.E), null);
        if (e is BoundLifted lifted)
        {
            // The comparison of a `T?` with none is the comparison with null: a null literal has no type of its own to lift
            bool none = lifted.L is BoundLiteral ll && ll.Value.Kind == ConstKind.Null || lifted.R is BoundLiteral rl && rl.Value.Kind == ConstKind.Null;
            if (none && (Lifted(lifted.Op) == IlLiftedOp.Eq || Lifted(lifted.Op) == IlLiftedOp.Ne)) return IlTyping.Bin(Lifted(lifted.Op) == IlLiftedOp.Eq ? IlBinOp.Eq : IlBinOp.Ne, Expr(lifted.L), Expr(lifted.R), null);
            return IlTyping.LiftedBin(Lifted(lifted.Op), Expr(lifted.L), Expr(lifted.R), null);
        }
        // Every node is one of the above: the cast faults on any other
        return Binary((BoundBinary)e);
    }

    private IlExpr Binary(BoundBinary bin)
    {
        var l = Expr(bin.L);
        var r = Expr(bin.R);
        // `l ?? r` on a `T?` reads r only when l has no value
        if (bin.Op == BoundBinaryOp.Coalesce && bin.L.Type.Kind == TypeKind.Nullable) return IlTyping.NullableGetOrDefault(l, r, null);
        switch (bin.Op)
        {
            // Integer division and remainder fault on a zero divisor and on int.MinValue / -1 (il-spec §5)
            case BoundBinaryOp.IntDiv: return new IlCall("__tcs_idiv", Two(l, r), ValueTypeOf(bin.Type), null);
            case BoundBinaryOp.IntRem: return new IlCall("__tcs_irem", Two(l, r), ValueTypeOf(bin.Type), null);
            // + - * in a checked context fault when the result is not an int (il-spec §5)
            case BoundBinaryOp.IntAddChecked: return new IlCall("__tcs_cadd", Two(l, r), null, null);
            case BoundBinaryOp.IntSubChecked: return new IlCall("__tcs_csub", Two(l, r), null, null);
            case BoundBinaryOp.IntMulChecked: return new IlCall("__tcs_cmul", Two(l, r), null, null);
            case BoundBinaryOp.FloatRem: return new IlCall("__tcs_fmod", Two(l, r), null, null);
            // The order of the numbers of a uint enum is the order without a sign (il-spec §2)
            case BoundBinaryOp.UIntLt: return UnsignedRelation(IlBinOp.Lt, l, r);
            case BoundBinaryOp.UIntLe: return UnsignedRelation(IlBinOp.Le, l, r);
            case BoundBinaryOp.UIntGt: return UnsignedRelation(IlBinOp.Gt, l, r);
            case BoundBinaryOp.UIntGe: return UnsignedRelation(IlBinOp.Ge, l, r);
            // The sum and the difference with an enum are wrapped to the range of the type of the result (il-spec §2)
            case BoundBinaryOp.IntAdd:
            case BoundBinaryOp.IntSub:
                if (bin.L.Type.Kind == TypeKind.Enum || bin.R.Type.Kind == TypeKind.Enum) return WrapToResult(bin.Type, IlTyping.Bin(bin.Op == BoundBinaryOp.IntAdd ? IlBinOp.AddNum : IlBinOp.Sub, l, r, null));
                break;
        }
        // The equality of a record struct is a function of the type (il-spec §10)
        if (bin.Op == BoundBinaryOp.ValueEq || bin.Op == BoundBinaryOp.ValueNe)
        {
            var same = new IlStaticCall(TypeName(bin.L.Type), "op_Equality", Two(l, r), IlType.Bool, null);
            if (bin.Op == BoundBinaryOp.ValueEq) return same;
            return IlTyping.Paren(IlTyping.Un(IlUnOp.Not, same, null), null);
        }
        if (bin.Op == BoundBinaryOp.StringConcat) return IlTyping.Bin(IlBinOp.Concat, Text(bin.L, l), Text(bin.R, r), null);
        var op = IlOp(bin.Op);
        if (op != IlBinOp.Eq && op != IlBinOp.Ne) return IlTyping.Bin(op, l, r, null);
        // The identity of two values that may hold a record: == on the IL compares the fields of a record
        bool literal = bin.L is BoundLiteral || bin.R is BoundLiteral;
        if ((bin.Op == BoundBinaryOp.RefEq || bin.Op == BoundBinaryOp.RefNe) && !literal && IsReferenceEquality(bin.L.Type, bin.R.Type))
        {
            var same = new IlCall("__tcs_refeq", Two(l, r), IlType.Bool, null);
            if (op == IlBinOp.Eq) return same;
            return IlTyping.Paren(IlTyping.Un(IlUnOp.Not, same, null), null);
        }
        return IlTyping.Bin(op, EqualityOperand(l, r), EqualityOperand(r, l), null);
    }

    private static bool IsFloating(TypeSym t)
    {
        return t.Kind == TypeKind.Float || t.Kind == TypeKind.Double;
    }

    // A call of a method of a built-in type is a call of the runtime (il-reference), or for a Random a call on the object
    private IlExpr Builtin(BoundBuiltinCall call)
    {
        var m = call.Method;
        var args = new List<IlExpr>();
        foreach (var a in call.Args) args.Add(Expr(a));
        var recv = call.Recv != null ? Expr(call.Recv) : null;
        if (call.Facade != null)
        {
            string name = call.Facade.Name + "." + m.Name;
            if (name == "TinySystem.List.Sort") return SortCall(name, call.Args[0].Type, args);
            if (name == "TinySystem.String.Join") return Join(call.Args.Count == 2 ? call.Args[1].Type : null, args);
            return new IlCall(name, args, null, null);
        }
        switch (m.Builtin)
        {
            case "Random.Shared": return new IlCall("TinySystem.Random.Shared", new List<IlExpr>(), IlType.Random, null);
            case "Math.CompareTo": return new IlCall("Math.CompareTo", Two(recv!, args[0]), IlType.Int, null);
            case "Nullable.GetValueOrDefault": return IlTyping.NullableGetOrDefault(recv!, DefaultIl(call.Recv!.Type.Elem), null);
            // The argument is evaluated already (the order pass leaves here only one that does nothing), so reading it only when there is no value is the same
            case "Nullable.GetValueOrDefaultValue": return IlTyping.NullableGetOrDefault(recv!, args[0], null);
            // Next() is Next(0, int.MaxValue) and Next(max) is Next(0, max): the IL has the one form Next(min, max)
            case "Random.Next":
                if (args.Count == 0) return new IlInvoke(recv!, "Next", Two(IlLiterals.Int(0), IlLiterals.Int(2147483647)), null, null);
                if (args.Count == 1) return new IlInvoke(recv!, "Next", Two(IlLiterals.Int(0), args[0]), null, null);
                return new IlInvoke(recv!, "Next", args, null, null);
            case "Random.NextFloat": return new IlInvoke(recv!, "NextFloat", args, null, null);
            case "Random.Range": return new IlInvoke(recv!, m.Name, args, null, null);
        }
        var joined = IlBuiltins.IsJoin(m) && call.Args.Count == 2 ? call.Args[1].Type : null;
        return BuiltinCall(m, call.Recv != null ? call.Recv.Type : null, recv, args, joined);
    }

    // The same integer as a value of another integer type: the type goes on the IL node, which runs as it did.
    // A conditional gives the value of one of its arms, and an arm is a value of the type of the conditional: the type goes on the arms too
    private static IlExpr AsInteger(IlExpr e, IlType type)
    {
        if (e is IlTernary choice) return new IlTernary(choice.Cond, AsInteger(choice.T, type), AsInteger(choice.F, type), type, choice.Origin);
        if (e is IlParen paren) return new IlParen(AsInteger(paren.E, type), type, paren.Origin);
        return IlTyped.With(e, type);
    }

    // The lifted operator of the IL for the operator of T
    private static IlLiftedOp Lifted(BoundBinaryOp op)
    {
        switch (op)
        {
            case BoundBinaryOp.IntAdd:
            case BoundBinaryOp.FloatAdd:
                return IlLiftedOp.Add;
            case BoundBinaryOp.IntSub:
            case BoundBinaryOp.FloatSub:
                return IlLiftedOp.Sub;
            case BoundBinaryOp.IntMul:
            case BoundBinaryOp.FloatMul:
                return IlLiftedOp.Mul;
            case BoundBinaryOp.IntDiv: return IlLiftedOp.DivInt;
            case BoundBinaryOp.FloatDiv: return IlLiftedOp.DivFloat;
            case BoundBinaryOp.IntRem: return IlLiftedOp.RemInt;
            case BoundBinaryOp.FloatRem: return IlLiftedOp.RemFloat;
            case BoundBinaryOp.TriAnd: return IlLiftedOp.And;
            case BoundBinaryOp.TriOr: return IlLiftedOp.Or;
            case BoundBinaryOp.IntAnd: return IlLiftedOp.BitAnd;
            case BoundBinaryOp.IntOr: return IlLiftedOp.BitOr;
            case BoundBinaryOp.IntXor: return IlLiftedOp.BitXor;
            case BoundBinaryOp.IntShl: return IlLiftedOp.Shl;
            case BoundBinaryOp.IntShr: return IlLiftedOp.Shr;
            case BoundBinaryOp.IntNe:
            case BoundBinaryOp.FloatNe:
            case BoundBinaryOp.BoolNe:
            case BoundBinaryOp.EnumNe:
                return IlLiftedOp.Ne;
            case BoundBinaryOp.IntLt:
            case BoundBinaryOp.FloatLt:
                return IlLiftedOp.Lt;
            case BoundBinaryOp.IntLe:
            case BoundBinaryOp.FloatLe:
                return IlLiftedOp.Le;
            case BoundBinaryOp.IntGt:
            case BoundBinaryOp.FloatGt:
                return IlLiftedOp.Gt;
            case BoundBinaryOp.IntGe:
            case BoundBinaryOp.FloatGe:
                return IlLiftedOp.Ge;
        }
        return IlLiftedOp.Eq;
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
        if (operand is BoundFormat || operand is BoundPad) return il;
        // `text ?? ""` is never null
        if (operand is BoundBinary either && either.Op == BoundBinaryOp.Coalesce && either.R is BoundLiteral right && right.Value.Kind == ConstKind.String) return il;
        if (operand is BoundSequence seq) return Text(seq.Value, il);
        return IlTyping.Paren(IlTyping.Bin(IlBinOp.Coalesce, il, IlLiterals.Str(""), null), null);
    }

    // The conversions that give the text of a value: a string that is never null
    private static bool IsText(BoundConversionKind kind)
    {
        return kind == BoundConversionKind.IntToText || kind == BoundConversionKind.FloatToText || kind == BoundConversionKind.BoolToText || kind == BoundConversionKind.CharToText || kind == BoundConversionKind.EnumToText
            || kind == BoundConversionKind.HeldToText || kind == BoundConversionKind.RuneToText;
    }

    private IlExpr NoIl(string what)
    {
        Unmapped.Add(what);
        return IlLiterals.Null();
    }

    // ---- The IL of an operation, from the IL of its operands and their checked types ----

    // The IL built for an expression of the checked type `type`, with that type on it when it has none yet
    private static IlExpr TypedAs(IlExpr built, TypeSym? type)
    {
        if (!HasValueType(type)) return built;
        if (built.Ty != null)
        {
            // The integer types run as one integer, so the builder makes an int for any of them (a char literal, an enum member, arithmetic on bytes).
            // The expression still has its checked type: a place of that type takes it as it is
            if (!built.Ty.IsInteger || type!.ContainsTypeParam()) return built;
            var checkedType = IlTypes.ValueType(type!);
            return checkedType.IsInteger && checkedType.Text != built.Ty.Text ? IlTyped.With(built, checkedType) : built;
        }
        // null has no type of its own: the place it goes to gives it one
        if (built is IlLit lit && lit.Kind == IlLitKind.Null) return built;
        return IlTyped.With(built, IlTypes.ValueType(type!));
    }

    // The type of a value of this type, for an expression made here. Null when a value of this type has no IL type.
    // A type taken from a symbol can still name a type parameter where the use site has its argument, so such a type is not used
    private static IlType? ValueTypeOf(TypeSym? t)
    {
        if (!HasValueType(t) || t!.ContainsTypeParam()) return null;
        return IlTypes.ValueType(t);
    }

    // Whether an expression of this type is a value (a type name, a method group, a lambda before its target is known, and null are not)
    private static bool HasValueType(TypeSym? t)
    {
        if (t == null) return false;
        switch (t.Kind)
        {
            case TypeKind.Error:
            case TypeKind.Null:
            case TypeKind.Lambda:
            case TypeKind.MethodGroup:
            case TypeKind.StaticRef:
                return false;
        }
        return true;
    }

    // The text of a number (or a `T?` of one) in a standard format (il-spec §13). Null when the format is not one of the type
    private static IlExpr? WrapNumberFormat(TypeSym? type, IlExpr value, string format)
    {
        var spec = IlBuiltins.NumberFormatSpec(type, format);
        if (spec == null) return null;
        return new IlCall(IlTypes.IsFloating(type) ? "String.FormatFloat" : "String.FormatInt", Two(value, IlLiterals.Str(spec)), IlType.String, null);
    }

    // A static field of a type the program declares. A static field of a --ref type is a value of the host
    private static IlExpr StaticField(Symbol field)
    {
        var owner = field.Owner!;
        if (owner.IsRef) return new IlHostValue(TypeRef(owner) + "." + N(field), ValueTypeOf(field.Type), null);
        return new IlStaticField(TypeRef(owner), N(field), ValueTypeOf(field.Type), null);
    }

    // A call of a function of a type the program declares. A function of a --ref type is a function of the host
    private static IlExpr StaticCall(TypeDeclSym owner, string method, List<IlExpr> args, IlType? ty, IlPos? origin)
    {
        if (owner.IsRef) return new IlHostCall(TypeRef(owner) + "." + method, args, ty, origin);
        return new IlStaticCall(TypeRef(owner), method, args, ty, origin);
    }

    // The IL of a call of a built-in method: one call of its runtime function (IlBuiltins.Callee) with the receiver (null for a static method) and then the arguments.
    // joined is the type of the values of a string.Join that takes them as one List or array
    private IlExpr BuiltinCall(Symbol m, TypeSym? recvType, IlExpr? recv, List<IlExpr> args, TypeSym? joined)
    {
        if (IlBuiltins.OutCallee(m) != "") return OutBuiltinCall(m, recvType, recv, args);
        if (IlBuiltins.IsJoin(m)) return Join(joined, args);
        var all = recv != null ? Prepend(recv, args) : args;
        if (m.Builtin == "List.Sort") return SortCall("List.Sort", recvType, all);
        return new IlCall(IlBuiltins.Callee(m), all, null, null);
    }

    // The order of List.Sort without a comparison (and TinySystem.List.Sort) is .NET's default comparer. A uint enum is in unsigned order, so
    // it becomes a List.Sort that passes a closure with that comparison
    private static IlExpr SortCall(string callee, TypeSym? listType, List<IlExpr> args)
    {
        var elem = IlTypes.ElementOf(listType);
        if (args.Count != 1 || elem == null || elem.Kind != TypeKind.Enum || !IlTypes.IsUIntEnum(elem)) return new IlCall(callee, args, null, null);
        var parameters = new List<string>();
        parameters.Add("__tcs_a");
        parameters.Add("__tcs_b");
        var compare = new IlCall("Math.CompareTo", Two(FlipSignBit(new IlVar("__tcs_a", IlTypes.Type(elem), null)), FlipSignBit(new IlVar("__tcs_b", IlTypes.Type(elem), null))), IlType.Int, null);
        var elemType = IlTypes.Type(elem);
        var comparison = new IlType(IlTypeKind.Func, "System.Func<" + elemType.Text + ", " + elemType.Text + ", int>");
        comparison.Args.Add(elemType);
        comparison.Args.Add(elemType);
        comparison.Ret = IlType.Int;
        return new IlCall("List.Sort", Two(args[0], IlCaptures.Closure(parameters, null, compare, comparison, null)), null, null);
    }

    // The IL of a call of a method IlBuiltins.OutCallee names, the one value of an IlMultiAssign whose targets are [found, value]:
    // the receiver (null for a static method), the arguments without the out one, and the value the function gives when there is none (the default value of its type)
    private IlExpr OutBuiltinCall(Symbol m, TypeSym? recvType, IlExpr? recv, List<IlExpr> args)
    {
        var all = new List<IlExpr>();
        if (recv != null) all.Add(recv);
        foreach (var a in args) all.Add(a);
        TypeSym? given = m.Builtin == "Float.TryParse" ? TypeSym.FloatType : TypeSym.IntType;
        if (m.Builtin == "Dict.TryGetValue") given = recvType != null && recvType.Kind == TypeKind.Dict ? recvType.Arg(1) : null;
        all.Add(DefaultIl(given));
        return new IlCall(IlBuiltins.OutCallee(m), all, IlType.Bool, null);
    }

    private static List<IlExpr> Prepend(IlExpr first, List<IlExpr> rest)
    {
        var r = new List<IlExpr>();
        r.Add(first);
        foreach (var x in rest) r.Add(x);
        return r;
    }


    // `new Utf8Bytes(s)`: the bytes of a string, or with no argument the empty value
    private static IlExpr NewUtf8Bytes(TypeSym t, List<IlExpr> args)
    {
        return new IlCall(args.Count == 0 ? "TinySystem.Utf8.Default" : "TinySystem.Utf8.New", args, IlTypes.Type(t), null);
    }

    // The IL of a new value of the struct t made by a constructor with these arguments: the constructor is a function of the type that gives the value
    private static IlExpr NewStruct(TypeSym t, Symbol? ctor, List<IlExpr> args)
    {
        var ctorName = ctor != null && ctor.Kind == SymKind.Ctor && ctor.Decl != null && ctor.Decl.Kind == NodeKind.Ctor ? IlNames.CtorName(ctor) : "ctor";
        return new IlStaticCall(TypeName(t), ctorName, args, IlTypes.Type(t), null);
    }

    // The IL of a new object of the type t the program declares, made by ctor (null when the type declares no constructor) with these arguments
    private static IlExpr NewObject(TypeSym t, Symbol? ctor, List<IlExpr> args)
    {
        var ctorName = ctor != null && ctor.Kind == SymKind.Ctor && ctor.Decl != null && ctor.Decl.Kind == NodeKind.Ctor ? IlNames.CtorName(ctor) : "ctor";
        return new IlNewObj(TypeName(t), args, ctorName == "ctor" ? "new" : ctorName, IlTypes.Type(t), null);
    }

    // The IL of a new empty List, Dictionary, HashSet or Queue of the type t
    private static IlExpr NewCollection(TypeSym t)
    {
        if (IlTypes.IsQueue(t)) return new IlNewQueue(IlTypes.Type(t), IlTypes.Type(t), null);
        if (IlTypes.IsHashSet(t)) return new IlNewHashSet(IlTypes.Type(t), IlTypes.Type(t), null);
        if (IlTypes.IsDict(t)) return new IlTable(new List<IlTableEntry>(), IlTypes.Type(t.Arg(1)), IlTypes.Type(t.Arg(0)), false, null, null, null);
        return new IlTable(new List<IlTableEntry>(), IlTypes.Type(t.Elem), null, false, null, null, null);
    }

    // The IL of `new T[len]` (elem is T), from the IL of the length
    private IlExpr NewArray(TypeSym elem, IlExpr len)
    {
        // Elements of a type-argument type get the received default value (a zero value per element for a struct descriptor)
        IlExpr? d = elem.Kind == TypeKind.TypeParam ? TypeArgDefaultValue(elem) : DefaultIl(elem);
        return new IlNewArray(IlTypes.Type(elem), len, d, null, null);
    }

    // The IL of a cast of value (of the checked type srcType) to target, for what is left when the numeric and the enum casts are done: a cast between references, and of a value to object
    private static IlExpr ReferenceCast(IlExpr value, TypeSym srcType, TypeSym target)
    {
        // A downcast to a user class is an IlCast (a runtime check point for the C backend; upcasts and same-type casts pass through)
        // The source type is a named type (object, interface, class, etc.; excluding type arguments and arrays; Roslyn's INamedTypeSymbol)
        bool namedSource = srcType.Kind != TypeKind.TypeParam && srcType.Kind != TypeKind.Array && srcType.Kind != TypeKind.Null;
        if (target.Kind == TypeKind.Class && target.Decl != null && namedSource && !TypeSym.Same(target, srcType) && !(srcType.Decl != null && IsDerivedFrom(srcType.Decl, target.Decl)))
            return new IlCast(value, IlTypes.EntryName(target.Decl), null, null);
        if (!IsReferenceType(target) && target.Kind != TypeKind.Bool && target.Kind != TypeKind.Nullable) return value;
        // (object)x of a value is the same box as the implicit conversion: nothing to check at run time
        if (target.Kind == TypeKind.Object && value.Ty != null && srcType.IsValueType && srcType.Kind != TypeKind.Nullable && srcType.Kind != TypeKind.TypeParam)
            return new IlUpcast(value, IlTypes.Type(target.WithoutAnnotation()), null);
        var castType = IlTypes.Type(target);
        // A cast of a value to its own type is the value. Between two integer types it is the same integer with the type of the cast
        if (value.Ty != null && IlTypeCheck.IsValue(value.Ty)) return IlTypeCheck.Same(value.Ty, castType) ? value : IlTyped.With(value, castType);
        return IlTyping.RefCast(value, castType, null);
    }

    private static bool IsDerivedFrom(TypeDeclSym source, TypeDeclSym target)
    {
        TypeDeclSym? cur = source;
        while (cur != null)
        {
            if (cur == target) return true;
            cur = cur.BaseClass;
        }
        return false;
    }

    // The IL of `recv[index]`, from the IL of the receiver (of type rt) and of the index
    private static IlExpr Element(TypeSym? rt, IlExpr recv, IlExpr index)
    {
        if (IlTypes.IsUtf8Bytes(rt)) return new IlCall("TinySystem.Utf8.At", Two(recv, index), null, null);
        bool plusOne = IlTypes.IsList(rt) || IlTypes.IsArray(rt);
        return IlTyping.Index(recv, index, plusOne, IlTypes.HasNilableElements(rt), null);
    }


    // The IL of a value converted to the wider type `type` (an IlUpcast when the type of the IL is another one)
    private static IlExpr UpcastTo(TypeSym? type, IlExpr built)
    {
        if (built.Ty == null || !HasValueType(type) || type!.ContainsTypeParam()) return built;
        if (built is IlClosure || built is IlMethodGroup) return built;
        var target = WithoutAnnotation(IlTypes.ValueType(type));
        if (target.Kind != IlTypeKind.Object && target.Kind != IlTypeKind.Interface && target.Kind != IlTypeKind.HostInterface && target.Kind != IlTypeKind.Class) return built;
        var source = WithoutAnnotation(built.Ty);
        if (source.Kind == target.Kind && source.Text == target.Text) return built;
        return new IlUpcast(built, target, null);
    }

    // An operand of `==` / `!=` on two references of different types (an interface and a class, object and a string): the references are compared as objects
    private static IlExpr EqualityOperand(IlExpr operand, IlExpr other)
    {
        if (operand.Ty == null || other.Ty == null) return operand;
        var mine = WithoutAnnotation(operand.Ty);
        var theirs = WithoutAnnotation(other.Ty);
        if (!IsReferenceIl(mine) || !IsReferenceIl(theirs) || mine.Kind == theirs.Kind && mine.Text == theirs.Text) return operand;
        if (mine.Kind == IlTypeKind.Object) return operand;
        return new IlUpcast(operand, new IlType(IlTypeKind.Object, "object"), null);
    }

    private static bool IsReferenceIl(IlType t)
    {
        return t.Kind == IlTypeKind.Object || t.Kind == IlTypeKind.Interface || t.Kind == IlTypeKind.HostInterface || t.Kind == IlTypeKind.Class || t.Kind == IlTypeKind.String;
    }

    // The value before its conversion to a wider type: text is made from the value of the natural type (the type before the conversion)
    private static IlExpr Natural(IlExpr value)
    {
        if (value is IlUpcast up) return Natural(up.E);
        // A struct argument is copied where it is passed: the copy is of the struct, not of the converted value
        if (value is IlStructCopy copy && copy.E is IlUpcast inner) return new IlStructCopy(Natural(inner.E), copy.Nullable, Natural(inner.E).Ty, copy.Origin);
        return value;
    }

    // `T?` of a reference type is the same type as `T`
    private static IlType WithoutAnnotation(IlType t)
    {
        return t.Kind == IlTypeKind.Nullable && !t.IsNullableValue ? t.Elem : t;
    }

    // Wraps the value of an enum (and T? of an enum) into the range of its underlying type (same as C#'s unchecked conversion; only 8 / 16 bit underlying types change). A non-enum type is unchanged
    private static IlExpr WrapToEnum(TypeSym? type, IlExpr value)
    {
        var b = IlTypes.EnumUnderlying(type);
        if (b == null) return value;
        return WrapToInteger(b, value, IlTypes.IsNullableValueType(type));
    }

    // Wraps into the range of the integer type b. Unsigned keeps the low bits (`v & mask`), and signed sign-extends (`(v << s) >> s`).
    // lifted is a T? value (no value stays no value). An int literal is folded
    private static IlExpr WrapToInteger(TypeSym b, IlExpr value, bool lifted)
    {
        int bits = IlTypes.IntegerBits(b);
        if (bits == 32) return value;
        var lit = IntLiteral(value);
        if (!lifted && lit != null) return IlLiterals.Int(IlTypes.WrapInteger(b, lit.I));
        if (IlTypes.IsUnsignedInteger(b)) return IntOp(IlBinOp.BitAnd, value, (1 << bits) - 1, lifted);
        int shift = 32 - bits;
        return IntOp(IlBinOp.Shr, IntOp(IlBinOp.Shl, value, shift, lifted), shift, lifted);
    }

    // `value op k` (k is an int constant; op is BitAnd / Shl / Shr)
    private static IlExpr IntOp(IlBinOp op, IlExpr value, int k, bool lifted)
    {
        if (!lifted) return IlTyping.Paren(IlTyping.Bin(op, value, IlLiterals.Int(k), null), null);
        var lop = op == IlBinOp.BitAnd ? IlLiftedOp.BitAnd : op == IlBinOp.Shl ? IlLiftedOp.Shl : IlLiftedOp.Shr;
        return IlTyping.Paren(IlTyping.LiftedBin(lop, value, IlTyping.NullableWrap(IlLiterals.Int(k), IlType.Int, null), null), null);
    }

    // Ordering comparison of a uint enum: flipping the sign bit of both sides and comparing as signed gives the unsigned order
    private static IlExpr UnsignedRelation(IlBinOp op, IlExpr left, IlExpr right)
    {
        return IlTyping.Bin(op, FlipSignBit(left), FlipSignBit(right), null);
    }

    private static IlExpr FlipSignBit(IlExpr value)
    {
        var lit = IntLiteral(value);
        if (lit != null) return IlLiterals.Int(lit.I ^ int.MinValue);
        return IlTyping.Paren(IlTyping.Bin(IlBinOp.BitXor, value, IlLiterals.Int(int.MinValue), null), null);
    }

    // An int literal inside parentheses (a foldable value). null when it is not a literal
    private static IlLit? IntLiteral(IlExpr value)
    {
        var inner = value;
        while (inner is IlParen p) inner = p.E;
        return inner is IlLit lit && lit.Kind == IlLitKind.Int ? lit : null;
    }

    // Whether it is a reference type (Roslyn's IsReferenceType; type arguments are not treated as reference types regardless of constraints)
    private static bool IsReferenceType(TypeSym? t)
    {
        if (t == null || t.IsValueType) return false;
        switch (t.Kind)
        {
            case TypeKind.TypeParam:
            case TypeKind.Null:
            case TypeKind.Error:
            case TypeKind.Void:
            case TypeKind.MethodGroup:
            case TypeKind.StaticRef:
                return false;
        }
        return true;
    }

    // The get accessor of a property of an object, or of a struct (structOwner: a function of the type that takes the struct)
    private static IlExpr PropGet(IlExpr recv, string name, string? structOwner)
    {
        if (structOwner != null) return new IlStaticCall(structOwner, "get_" + name, One(recv), null, null);
        return new IlInvoke(recv, "get_" + name, new List<IlExpr>(), null, null);
    }

    // The set accessor. staticOwner is the type of a static property (it has no receiver, and takes staticArgs after the value)
    private static IlExpr PropSet(IlExpr? recv, string name, string? staticOwner, IlExpr value, string? structOwner, List<IlExpr> staticArgs)
    {
        if (staticOwner != null) return new IlStaticCall(staticOwner, "set_" + name, Prepend(value, staticArgs), IlType.Void, null);
        if (structOwner != null) return new IlStaticCall(structOwner, "set_" + name, Two(recv!, value), IlType.Void, null);
        return new IlInvoke(recv!, "set_" + name, One(value), IlType.Void, null);
    }

    // The elements a HashSet has now, as a new List
    private static IlExpr HashSetElements(IlExpr set)
    {
        return new IlCall("TcsHashSet.ToList", One(set), set.Ty != null && set.Ty.Kind == IlTypeKind.HashSet ? IlType.Of1(IlTypeKind.List, "System.Collections.Generic.List<" + set.Ty.Args[0].Text + ">", set.Ty.Args[0]) : null, null);
    }

    // The type of a primitive type test (null for other types)
    private static IlIsPrimType? PrimTypeTest(IlExpr expr, TypeSym? patternType)
    {
        if (patternType == null) return null;
        var t = IlTypes.UnwrapNullable(patternType);
        if (t.Kind == TypeKind.String) return new IlIsPrimType(expr, IlPrimType.String, IlType.Bool, null);
        if (t.Kind == TypeKind.Bool) return new IlIsPrimType(expr, IlPrimType.Bool, IlType.Bool, null);
        if (t.Kind == TypeKind.Enum || IlTypes.IsIntegral(t) || IlTypes.IsFloating(t)) return new IlIsPrimType(expr, IlPrimType.Number, IlType.Bool, null);
        return null;
    }

    private static bool IsStructuralType(TypeSym? t)
    {
        return IlTypes.IsArray(t) || IlTypes.IsList(t) || IlTypes.IsQueue(t) || IlTypes.IsHashSet(t) || IlTypes.IsDict(t);
    }

    // The test that expr, of the checked type inputType, is a value of patternType. Null for a pair of types with no test
    private static IlExpr? TypeCheck(IlExpr expr, TypeSym? inputType, TypeSym? patternType)
    {
        // Matching a value-type input (T / T?) against the same value type T only checks whether it has a value (also for numbers, bool, and enum).
        // A T input always matches and the input is not read.
        // `is T?` tests the same thing as `is T`, so a null T? input does not match its own type
        if (patternType != null && patternType.IsValueType && inputType != null)
        {
            var valueType = IlTypes.UnwrapNullable(patternType);
            if (TypeSym.Same(inputType, valueType)) return IlLiterals.Bool(true);
            if (IlTypes.IsNullableValueType(inputType) && TypeSym.Same(inputType.Elem, valueType)) return IlTyping.NullableHasValue(expr, null);
        }
        var primTest = PrimTypeTest(expr, patternType);
        if (primTest != null) return primTest;
        if (IsStructuralType(patternType))
        {
            if (inputType != null && TypeSym.Same(inputType, patternType!)) return IlTyping.Bin(IlBinOp.Ne, expr, IlLiterals.Null(), null);
            return null;
        }
        // A class or an interface, of the program or of the host (tcs check and C stop a test of a --ref type with TCS1001, and the tcs VM decides by the type table; object-model §10.6)
        if (patternType == null) return null;
        var target = WithoutAnnotation(IlTypes.Type(patternType));
        if (target.Kind != IlTypeKind.Class && target.Kind != IlTypeKind.Interface && target.Kind != IlTypeKind.HostInterface) return null;
        return IlTyping.IsType(expr, target, null);
    }

    // The input as the value a pattern variable of this type takes: the variable is bound first and the pattern is matched on it,
    // so an input of another class or interface type goes through IlAs (null when it is not of the variable's type)
    private static IlExpr AsDesignated(IlExpr input, TypeSym? variableType)
    {
        var to = ValueTypeOf(variableType);
        if (to == null || input.Ty == null) return input;
        to = WithoutAnnotation(to);
        var from = WithoutAnnotation(input.Ty);
        if (to.Kind != IlTypeKind.Class && to.Kind != IlTypeKind.Interface && to.Kind != IlTypeKind.HostInterface && to.Kind != IlTypeKind.String) return input;
        if (from.Kind == to.Kind && from.Text == to.Text) return input;
        return new IlAs(input, to, null);
    }

    // The IL of the value of a built-in instance member (Count, Length, HasValue, etc.), from the IL of its receiver (of type recvType).
    // Null when the member has no IL
    private static IlExpr? BuiltinMember(Symbol sym, TypeSym? recvType, IlExpr obj)
    {
        switch (sym.Builtin)
        {
            case "Nullable.HasValue": return IlTyping.NullableHasValue(obj, null);
            case "Nullable.Value": return IlTyping.NullableValue(obj, null);
            case "Queue.Count": return new IlCall("TcsQueue.Count", One(obj), null, null);
            case "HashSet.Count": return new IlCall("TcsHashSet.Count", One(obj), null, null);
            case "Dict.Count": return new IlCall("Dict.Count", One(obj), null, null);
            case "List.Count": return new IlLen(obj, null, null);
            case "Dict.Keys": return new IlCall("Dict.Keys", One(obj), null, null);
            case "Dict.Values": return new IlCall("Dict.Values", One(obj), null, null);
            case "Array.Length": return new IlLen(obj, null, null);
            case "Rune.Value": return obj;
            case "Utf8.Length": return new IlField(obj, "Length", IlType.Int, null);
            case "KVP.Key": return new IlField(obj, "Key", null, null);
            case "KVP.Value": return new IlField(obj, "Value", null, null);
        }
        if (IlTypes.IsDictCollection(recvType) && sym.Name == "Count") return new IlLen(obj, null, null);
        return null;
    }

    // The IL member name of symbol. Members of --ref types use the host name (IlName); methods of user types use the overload name
    private static string N(Symbol sym)
    {
        if (sym.Owner != null && sym.Owner.IsRef) return sym.IlName;
        if (sym.Kind == SymKind.Method) return IlNames.MethodName(sym);
        return sym.Name;
    }

    // The IL name of the function a call of a static method names: an operator the program declares has the name of the operator (IlNames.OperatorName)
    private static string CallName(Symbol method)
    {
        if (method.Decl != null && method.Decl.Kind == NodeKind.OperatorDecl)
        {
            var name = IlNames.OperatorName(method.Decl);
            if (name != null) return name;
        }
        return N(method);
    }

    // The type name of a static reference (the host path for --ref types)
    private static string TypeRef(TypeDeclSym t)
    {
        return t.IlName;
    }

    private static string TypeName(TypeSym t)
    {
        if (t.Kind == TypeKind.Tuple) return "System_ValueTuple" + t.Args!.Count;
        if (t.Decl != null) return t.Decl.IlName;
        return t.Name;
    }


    // Struct parameters are passed by value. The runtime (LINQ / Sort, etc.) passes elements without copying, so the receiving side copies (il-spec §10)
    private IlExpr MethodGroup(Symbol method, List<TypeSym>? typeArgs)
    {
        var typeArgDefaults = new List<IlExpr>();
        if ((method.IsStatic) && IlTypes.PassesTypeArgDefaults(method.Owner))
        {
            foreach (var a in method.Owner!.SelfType().Args!) typeArgDefaults.Add(TypeArgDefaultValue(a));
        }
        if (method.TypeParams != null && typeArgs != null)
        {
            foreach (var a in typeArgs) typeArgDefaults.Add(TypeArgDefaultValue(a));
        }
        if (typeArgDefaults.Count == 0) return new IlMethodGroup(TypeRef(method.Owner!), N(method), null, null);
        var parameters = new List<string>();
        var args = new List<IlExpr>();
        int n = method.ParamCount;
        for (int i = 0; i < n; i++)
        {
            var pn = "__tcs_a" + i;
            parameters.Add(pn);
            var param = method.Params![i];
            args.Add(!param.IsOut && IlTypes.IsMutableStruct(param.Type) ? CopyIfMutableStruct(param.Type, new IlVar(pn, ValueTypeOf(param.Type), null)) : new IlVar(pn, ValueTypeOf(param.Type), null));
        }
        foreach (var t in typeArgDefaults) args.Add(t);
        IlExpr groupCall = StaticCall(method.Owner!, N(method), args, ValueTypeOf(method.Type), null);
        return IlCaptures.Closure(parameters, null, groupCall, null, null);
    }

    // A method group at a delegate type that returns a wider type than the method is a closure that calls the method:
    // the closure has the signature of the delegate, and the conversion of the result is a node in its body.
    // group is the IL of the method group of method, and target the type of function value it is taken as
    private static IlExpr MethodGroupAs(Symbol? method, TypeSym? target, IlExpr group)
    {
        if (!(group is IlMethodGroup) || method == null || target == null || target.Kind != TypeKind.Delegate) return group;
        if (target.Ret == null || method.Type == null || target.Ret.Kind == TypeKind.Void || TypeSym.Same(target.Ret, method.Type)) return group;
        var parameters = new List<string>();
        var args = new List<IlExpr>();
        for (int i = 0; i < method.ParamCount; i++)
        {
            var pn = "__tcs_a" + i;
            parameters.Add(pn);
            var param = method.Params![i];
            IlExpr arg = new IlVar(pn, ValueTypeOf(param.Type), null);
            args.Add(!param.IsOut && IlTypes.IsMutableStruct(param.Type) ? CopyIfMutableStruct(param.Type, arg) : arg);
        }
        IlExpr call = StaticCall(method.Owner!, N(method), args, ValueTypeOf(method.Type), null);
        return IlCaptures.Closure(parameters, null, new IlUpcast(call, WithoutAnnotation(IlTypes.ValueType(target.Ret)), null), null, null);
    }


    // Combinations where == is a reference comparison and yet the runtime value may be a record (if one side has a record static type, it is record equality).
    // Comparison with a null literal is excluded because value equality and reference comparison give the same result
    private static bool IsReferenceEquality(TypeSym lt, TypeSym rt)
    {
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null) return false;
        if (IsRecordClass(lt) || IsRecordClass(rt)) return false;
        return MayHoldRecord(lt) && MayHoldRecord(rt);
    }

    private static bool IsRecordClass(TypeSym t) => t.Kind == TypeKind.Class && t.Decl != null && t.Decl.IsRecord;

    private static bool MayHoldRecord(TypeSym t) =>
        t.Kind == TypeKind.Object || t.Kind == TypeKind.Interface || t.Kind == TypeKind.TypeParam;

    private static IlExpr WrapToResult(TypeSym resultType, IlExpr value)
    {
        if (resultType.Kind == TypeKind.Enum) return WrapToEnum(resultType, value);
        return resultType.IsIntegral ? WrapToInteger(resultType, value, false) : value;
    }


    // A Rune value is the codepoint integer itself
    private static IlExpr RuneToString(IlExpr rune)
    {
        return new IlCall("Char.ConvertFromUtf32", One(rune), IlType.String, null);
    }

    private IlExpr StringifyByValue(TypeSym t, IlExpr value)
    {
        value = Natural(value);
        if (t.Kind == TypeKind.TypeParam)
        {
            var passed = TypeArgDefaultIl(t);
            if (passed != null) return new IlCall("__tcs_tstr", Two(passed, value), null, null);
        }
        return new IlCall("__tcs_nstr", One(value), IlType.String, null);
    }

    // Enum formats (`e.ToString("G")` and `{e:G}` in interpolation). G is the name, F is a combination of names, D is the number.
    // null for other formats and for non-enum types
    private static IlExpr? WrapEnumFormat(TypeSym t, IlExpr value, string format)
    {
        if (format == "G" || format == "g") return FormatEnum(t, value, "G");
        if (format == "F" || format == "f") return FormatEnum(t, value, "F");
        if (format == "D" || format == "d") return FormatEnum(t, value, "D");
        return null;
    }

    private static IlExpr? FormatEnum(TypeSym t, IlExpr value, string format)
    {
        var type = IlNames.EnumTypeRef(IlTypes.UnwrapNullable(t));
        if (type == null) return null;
        var args = new List<IlExpr>();
        args.Add(value);
        args.Add(IlLiterals.Str(type));
        args.Add(IlLiterals.Str(format));
        return new IlCall("String.FormatEnum", args, IlType.String, null);
    }

    // The IL of string.Join from the IL of its arguments. values is the type of the second of two arguments (the List or array that is joined)
    private static IlExpr Join(TypeSym? values, List<IlExpr> args)
    {
        if (args.Count != 2 || values == null) return new IlCall("String.JoinArgs", args, null, null);
        var elem = IlBuiltins.JoinElement(values);
        var enumType = elem != null ? IlNames.EnumTypeRef(elem) : null;
        if (enumType != null) return new IlCall("String.JoinEnum", Three(args[0], args[1], IlLiterals.Str(enumType)), null, null);
        var kind = elem != null ? IlBuiltins.JoinKind(elem) : null;
        if (kind != null) return new IlCall("String.Join" + kind, args, null, null);
        return new IlCall("String.JoinOther", Three(args[0], args[1], IlLiterals.Str(IlTypes.Display(elem ?? values))), null, null);
    }

    private static List<IlExpr> Three(IlExpr a, IlExpr b, IlExpr c)
    {
        var r = new List<IlExpr>();
        r.Add(a);
        r.Add(b);
        r.Add(c);
        return r;
    }

    private static string TypeArgDefaultName(TypeSym p)
    {
        return (p.IsMethodParam ? "__tcs_dm_" : "__tcs_dc_") + p.Name;
    }

    // IL for the default value of a type argument (a hidden argument of the method for a method type argument, and of the member for a type argument of its type)
    private IlExpr? TypeArgDefaultIl(TypeSym p)
    {
        var name = TypeArgDefaultName(p);
        if (p.IsMethodParam) return new IlVar(name, IlTypes.ValueType(p), null);
        if (_decl == null || _decl.TypeParams.Count == 0) return null;
        if (_decl.DeclKind == DeclKinds.Interface || _decl.DeclKind == DeclKinds.Enum) return null;
        return new IlVar(name, IlTypes.ValueType(p), null);
    }

    // IL for a default value: an IlNewObj of the zero value for a source struct, the default passed by the caller for a type argument, a literal otherwise
    private IlExpr DefaultIl(TypeSym? t)
    {
        if (t != null && t.Kind == TypeKind.TypeParam)
        {
            var passed = TypeArgDefaultIl(t);
            if (passed != null) return new IlCall("__tcs_dv", One(passed), null, null);
        }
        if (IlTypes.IsUtf8Bytes(t)) return new IlCall("TinySystem.Utf8.Default", new List<IlExpr>(), IlTypes.Type(t!), null);
        if (IlTypes.IsUserStruct(t)) return new IlNewObj(TypeName(t!), StructTypeArgDefaults(t!), "new", IlTypes.Type(t!), null);
        return DefaultLiteral(t);
    }

    // Default values that can be written as a literal (number, bool, enum; null otherwise). Source structs, Utf8Bytes, and passed type-argument defaults are handled first by DefaultIl
    private static IlLit DefaultLiteral(TypeSym? type)
    {
        if (type == null) return IlLiterals.Null();
        // The default of an enum is 0 regardless of member values (C#: default(E) == 0)
        if (type.Kind == TypeKind.Enum) return IlLiterals.Int(0);
        switch (type.Kind)
        {
            case TypeKind.Bool: return IlLiterals.Bool(false);
            case TypeKind.Char:
            case TypeKind.Int:
            case TypeKind.Long:
            case TypeKind.UInt:
                return IlLiterals.Int(0);
            case TypeKind.Float:
            case TypeKind.Double:
                return IlLiterals.Float(0f);
        }
        return IlLiterals.Null();
    }

    // Default values of the type arguments passed to the zero value of a generic struct (`S.new`)
    private List<IlExpr> StructTypeArgDefaults(TypeSym t)
    {
        var r = new List<IlExpr>();
        if (t.Kind == TypeKind.Tuple)
        {
            foreach (var a in t.Args!) r.Add(TypeArgDefaultValue(a));
            return r;
        }
        if (t.Decl != null && t.Decl.TypeParams.Count > 0 && t.Args != null)
        {
            foreach (var a in t.Args) r.Add(TypeArgDefaultValue(a));
        }
        return r;
    }

    // The value passed as a type argument's default: a type argument passes on what it received, a mutable struct passes its zero value and how to copy it (a descriptor), an enum passes the name of its type (what String.FormatEnum takes)
    private IlExpr TypeArgDefaultValue(TypeSym t)
    {
        if (t.Kind == TypeKind.TypeParam)
        {
            var passed = TypeArgDefaultIl(t);
            if (passed != null) return passed;
        }
        if (NeedsTypeArgDescriptor(t))
            return new IlStructDescriptor(TypeName(t), StructTypeArgDefaults(t), IlTypes.HasToStringOverride(t), IlTypes.Type(t), null);
        if (t.Kind == TypeKind.Enum)
        {
            var type = IlNames.EnumTypeRef(t);
            if (type != null) return new IlCall("__tcs_etd", One(IlLiterals.Str(type)), null, null);
        }
        return DefaultIl(t);
    }

    // Structs for which a default value alone is not enough when used as a type argument: mutable (needs a way to copy) or has a ToString override
    private static bool NeedsTypeArgDescriptor(TypeSym t)
    {
        return IlTypes.IsMutableStruct(t) || (IlTypes.IsUserStruct(t) && IlTypes.HasToStringOverride(t));
    }

    // The copy of a struct parameter a function made here takes (the parameter of the closure that stands for a method group)
    private static IlExpr CopyIfMutableStruct(TypeSym? t, IlExpr value)
    {
        if (!IlTypes.IsMutableStruct(t)) return value;
        // A value that is wrapped into a `T?` is copied before the wrap: the copy is of the struct
        if (value is IlNullableWrap wrap) return wrap with { E = CopyIfMutableStruct(t, wrap.E) };
        return new IlStructCopy(value, false, value.Ty, null);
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
