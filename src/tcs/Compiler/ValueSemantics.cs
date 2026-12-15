using System.Collections.Generic;

namespace Tcs;

// The value semantics pass: the one place that makes explicit what C# does with values. It runs on the ordered tree, after the order pass, and gives the tree
// of the stage Explicit:
//   - a property is read by a call of its get accessor (BoundGet), and written by a call of its set accessor with the value (BoundSet);
//   - an element of a List or of a Dictionary (and a byte of a Utf8Bytes) is read and written by the runtime operation of its collection (BoundOp: ListGet, ListSet, ...);
//   - `==` and `!=` of two records of one class, and of two values of one record struct, are a call of the equality member of their type (BoundEquality),
//     which compares their members; `==` of a record and the null literal is whether it is null;
//   - a runtime operation that compares elements (List.Contains, IndexOf, Remove, Queue.Contains) is given how it compares them (Comparing);
//   - a conversion is its explicit form, by its kind (Converted): a box, an unbox, a widening or a cast of an object, `as`, a conversion of a number,
//     a wrap into a `T?` or the value of one, or the runtime operation that makes the text of a value or faults on a number;
//   - a value is copied where C# copies it (BoundCopy).
// Each rule replaces one node by one node of the same effect (a read of a property was an operation, and so is the call), so the tree keeps the exit form of order.
//
// Why a pass of its own, and why after order. Where a copy is taken is a rule about positions (il-spec §10): a value that goes into a place, to a parameter,
// out of a function, is a value of its own. That rule does not depend on the order of evaluation, and the order pass does not depend on it:
// the order pass only has to know which receivers are variables (PlaceArg), which both passes read. The temporaries the order pass makes are places
// like any local, so the positions are final only after it: run before, the rule would miss the values the order pass moves into temporaries.
// A property stays a place through order, which finds its receiver once for a read and a write (`p.P += 1`), and becomes its calls here.
//
// Copy points (il-spec §10). A value of a mutable struct or of a `T?` of one, or a KeyValuePair (TypeFacts.IsCopiedValue), is copied where it
//   - goes into a place: the initial value of a local (also a temporary), the value of an assignment (a property takes it as the argument of its set accessor);
//   - is passed: an argument of a call, of a constructor, of a function value, of a built-in method; an element of a new tuple;
//     the parameter of a function value, which takes the value as the caller has it (copied where the body starts);
//   - is returned;
//   - is the receiver of a method or of an accessor and is not a variable (PlaceArg): the method works on the copy, and what it writes is dropped.
// A new value is not copied: nothing else reads it (BoundTypes.IsFresh). The result of a call is copied like any other value: the IL does not say a callee returns a new one.
// The element a foreach reads and the source of a `with` on a struct go into a local (Desugar.cs), which copies them. The KeyValuePair a foreach reads
// from the slot of a Dictionary (DictPair) is copied there too: the value the slot has then, which is what the variable keeps when the Dictionary writes the slot again.
// A value of a readonly struct is never copied, since nothing can write it.
public sealed class ValueSemantics : BoundRewriter
{
    public BoundBlock Body(BoundBlock body)
    {
        return Block(body);
    }

    // Each part of the tree is the part itself when nothing in it changes (BoundRewrite): a body mostly has no copy point and no property, and is not built again

    public BoundBlock Block(BoundBlock block) => BoundRewrite.Block(block, this);

    // No pattern is left after the pattern pass
    public BoundPattern Pattern(BoundPattern p) => BoundRewrite.Pattern(p, this);

    public BoundStat Stat(BoundStat s)
    {
        if (s is BoundLocalDecl decl)
        {
            if (decl.Init == null) return decl;
            var init = Copied(Expr(decl.Init));
            return init == decl.Init ? decl : decl with { Init = init };
        }
        if (s is BoundExprStat stat)
        {
            BoundExpr e;
            if (stat.E is BoundAssign assign) e = Assign(assign);
            else e = Expr(stat.E);
            return e == stat.E ? stat : stat with { E = e };
        }
        if (s is BoundReturn ret)
        {
            if (ret.Value == null) return ret;
            var value = Copied(Expr(ret.Value));
            return value == ret.Value ? ret : ret with { Value = value };
        }
        return BoundRewrite.Stat(s, this);
    }

