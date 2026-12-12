using System.Collections.Generic;

namespace Tcs;

// Ordered bound tree → IL. Each bound node becomes the IL node of the same meaning: this makes no decision about order, copies or checks.
// What a node means in IL that depends on its types is read here from the types of the node (a method of a struct is a function of its type that takes the struct,
// a static member of a host type is a value or a function of the host, an operator on an enum of a narrow type wraps to its range), with the helpers of IlBuild
// that work on IL and types.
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
                if (assign.Target is BoundProperty set) return new IlCallStat(IlBuild.PropSet(set.Recv != null ? Expr(set.Recv) : null, _names.N(set.Property), StaticOwner(set), Expr(assign.Value), StructOwner(set), StaticArgs(set)), stat.Origin);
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
        if (s is BoundNoMatch) return IlBuild.NoMatch();
        if (s is BoundForeach each)
        {
            var collection = Expr(each.Collection);
            if (each.Collection.Type.Kind == TypeKind.Dict) return new IlForeachDict(each.Local.IlName, collection, Block(each.Body), each.Origin);
            if (each.Collection.Type.Kind == TypeKind.String) return new IlForeachRunes(each.Local.IlName, collection, Block(each.Body), each.Origin);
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

    // The struct that has the accessors of a property of a struct (they are functions of the type that take the struct), or null
    private string? StructOwner(BoundProperty property)
    {
        return property.Recv != null && IlTypes.IsUserStruct(property.Recv.Type) ? _names.TypeRef(property.Property.Owner!) : null;
    }

    // What the accessors of a static property of a generic type take after their own arguments: the default value of each type argument of the type
    private List<IlExpr> StaticArgs(BoundProperty property)
    {
        var r = new List<IlExpr>();
        if (property.Recv != null || property.TypeArgs == null || !IlTypes.PassesTypeArgDefaults(property.Property.Owner)) return r;
        foreach (var a in property.TypeArgs) r.Add(_names.DefaultIl(a));
        return r;
    }

    private IlExpr Expr(BoundExpr e)
    {
        return IlBuild.TypedAs(Untyped(e), e.Type);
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
        if (e is BoundField field) return new IlField(Expr(field.Recv), _names.N(field.Field), null, null);
        if (e is BoundCall call)
        {
            var args = new List<IlExpr>();
            foreach (var a in call.Args) args.Add(Expr(a));
            // A generic method takes, after its own arguments, what it needs to know of each type argument: its default value, or for a struct how to make and copy one
            if (call.TypeArgs != null)
            {
                foreach (var t in call.TypeArgs) args.Add(_names.TypeArgDefaultValue(t));
            }
            if (call.Recv == null) return _names.StaticCall(call.Method.Owner!, _names.CallName(call.Method), args, null, null);
            // A method of a struct is a function of the type that takes the struct first (il-spec §10)
            if (IlTypes.IsUserStruct(call.Recv.Type))
            {
                var all = new List<IlExpr>();
                all.Add(Expr(call.Recv));
                foreach (var a in args) all.Add(a);
                return _names.StaticCall(call.Method.Owner!, _names.N(call.Method), all, null, null);
            }
            return new IlInvoke(Expr(call.Recv), _names.N(call.Method), args, null, null);
        }
        if (e is BoundBinary binary) return Binary(binary);
        if (e is BoundNonNull check)
        {
            var value = Expr(check.E);
            return new IlNonNull(value, value.Ty, value.Origin);
        }
        if (e is BoundConditional choice) return IlTyping.Ternary(Expr(choice.Cond), Expr(choice.WhenTrue), Expr(choice.WhenFalse), null);
        if (e is BoundTypeTest test) return IlBuild.TypeCheck(Expr(test.E), test.E.Type, test.Target)!;
        // The get accessor of a static property is a function of its type (of the host, for a property of a host type)
        if (e is BoundProperty shared && shared.Recv == null) return _names.StaticCall(shared.Property.Owner!, "get_" + _names.N(shared.Property), StaticArgs(shared), null, null);
        if (e is BoundProperty get) return IlBuild.PropGet(Expr(get.Recv!), _names.N(get.Property), null, StructOwner(get), new List<IlExpr>(), null);
        if (e is BoundDefault zero) return _names.DefaultIl(zero.Type);
        if (e is BoundCopy own)
        {
            var value = Expr(own.E);
            // A value of a type parameter is copied by what its argument says (a struct is copied, and any other value is itself)
            if (own.Type.Kind == TypeKind.TypeParam)
            {
                var passed = _names.TypeArgDefaultIl(own.Type);
                return passed != null ? new IlCall("__tcs_tc", Two(passed, value), value.Ty, null) : value;
            }
            return new IlStructCopy(value, own.Type.Kind == TypeKind.Nullable, value.Ty, null);
        }
        if (e is BoundStaticField stat) return _names.StaticField(stat.Field);
        if (e is BoundRecord record)
        {
            var entries = new List<IlTableEntry>();
            for (int i = 0; i < record.Members.Count; i++) entries.Add(new IlTableEntry(null, Expr(record.Values[i]), _names.N(record.Members[i])));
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
                case "==": return IlTyping.Bin(IlBinOp.Eq, IlBuild.EqualityOperand(first, second), IlBuild.EqualityOperand(second, first), null);
                case "!=": return IlTyping.Bin(IlBinOp.Ne, IlBuild.EqualityOperand(first, second), IlBuild.EqualityOperand(second, first), null);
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
        if (e is BoundMethodGroup group) return _names.MethodGroupAs(group.Method, group.Type, _names.MethodGroup(group.Method, group.TypeArgs));
        if (e is BoundLambda function) return Lambda(function);
        if (e is BoundElement element) return IlBuild.Element(element.Recv.Type, Expr(element.Recv), Expr(element.Index));
        if (e is BoundBuiltinMember member) return IlBuild.BuiltinMember(member.Member, member.Recv.Type, Expr(member.Recv))!;
        if (e is BoundBuiltinCall builtin) return Builtin(builtin);
        if (e is BoundFormat format)
        {
            var value = Expr(format.E);
            var named = IlBuild.WrapEnumFormat(format.E.Type, value, format.Format);
            if (named != null) return named;
            var number = IlBuild.WrapNumberFormat(format.E.Type, value, format.Format);
            return number != null ? number : _names.Unmapped("format " + format.Format + " of " + format.E.Type.Name);
        }
        if (e is BoundPad pad) return new IlCall("String.Align", Two(Expr(pad.E), IlLiterals.Int(pad.Width)), IlType.String, null);
        if (e is BoundNew made)
        {
            var args = new List<IlExpr>();
            foreach (var a in made.Args) args.Add(Expr(a));
            if (IlTypes.IsUtf8Bytes(made.Type)) return IlBuild.NewUtf8Bytes(made.Type, args);
            // A Random is an object of the runtime (il-spec §13)
            if (made.Type.Kind == TypeKind.Random) return new IlNewObj("TinySystem.Random", args, "new", IlType.Random, null);
            if (made.Type.Kind == TypeKind.TypeParam)
            {
                var passed = _names.TypeArgDefaultIl(made.Type);
                return passed != null ? new IlCall("__tcs_nt", One(passed), null, null) : _names.Unmapped("new of " + made.Type.Name);
            }
            // A generic type takes, after the arguments of the constructor, what it needs to know of each type argument
            if (IlTypes.PassesTypeArgDefaults(made.Type.Decl) && made.Type.Args != null)
            {
                foreach (var t in made.Type.Args) args.Add(_names.TypeArgDefaultValue(t));
            }
            if (IlTypes.IsUserStruct(made.Type)) return _names.NewStruct(made.Type, made.Ctor, args);
            return _names.NewObject(made.Type, made.Ctor, args);
        }
        if (e is BoundWith copied)
        {
            var overrides = new List<IlOverride>();
            for (int i = 0; i < copied.Members.Count; i++) overrides.Add(new IlOverride(_names.N(copied.Members[i]), Expr(copied.Values[i])));
            return new IlWith(Expr(copied.Src), overrides, null, null);
        }
        if (e is BoundTuple tuple)
        {
            var entries = new List<IlTableEntry>();
            for (int i = 0; i < tuple.Items.Count; i++) entries.Add(new IlTableEntry(null, Expr(tuple.Items[i]), "Item" + (i + 1)));
            return new IlTable(entries, null, null, false, null, null, null);
        }
        if (e is BoundNewCollection collection) return IlBuild.NewCollection(collection.Type);
        if (e is BoundNewArray array) return _names.NewArray(array.Type.Elem, Expr(array.Length));
        if (e is BoundItems items)
        {
            // A HashSet takes each element as Add does: the IL has no table of a HashSet
            if (items.Type.Kind == TypeKind.HashSet)
            {
                var set = IlBuild.NewCollection(items.Type);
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
        if (e is BoundUnary flipped && flipped.Op == BoundUnaryOp.IntNot) return IlBuild.WrapToEnum(flipped.E.Type, IlTyping.Un(IlUnOp.BitNot, Expr(flipped.E), null));
        if (e is BoundUnary unary) return IlTyping.Un(unary.Op == BoundUnaryOp.BoolNot ? IlUnOp.Not : IlUnOp.Neg, Expr(unary.E), null);
        if (e is BoundConversion conv)
        {
            if (conv.Kind == BoundConversionKind.Reference || conv.Kind == BoundConversionKind.Box) return IlBuild.UpcastTo(conv.Type, Expr(conv.E));
            if (conv.Kind == BoundConversionKind.Cast) return IlBuild.ReferenceCast(Expr(conv.E), conv.E.Type, conv.Type, true);
            // A float as an int goes toward zero, and an int as a char is checked (il-spec §5, il-reference)
            if (conv.Kind == BoundConversionKind.FloatToInt) return new IlCall("__tcs_trunc", One(Expr(conv.E)), IlType.Int, null);
            if (conv.Kind == BoundConversionKind.IntToFloat && conv.E.Type.Kind == TypeKind.Nullable) return IlTyping.NumericConvert(Expr(conv.E), IlType.Float, false, null);
            if (conv.Kind == BoundConversionKind.IntToChar) return new IlCall("__tcs_char", One(Expr(conv.E)), null, null);
            if (conv.Kind == BoundConversionKind.ToNullable) return IlTyping.NullableWrap(Expr(conv.E), IlTypes.Type(conv.Type.Elem), null);
            if (conv.Kind == BoundConversionKind.FromNullable) return IlTyping.NullableValue(Expr(conv.E), null);
            if (conv.Kind == BoundConversionKind.As) return IlBuild.AsDesignated(Expr(conv.E), conv.Type);
            if (conv.Kind == BoundConversionKind.IntToText) return new IlCall("__tcs_str", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.FloatToText) return new IlCall("__tcs_fstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.BoolToText) return new IlCall("__tcs_bstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.CharToText) return new IlCall("__tcs_cstr", One(Expr(conv.E)), IlType.String, null);
            if (conv.Kind == BoundConversionKind.EnumToText) return IlBuild.FormatEnum(conv.E.Type, Expr(conv.E), "G")!;
            if (conv.Kind == BoundConversionKind.HeldToText) return _names.StringifyByValue(conv.E.Type, Expr(conv.E));
            if (conv.Kind == BoundConversionKind.RuneToText) return IlBuild.RuneToString(Expr(conv.E));
            if (conv.Kind == BoundConversionKind.Same) return Expr(conv.E);
            if (conv.Kind == BoundConversionKind.Narrow)
            {
                var wrapped = IlBuild.WrapToEnum(conv.Type, Expr(conv.E));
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
            case BoundBinaryOp.IntDiv: return new IlCall("__tcs_idiv", Two(l, r), IlBuild.ValueTypeOf(bin.Type), null);
            case BoundBinaryOp.IntRem: return new IlCall("__tcs_irem", Two(l, r), IlBuild.ValueTypeOf(bin.Type), null);
            // + - * in a checked context fault when the result is not an int (il-spec §5)
            case BoundBinaryOp.IntAddChecked: return new IlCall("__tcs_cadd", Two(l, r), null, null);
            case BoundBinaryOp.IntSubChecked: return new IlCall("__tcs_csub", Two(l, r), null, null);
            case BoundBinaryOp.IntMulChecked: return new IlCall("__tcs_cmul", Two(l, r), null, null);
            case BoundBinaryOp.FloatRem: return new IlCall("__tcs_fmod", Two(l, r), null, null);
            // The order of the numbers of a uint enum is the order without a sign (il-spec §2)
            case BoundBinaryOp.UIntLt: return IlBuild.Relation(IlBinOp.Lt, l, r, true);
            case BoundBinaryOp.UIntLe: return IlBuild.Relation(IlBinOp.Le, l, r, true);
            case BoundBinaryOp.UIntGt: return IlBuild.Relation(IlBinOp.Gt, l, r, true);
            case BoundBinaryOp.UIntGe: return IlBuild.Relation(IlBinOp.Ge, l, r, true);
            // The sum and the difference with an enum are wrapped to the range of the type of the result (il-spec §2)
            case BoundBinaryOp.IntAdd:
            case BoundBinaryOp.IntSub:
                if (bin.L.Type.Kind == TypeKind.Enum || bin.R.Type.Kind == TypeKind.Enum) return IlBuild.WrapToResult(bin.Type, IlTyping.Bin(bin.Op == BoundBinaryOp.IntAdd ? IlBinOp.AddNum : IlBinOp.Sub, l, r, null));
                break;
        }
        // The equality of a record struct is a function of the type (il-spec §10)
        if (bin.Op == BoundBinaryOp.ValueEq || bin.Op == BoundBinaryOp.ValueNe)
        {
            var same = new IlStaticCall(_names.TypeName(bin.L.Type), "op_Equality", Two(l, r), IlType.Bool, null);
            if (bin.Op == BoundBinaryOp.ValueEq) return same;
            return IlTyping.Paren(IlTyping.Un(IlUnOp.Not, same, null), null);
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
            if (name == "TinySystem.List.Sort") return IlBuild.SortCall(name, call.Args[0].Type, args);
            if (name == "TinySystem.String.Join") return IlBuild.Join(call.Args.Count == 2 ? call.Args[1].Type : null, args);
            return new IlCall(name, args, null, null);
        }
        switch (m.Builtin)
        {
            case "Random.Shared": return new IlCall("TinySystem.Random.Shared", new List<IlExpr>(), IlType.Random, null);
            case "Math.CompareTo": return new IlCall("Math.CompareTo", Two(recv!, args[0]), IlType.Int, null);
            case "Nullable.GetValueOrDefault": return IlTyping.NullableGetOrDefault(recv!, _names.DefaultIl(call.Recv!.Type.Elem), null);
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
        var joined = IlBuild.IsJoin(m) && call.Args.Count == 2 ? call.Args[1].Type : null;
        return _names.BoundBuiltinCall(m, call.Recv != null ? call.Recv.Type : null, recv, args, joined);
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
