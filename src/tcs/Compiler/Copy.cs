using System.Collections.Generic;

namespace Tcs;

// The copy pass: the one place that decides where a value is copied (BoundCopy). It runs on the ordered tree, after the order pass.
//
// Why a pass of its own, and why after order. Where a copy is taken is a rule about positions (il-spec §10): a value that goes into a place, to a parameter,
// out of a function, is a value of its own. That rule does not depend on the order of evaluation, and the order pass does not depend on it:
// the order pass only has to know which expressions are places (Places), which both passes read. The temporaries the order pass makes are places
// like any local, so the positions are final only after it: run before, the rule would miss the values the order pass moves into temporaries.
//
// Copy points (il-spec §10). A value of a mutable struct, or of a `T?` of one, is copied where it
//   - goes into a place: the initial value of a local (also a temporary), the value of an assignment (a property takes it as the argument of its set accessor);
//   - is passed: an argument of a call, of a constructor, of a function value, of a built-in method; an element of a new List, array or tuple;
//     a value a `with` sets; the parameter of a function value and the variable of a foreach, which take an element as the runtime has it (copied where the body starts);
//   - is returned;
//   - is the receiver of a method or of an accessor and is not a variable (Places): the method works on the copy, and what it writes is dropped.
// A new value is not copied: nothing else reads it (IsFresh). The result of a call is copied like any other value: the IL does not say a callee returns a new one.
// The source of a `with` on a struct is always copied: the copy is the value the `with` then writes.
// A value of a readonly struct is never copied, since nothing can write it.
public sealed class Copy : BoundRewriter
{
    private readonly Places _places;

    public Copy(Symbol? function)
    {
        _places = new Places(function);
    }

    public BoundBlock Body(BoundBlock body)
    {
        return Block(body);
    }

    // Each part of the tree is the part itself when nothing in it is copied (BoundRewrite): a body mostly has no copy point, and is not built again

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
        if (s is BoundForeach each)
        {
            var locals = new List<LocalSym>();
            locals.Add(each.Local);
            var collection = Expr(each.Collection);
            var body = Entered(locals, Block(each.Body), each.Pos);
            if (collection == each.Collection && body.Stats == each.Body.Stats) return each;
            return each with { Collection = collection, Body = body };
        }
        if (s is BoundReturn ret)
        {
            if (ret.Value == null) return ret;
            var value = Copied(Expr(ret.Value));
            return value == ret.Value ? ret : ret with { Value = value };
        }
        return BoundRewrite.Stat(s, this);
    }

    // The body of a function value or of a foreach, with each of these locals that holds a mutable struct copied first:
    // the local has the value as the runtime passed it, which is the element itself
    private static BoundBlock Entered(List<LocalSym> locals, BoundBlock body, int origin)
    {
        var stats = new List<BoundStat>();
        foreach (var local in locals)
        {
            if (!IlTypes.IsMutableStruct(local.Type)) continue;
            var read = new LocalPlace(local, local.Type, origin);
            stats.Add(new BoundExprStat(new BoundAssign(read, new BoundCopy(read, local.Type, origin), local.Type, origin), origin));
        }
        if (stats.Count == 0) return body;
        foreach (var s in body.Stats) stats.Add(s);
        return new BoundBlock(stats);
    }

    // `target = value`: the target is a place (its operands are values), and the value goes into it
    private BoundExpr Assign(BoundAssign assign)
    {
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
        if (e is LocalPlace || e is BoundLiteral || e is ThisValue || e is ThisPlace) return e;
        if (e is BoundLambda function)
        {
            var body = Entered(function.Params, Block(function.Body), function.Pos);
            return body.Stats == function.Body.Stats ? function : function with { Body = body };
        }
        if (e is BoundAssign assign) return Assign(assign);
        var mapped = BoundRewrite.Expr(e, this);
        if (mapped is BoundCall call)
        {
            var recv = call.Recv != null ? Receiver(call.Recv) : null;
            var args = Passed(call.Args);
            return recv == call.Recv && args == call.Args ? call : call with { Recv = recv, Args = args };
        }
        if (mapped is PropertyPlace property) return Property(property);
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
            return args == builtin.Args ? builtin : builtin with { Args = args };
        }
        if (mapped is BoundItems items)
        {
            var passed = Passed(items.Items);
            return passed == items.Items ? items : items with { Items = passed };
        }
        if (mapped is BoundTuple tuple)
        {
            var passed = Passed(tuple.Items);
            return passed == tuple.Items ? tuple : tuple with { Items = passed };
        }
        if (mapped is BoundRecord record)
        {
            var passed = Passed(record.Values);
            return passed == record.Values ? record : record with { Values = passed };
        }
        if (mapped is BoundHostOperator computed)
        {
            var passed = Passed(computed.Operands);
            return passed == computed.Operands ? computed : computed with { Operands = passed };
        }
        if (mapped is BoundEntries entries)
        {
            // The values of the pairs go into the Dictionary (the keys are not structs that are copied)
            var pairs = new List<BoundExpr>();
            for (int i = 0; i < entries.Pairs.Count; i++) pairs.Add(i % 2 == 1 ? Copied(entries.Pairs[i]) : entries.Pairs[i]);
            return entries with { Pairs = pairs };
        }
        if (mapped is BoundWith copied)
        {
            var src = copied.Src;
            if (IlTypes.IsMutableStruct(src.Type) && !(src is BoundCopy)) src = new BoundCopy(src, src.Type, src.Pos);
            return copied with { Src = src, Values = Passed(copied.Values) };
        }
        return mapped;
    }

    // A place: its operands are values, and a property of a struct value is called on a copy of it
    public Place Place(Place p)
    {
        var mapped = BoundRewrite.Place(p, this);
        if (mapped is PropertyPlace property) return Property(property);
        return mapped;
    }

    private PropertyPlace Property(PropertyPlace property)
    {
        if (property.Recv == null) return property;
        var recv = Receiver(property.Recv);
        return recv == property.Recv ? property : property with { Recv = recv };
    }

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
    private BoundExpr Receiver(BoundExpr recv)
    {
        if (!recv.Type.IsValueType || _places.IsVariable(recv)) return recv;
        return Copied(recv);
    }

    // The value at a copy point
    private static BoundExpr Copied(BoundExpr value)
    {
        var t = value.Type;
        if (!IlTypes.IsMutableStruct(t.Kind == TypeKind.Nullable ? t.Elem : t) || IsFresh(value)) return value;
        // A value that is wrapped into a `T?` is copied before the wrap: the copy is of the struct
        if (value is BoundConversion wrap && wrap.Kind == BoundConversionKind.ToNullable) return wrap with { E = Copied(wrap.E) };
        return new BoundCopy(value, t, value.Pos);
    }

    /// <summary>e の値が、ほかのどこからも読まれない新しい値か。</summary>
    public static bool IsFresh(BoundExpr e)
    {
        if (e is BoundNew || e is BoundCopy || e is BoundWith || e is BoundDefault || e is BoundTuple) return true;
        if (e is BoundLiteral lit) return lit.Value.Kind == ConstKind.Null;
        if (e is BoundConversion conv && conv.Kind == BoundConversionKind.ToNullable) return IsFresh(conv.E);
        return false;
    }
}