    // The body of a function value, with each of its parameters that holds a mutable struct copied first: the parameter has the value as the caller passed it
    private static BoundBlock Entered(List<LocalSym> locals, BoundBlock body, int origin)
    {
        var stats = new List<BoundStat>();
        foreach (var local in locals)
        {
            if (!TypeFacts.IsMutableStruct(local.Type)) continue;
            var read = new LocalPlace(local, local.Type, origin);
            stats.Add(new BoundExprStat(new BoundAssign(read, new BoundCopy(read, local.Type, origin), local.Type, origin), origin));
        }
        if (stats.Count == 0) return body;
        foreach (var s in body.Stats) stats.Add(s);
        return new BoundBlock(stats);
    }

    // `target = value`: the target is a place (its operands are values), and the value goes into it. A property takes it as the argument of its set accessor
    private BoundExpr Assign(BoundAssign assign)
    {
        if (assign.Target is PropertyPlace property)
        {
            var recv = property.Recv != null ? Receiver(Expr(property.Recv)) : null;
            return new BoundSet(recv, property.Property, Copied(Expr(assign.Value)), TypeSym.VoidType, assign.Pos);
        }
        // An element of a collection takes it as the value its runtime operation writes
        if (assign.Target is IndexerPlace indexed)
        {
            var args = new List<BoundExpr>();
            args.Add(Expr(indexed.Recv));
            args.Add(Expr(indexed.Index));
            args.Add(Copied(Expr(assign.Value)));
            return new BoundOp(indexed.Recv.Type.Kind == TypeKind.Dict ? BuiltinOp.DictSet : BuiltinOp.ListSet, args, TypeSym.VoidType, assign.Pos);
        }
        var target = Place(assign.Target);
        var value = Expr(assign.Value);
        // What is read only to find a fault is dropped, and a call that writes places gives its values to the places itself
        if (!(target is DiscardPlace || value is BoundOutCall))
        {
            value = Copied(value);
        }
        return target == assign.Target && value == assign.Value ? assign : assign with { Target = target, Value = value };
    }

    public BoundExpr Expr(BoundExpr e)
    {
        // The nodes a body is mostly made of come first. A node with no operand has no copy point in it
        if (e is LocalPlace || e is BoundConst || e is ThisValue || e is ThisPlace) return e;
        if (e is BoundLambda function)
        {
            var body = Entered(function.Params, Block(function.Body), function.Pos);
            return body.Stats == function.Body.Stats ? function : function with { Body = body };
        }
        if (e is BoundAssign assign) return Assign(assign);
        var mapped = BoundRewrite.Expr(e, this);
        if (mapped is BoundConversion conv) return Converted(conv);
        if (mapped is BoundBinary bin) return Compared(bin);
        if (mapped is BoundCall call)
        {
            var recv = call.Recv != null ? Receiver(call.Recv) : null;
            var args = Passed(call.Args);
            return recv == call.Recv && args == call.Args ? call : call with { Recv = recv, Args = args };
        }
        // A read of an element of a collection is its runtime operation
        if (mapped is IndexerPlace element) return Op(Getter(element.Recv.Type), element.Type, element.Pos, element.Recv, element.Index);
        // A read of a property is a call of its get accessor
        if (mapped is PropertyPlace property) return new BoundGet(property.Recv != null ? Receiver(property.Recv) : null, property.Property, property.Type, property.Pos);
        if (mapped is BoundNew made)
        {
            var args = Passed(made.Args);
            return args == made.Args ? made : made with { Args = args };
        }
        if (mapped is BoundInvoke invoke)
        {
            var args = Passed(invoke.Args);
            return args == invoke.Args ? invoke : invoke with { Args = args };
        }
        if (mapped is BoundBuiltinCall builtin)
        {
            var args = Passed(builtin.Args);
            if (builtin.Method.Row != null && ComparesElements(builtin.Method.Row.Op))
            {
                args = new List<BoundExpr>(args);
                // The collection is the receiver, or the first argument of the method of TinySystem that names it
                var collection = builtin.Recv != null ? builtin.Recv : builtin.Args[0];
                args.Add(Comparing(collection.Type.Elem, builtin.Pos));
            }
            return args == builtin.Args ? builtin : builtin with { Args = args };
        }
        if (mapped is BoundOp op)
        {
            var args = Passed(op.Args);
            return args == op.Args ? op : op with { Args = args };
        }
        if (mapped is BoundTuple tuple)
        {
            var passed = Passed(tuple.Items);
            return passed == tuple.Items ? tuple : tuple with { Items = passed };
        }
        if (mapped is BoundHostOperator computed)
        {
            var passed = Passed(computed.Operands);
            return passed == computed.Operands ? computed : computed with { Operands = passed };
        }
        return mapped;
    }

