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
//
// A value of a type parameter stored into a field or an element is copied by what the type argument says (a struct is copied: the IL call `__tcs_tc`, which a program that is not specialized has).
public sealed class Copy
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

    private BoundBlock Block(BoundBlock block)
    {
        var acc = new List<BoundStat>();
        foreach (var s in block.Stats) acc.Add(Stat(s));
        return new BoundBlock(acc);
    }

    private BoundStat Stat(BoundStat s)
    {
        if (s is BoundLocalDecl decl) return decl.Init == null ? decl : decl with { Init = Copied(Expr(decl.Init)) };
        if (s is BoundExprStat stat)
        {
            if (stat.E is BoundAssign assign) return stat with { E = Assign(assign) };
            return stat with { E = Expr(stat.E) };
        }
        if (s is BoundIf branch) return branch with { Cond = Expr(branch.Cond), Then = Block(branch.Then), Else = branch.Else != null ? Block(branch.Else) : null };
        if (s is BoundWhile loop) return loop with { Cond = Expr(loop.Cond), Body = Block(loop.Body), Step = loop.Step != null ? Block(loop.Step) : null };
        if (s is BoundDoWhile repeat) return repeat with { Body = Block(repeat.Body), Cond = Expr(repeat.Cond) };
        if (s is BoundCount count) return count with { Start = Expr(count.Start), Limit = Expr(count.Limit), Body = Block(count.Body) };
        if (s is BoundScope scope) return scope with { Body = Block(scope.Body) };
        if (s is BoundBreakScope breaks) return breaks with { Body = Block(breaks.Body) };
        if (s is BoundForeach each)
        {
            var locals = new List<LocalSym>();
            locals.Add(each.Local);
            return each with { Collection = Expr(each.Collection), Body = Entered(locals, Block(each.Body), each.Origin) };
        }
        if (s is BoundReturn ret) return ret.Value == null ? ret : ret with { Value = Copied(Expr(ret.Value)) };
        return s;
    }

    // The body of a function value or of a foreach, with each of these locals that holds a mutable struct copied first:
    // the local has the value as the runtime passed it, which is the element itself
    private static BoundBlock Entered(List<LocalSym> locals, BoundBlock body, IlPos? origin)
    {
        var stats = new List<BoundStat>();
        foreach (var local in locals)
        {
            if (!IlTypes.IsMutableStruct(local.Type)) continue;
            var read = new BoundLocal(local, local.Type, origin);
            stats.Add(new BoundExprStat(new BoundAssign(read, new BoundCopy(read, local.Type, origin), local.Type, origin), origin));
        }
        if (stats.Count == 0) return body;
        foreach (var s in body.Stats) stats.Add(s);
        return new BoundBlock(stats);
    }

    // `target = value`: the target is a place (its operands are values), and the value goes into it
    private BoundExpr Assign(BoundAssign assign)
    {
        var target = Expr(assign.Target);
        var value = Expr(assign.Value);
        // What is read only to find a fault is dropped, and a call that writes places gives its values to the places itself
        if (target is BoundDiscard || value is BoundOutCall) return assign with { Target = target, Value = value };
        value = Copied(value);
        if (Stores(target) && target.Type.Kind == TypeKind.TypeParam && !IsFresh(value)) value = new BoundCopy(value, value.Type, value.Origin);
        return assign with { Target = target, Value = value };
    }

    // A place inside an object or a collection, or of a type: what is stored there is read later by others
    private static bool Stores(BoundExpr place)
    {
        return place is BoundField || place is BoundStaticField || place is BoundElement;
    }

    private BoundExpr Expr(BoundExpr e)
    {
        if (e is BoundLambda function) return function with { Body = Entered(function.Params, Block(function.Body), function.Origin) };
        if (e is BoundAssign assign) return Assign(assign);
        var mapped = BoundNodes.MapOperands(e, x => Expr(x));
        if (mapped is BoundCall call) return call with { Recv = call.Recv != null ? Receiver(call.Recv) : null, Args = Passed(call.Args) };
        if (mapped is BoundProperty property) return property.Recv == null ? property : property with { Recv = Receiver(property.Recv) };
        if (mapped is BoundNew made) return made with { Args = Passed(made.Args) };
        if (mapped is BoundInvoke invoke) return invoke with { Args = Passed(invoke.Args) };
        if (mapped is BoundBuiltinCall builtin) return builtin with { Args = Passed(builtin.Args) };
        if (mapped is BoundItems items) return items with { Items = Passed(items.Items) };
        if (mapped is BoundTuple tuple) return tuple with { Items = Passed(tuple.Items) };
        if (mapped is BoundRecord record) return record with { Values = Passed(record.Values) };
        if (mapped is BoundHostOperator computed) return computed with { Operands = Passed(computed.Operands) };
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
            if (IlTypes.IsMutableStruct(src.Type) && !(src is BoundCopy)) src = new BoundCopy(src, src.Type, src.Origin);
            return copied with { Src = src, Values = Passed(copied.Values) };
        }
        return mapped;
    }

    private static List<BoundExpr> Passed(List<BoundExpr> values)
    {
        var r = new List<BoundExpr>();
        foreach (var v in values) r.Add(Copied(v));
        return r;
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
        return new BoundCopy(value, t, value.Origin);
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