    // A place that is written: its operands are values. The place a property is is written by its set accessor (Assign), and read by its get accessor (Expr)
    public Place Place(Place p) => BoundRewrite.Place(p, this);

    private static List<BoundExpr> Passed(List<BoundExpr> values)
    {
        List<BoundExpr>? r = null;
        for (int i = 0; i < values.Count; i++)
        {
            var v = Copied(values[i]);
            if (r == null)
            {
                if (v == values[i]) continue;
                r = new List<BoundExpr>();
                for (int j = 0; j < i; j++) r.Add(values[j]);
            }
            r.Add(v);
        }
        return r != null ? r : values;
    }

    // The receiver of a method or of an accessor of a struct: the variable itself, or a copy of a value
    private static BoundExpr Receiver(BoundExpr recv)
    {
        if (!recv.Type.IsValueType || recv is PlaceArg) return recv;
        return Copied(recv);
    }

    private static bool ComparesElements(BuiltinOp op)
    {
        return op == BuiltinOp.ListContains || op == BuiltinOp.ListIndexOf || op == BuiltinOp.ListRemove || op == BuiltinOp.QueueContains;
    }

    // How a runtime operation compares two elements of the type, as EqualityComparer<T>.Default does: a way (ElementEquality) for a number, a string and a reference,
    // and a function of two elements for a struct and a `T?`. An object, an interface and a record are compared by what they are at run time, which for a record
    // is its members (there is no inheritance, so both are of its class)
    private static BoundExpr Comparing(TypeSym element, int at)
    {
        var t = element.WithoutAnnotation();
        if (t.Kind == TypeKind.Nullable || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Tuple) return new BoundEqualityFunction(t, TypeSym.ObjectType, at);
        ElementEquality way;
        if (t.Kind == TypeKind.Float || t.Kind == TypeKind.Double) way = ElementEquality.Float;
        else if (t.Kind == TypeKind.String) way = ElementEquality.Text;
        else if (t.Kind == TypeKind.Object || t.Kind == TypeKind.Interface || t.Kind == TypeKind.Class && t.Decl != null && t.Decl.IsRecord) way = ElementEquality.Object;
        else if (!t.IsValueType) way = ElementEquality.Identity;
        else way = ElementEquality.Value;
        return new BoundConst(ConstValue.OfInt((int)way), TypeSym.IntType, at);
    }

    // An equality of records and record structs as the call of the equality member of their type. A record compared with null is a reference compared with null:
    // the member gives that too (C# §15.16.4)
    private static BoundExpr Compared(BoundBinary bin)
    {
        if (BoundTypes.ComparesByMember(bin))
        {
            bool equal = bin.Op == BoundBinaryOp.ValueEq || bin.Op == BoundBinaryOp.RecordEq || bin.Op == BoundBinaryOp.RefEq;
            return new BoundEquality(bin.L, bin.R, equal, bin.Type, bin.Pos);
        }
        if (bin.Op == BoundBinaryOp.RecordEq) return bin with { Op = BoundBinaryOp.RefEq };
        if (bin.Op == BoundBinaryOp.RecordNe) return bin with { Op = BoundBinaryOp.RefNe };
        return bin;
    }

    // A conversion as its explicit form, by its kind. Its operand is in its explicit form already
    private static BoundExpr Converted(BoundConversion conv)
    {
        var e = conv.E;
        var t = conv.Type;
        var at = conv.Pos;
        switch (conv.Kind)
        {
            case BoundConversionKind.Box: return new BoundBox(e, t, at);
            case BoundConversionKind.Reference: return new BoundUpcast(e, t, at);
            case BoundConversionKind.Cast: return new BoundCast(e, t, at);
            case BoundConversionKind.As: return new BoundAs(e, t, at);
            case BoundConversionKind.Unbox: return new BoundUnbox(e, t, at);
            case BoundConversionKind.ToNullable: return new BoundNullableWrap(e, t, at);
            case BoundConversionKind.FromNullable: return new BoundNullableValue(e, t, at);
            case BoundConversionKind.IntToFloat: return new BoundNumConvert(NumConversion.ToFloat, e, t, at);
            case BoundConversionKind.LiftedIntToFloat: return new BoundNumConvert(NumConversion.LiftedToFloat, e, t, at);
            case BoundConversionKind.Integer: return new BoundNumConvert(NumConversion.Integer, e, t, at);
            case BoundConversionKind.Same: return new BoundNumConvert(NumConversion.Same, e, t, at);
            case BoundConversionKind.Narrow: return new BoundNumConvert(NumConversion.Narrow, e, t, at);
            // A float with no int, and an int with no char, fault: the runtime converts them
            case BoundConversionKind.FloatToInt: return Op(BuiltinOp.FloatToInt, t, at, e);
            case BoundConversionKind.IntToChar: return Op(BuiltinOp.IntToChar, t, at, e);
            // The text of a value is made by the runtime: the name of the member of an enum from the names of the enum, the text of a value whose type
            // does not say what it holds from the value it holds (before any widening of it)
            case BoundConversionKind.IntToText: return Op(BuiltinOp.IntToString, t, at, e);
            case BoundConversionKind.FloatToText: return Op(BuiltinOp.FloatToString, t, at, e);
            case BoundConversionKind.BoolToText: return Op(BuiltinOp.BoolToString, t, at, e);
            case BoundConversionKind.CharToText: return Op(BuiltinOp.CharToString, t, at, e);
            case BoundConversionKind.RuneToText: return Op(BuiltinOp.RuneToString, t, at, e);
            case BoundConversionKind.EnumToText:
                return Op(BuiltinOp.FormatEnum, t, at, e, Text(TypeFacts.EnumTypeRef(TypeFacts.UnwrapNullable(e.Type))!, at), Text("G", at));
        }
        return Op(BuiltinOp.ValueToString, t, at, Natural(e));
    }

    // The value before it was widened (to an object, an interface): the text of a value is of the value of its own type. A copy of a struct is of the struct
    private static BoundExpr Natural(BoundExpr value)
    {
        if (value is BoundUpcast up) return Natural(up.E);
        if (value is BoundBox box) return Natural(box.E);
        // A cast of a value to object is its box
        if (value is BoundCast cast && cast.Type.Kind == TypeKind.Object && cast.E.Type.IsValueType && cast.E.Type.Kind != TypeKind.Nullable) return Natural(cast.E);
        if (value is BoundCopy copy && (copy.E is BoundUpcast || copy.E is BoundBox))
        {
            var inner = Natural(copy.E);
            return new BoundCopy(inner, inner.Type, copy.Pos);
        }
        return value;
    }

    private static BoundOp Op(BuiltinOp op, TypeSym type, int at, BoundExpr a)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        return new BoundOp(op, args, type, at);
    }

    // The runtime operation that reads an element of a collection of the type: a byte of a Utf8Bytes, the value of a key of a Dictionary,
    // the element at an index of a List (or of the Keys or the Values of a Dictionary, which are Lists the runtime made)
    private static BuiltinOp Getter(TypeSym collection)
    {
        if (collection.Kind == TypeKind.Utf8Bytes) return BuiltinOp.Utf8At;
        if (collection.Kind == TypeKind.Dict) return BuiltinOp.DictGet;
        return BuiltinOp.ListGet;
    }

    private static BoundOp Op(BuiltinOp op, TypeSym type, int at, BoundExpr a, BoundExpr b)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        args.Add(b);
        return new BoundOp(op, args, type, at);
    }

    private static BoundOp Op(BuiltinOp op, TypeSym type, int at, BoundExpr a, BoundExpr b, BoundExpr c)
    {
        var args = new List<BoundExpr>();
        args.Add(a);
        args.Add(b);
        args.Add(c);
        return new BoundOp(op, args, type, at);
    }

    private static BoundConst Text(string s, int at) => new BoundConst(ConstValue.OfString(s), TypeSym.StringType, at);

    // The value at a copy point
    private static BoundExpr Copied(BoundExpr value)
    {
        if (!TypeFacts.IsCopiedValue(value.Type) || BoundTypes.IsFresh(value)) return value;
        // A value that is wrapped into a `T?` is copied before the wrap: the copy is of the struct
        if (value is BoundNullableWrap wrap) return wrap with { E = Copied(wrap.E) };
        return new BoundCopy(value, value.Type, value.Pos);
    }
}
