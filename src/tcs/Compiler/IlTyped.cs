// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

// Copies of a node with its type or its position replaced (the records are immutable), and the child expressions of an expression
public static class IlTyped
{
    // The expression with its type set
    public static IlExpr With(IlExpr e, IlType ty)
    {
        if (e is IlLit nIlLit) return nIlLit with { Ty = ty };
        if (e is IlVar nIlVar) return nIlVar with { Ty = ty };
        if (e is IlField nIlField) return nIlField with { Ty = ty };
        if (e is IlNonNull nIlNonNull) return nIlNonNull with { Ty = ty };
        if (e is IlIndex nIlIndex) return nIlIndex with { Ty = ty };
        if (e is IlLen nIlLen) return nIlLen with { Ty = ty };
        if (e is IlBin nIlBin) return nIlBin with { Ty = ty };
        if (e is IlUn nIlUn) return nIlUn with { Ty = ty };
        if (e is IlParen nIlParen) return nIlParen with { Ty = ty };
        if (e is IlTernary nIlTernary) return nIlTernary with { Ty = ty };
        if (e is IlCall nIlCall) return nIlCall with { Ty = ty };
        if (e is IlStaticField nIlStaticField) return nIlStaticField with { Ty = ty };
        if (e is IlStaticCall nIlStaticCall) return nIlStaticCall with { Ty = ty };
        if (e is IlHostCall nIlHostCall) return nIlHostCall with { Ty = ty };
        if (e is IlHostValue nIlHostValue) return nIlHostValue with { Ty = ty };
        if (e is IlDynCall nIlDynCall) return nIlDynCall with { Ty = ty };
        if (e is IlInvoke nIlInvoke) return nIlInvoke with { Ty = ty };
        if (e is IlNewObj nIlNewObj) return nIlNewObj with { Ty = ty };
        if (e is IlNewList nIlNewList) return nIlNewList with { Ty = ty };
        if (e is IlArrayOf nIlArrayOf) return nIlArrayOf with { Ty = ty };
        if (e is IlNewDict nIlNewDict) return nIlNewDict with { Ty = ty };
        if (e is IlNewRecord nIlNewRecord) return nIlNewRecord with { Ty = ty };
        if (e is IlNewArray nIlNewArray) return nIlNewArray with { Ty = ty };
        if (e is IlNewQueue nIlNewQueue) return nIlNewQueue with { Ty = ty };
        if (e is IlNewHashSet nIlNewHashSet) return nIlNewHashSet with { Ty = ty };
        if (e is IlNumericConvert nIlNumericConvert) return nIlNumericConvert with { Ty = ty };
        if (e is IlRefCast nIlRefCast) return nIlRefCast with { Ty = ty };
        if (e is IlIsType nIlIsType) return nIlIsType with { Ty = ty };
        if (e is IlIsPrimType nIlIsPrimType) return nIlIsPrimType with { Ty = ty };
        if (e is IlClosure nIlClosure) return nIlClosure with { Ty = ty };
        if (e is IlMethodGroup nIlMethodGroup) return nIlMethodGroup with { Ty = ty };
        if (e is IlUpcast nIlUpcast) return nIlUpcast with { Ty = ty };
        if (e is IlAs nIlAs) return nIlAs with { Ty = ty };
        if (e is IlStructCopy nIlStructCopy) return nIlStructCopy with { Ty = ty };
        if (e is IlNullableWrap nIlNullableWrap) return nIlNullableWrap with { Ty = ty };
        if (e is IlNullableHasValue nIlNullableHasValue) return nIlNullableHasValue with { Ty = ty };
        if (e is IlNullableValue nIlNullableValue) return nIlNullableValue with { Ty = ty };
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault) return nIlNullableGetOrDefault with { Ty = ty };
        if (e is IlLiftedBin nIlLiftedBin) return nIlLiftedBin with { Ty = ty };
        if (e is IlLiftedUn nIlLiftedUn) return nIlLiftedUn with { Ty = ty };
        if (e is IlCast nIlCast) return nIlCast with { Ty = ty };
        if (e is IlWith nIlWith) return nIlWith with { Ty = ty };
        return e;
    }

    // The expression with only its position replaced
    public static IlExpr WithOrigin(IlExpr e, IlPos? origin)
    {
        if (e is IlLit nIlLit) return nIlLit with { Origin = origin };
        if (e is IlVar nIlVar) return nIlVar with { Origin = origin };
        if (e is IlField nIlField) return nIlField with { Origin = origin };
        if (e is IlNonNull nIlNonNull) return nIlNonNull with { Origin = origin };
        if (e is IlIndex nIlIndex) return nIlIndex with { Origin = origin };
        if (e is IlLen nIlLen) return nIlLen with { Origin = origin };
        if (e is IlBin nIlBin) return nIlBin with { Origin = origin };
        if (e is IlUn nIlUn) return nIlUn with { Origin = origin };
        if (e is IlParen nIlParen) return nIlParen with { Origin = origin };
        if (e is IlTernary nIlTernary) return nIlTernary with { Origin = origin };
        if (e is IlCall nIlCall) return nIlCall with { Origin = origin };
        if (e is IlStaticField nIlStaticField) return nIlStaticField with { Origin = origin };
        if (e is IlStaticCall nIlStaticCall) return nIlStaticCall with { Origin = origin };
        if (e is IlHostCall nIlHostCall) return nIlHostCall with { Origin = origin };
        if (e is IlHostValue nIlHostValue) return nIlHostValue with { Origin = origin };
        if (e is IlDynCall nIlDynCall) return nIlDynCall with { Origin = origin };
        if (e is IlInvoke nIlInvoke) return nIlInvoke with { Origin = origin };
        if (e is IlNewObj nIlNewObj) return nIlNewObj with { Origin = origin };
        if (e is IlNewList nIlNewList) return nIlNewList with { Origin = origin };
        if (e is IlArrayOf nIlArrayOf) return nIlArrayOf with { Origin = origin };
        if (e is IlNewDict nIlNewDict) return nIlNewDict with { Origin = origin };
        if (e is IlNewRecord nIlNewRecord) return nIlNewRecord with { Origin = origin };
        if (e is IlNewArray nIlNewArray) return nIlNewArray with { Origin = origin };
        if (e is IlNewQueue nIlNewQueue) return nIlNewQueue with { Origin = origin };
        if (e is IlNewHashSet nIlNewHashSet) return nIlNewHashSet with { Origin = origin };
        if (e is IlNumericConvert nIlNumericConvert) return nIlNumericConvert with { Origin = origin };
        if (e is IlRefCast nIlRefCast) return nIlRefCast with { Origin = origin };
        if (e is IlIsType nIlIsType) return nIlIsType with { Origin = origin };
        if (e is IlIsPrimType nIlIsPrimType) return nIlIsPrimType with { Origin = origin };
        if (e is IlClosure nIlClosure) return nIlClosure with { Origin = origin };
        if (e is IlMethodGroup nIlMethodGroup) return nIlMethodGroup with { Origin = origin };
        if (e is IlUpcast nIlUpcast) return nIlUpcast with { Origin = origin };
        if (e is IlAs nIlAs) return nIlAs with { Origin = origin };
        if (e is IlStructCopy nIlStructCopy) return nIlStructCopy with { Origin = origin };
        if (e is IlNullableWrap nIlNullableWrap) return nIlNullableWrap with { Origin = origin };
        if (e is IlNullableHasValue nIlNullableHasValue) return nIlNullableHasValue with { Origin = origin };
        if (e is IlNullableValue nIlNullableValue) return nIlNullableValue with { Origin = origin };
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault) return nIlNullableGetOrDefault with { Origin = origin };
        if (e is IlLiftedBin nIlLiftedBin) return nIlLiftedBin with { Origin = origin };
        if (e is IlLiftedUn nIlLiftedUn) return nIlLiftedUn with { Origin = origin };
        if (e is IlCast nIlCast) return nIlCast with { Origin = origin };
        if (e is IlWith nIlWith) return nIlWith with { Origin = origin };
        return e;
    }

    // The statement with only its position replaced
    public static IlStat WithOrigin(IlStat s, IlPos? origin)
    {
        if (s is IlLocal nIlLocal) return nIlLocal with { Origin = origin };
        if (s is IlTemp nIlTemp) return nIlTemp with { Origin = origin };
        if (s is IlAssign nIlAssign) return nIlAssign with { Origin = origin };
        if (s is IlCallStat nIlCallStat) return nIlCallStat with { Origin = origin };
        if (s is IlIf nIlIf) return nIlIf with { Origin = origin };
        if (s is IlWhile nIlWhile) return nIlWhile with { Origin = origin };
        if (s is IlNumericFor nIlNumericFor) return nIlNumericFor with { Origin = origin };
        if (s is IlForeachList nIlForeachList) return nIlForeachList with { Origin = origin };
        if (s is IlForeachDict nIlForeachDict) return nIlForeachDict with { Origin = origin };
        if (s is IlForeachRunes nIlForeachRunes) return nIlForeachRunes with { Origin = origin };
        if (s is IlBreak nIlBreak) return nIlBreak with { Origin = origin };
        if (s is IlContinue nIlContinue) return nIlContinue with { Origin = origin };
        if (s is IlReturn nIlReturn) return nIlReturn with { Origin = origin };
        if (s is IlDo nIlDo) return nIlDo with { Origin = origin };
        if (s is IlLabeled nIlLabeled) return nIlLabeled with { Origin = origin };
        if (s is IlLeave nIlLeave) return nIlLeave with { Origin = origin };
        if (s is IlCallOut nIlCallOut) return nIlCallOut with { Origin = origin };
        return s;
    }

    // The child expressions of an expression, in the order of the record members (a pair gives its key and its value).
    // A closure gives none: its inside is a body of its own
    public static List<IlExpr> Children(IlExpr e)
    {
        var r = new List<IlExpr>();
        if (e is IlVar) return r;
        if (e is IlLit) return r;
        if (e is IlBin nIlBin)
        {
            var n = nIlBin;
            r.Add(n.L);
            r.Add(n.R);
            return r;
        }
        if (e is IlField nIlField)
        {
            var n = nIlField;
            r.Add(n.Recv);
            return r;
        }
        if (e is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            r.Add(n.E);
            return r;
        }
        if (e is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            r.Add(n.Recv);
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlCall nIlCall)
        {
            var n = nIlCall;
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlParen nIlParen)
        {
            var n = nIlParen;
            r.Add(n.E);
            return r;
        }
        if (e is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            r.Add(n.Recv);
            r.Add(n.Idx);
            return r;
        }
        if (e is IlLen nIlLen)
        {
            var n = nIlLen;
            r.Add(n.E);
            return r;
        }
        if (e is IlUn nIlUn)
        {
            var n = nIlUn;
            r.Add(n.E);
            return r;
        }
        if (e is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            r.Add(n.Cond);
            r.Add(n.T);
            r.Add(n.F);
            return r;
        }
        if (e is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            r.Add(n.Callee);
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlNewList nIlNewList)
        {
            var n = nIlNewList;
            foreach (var x in n.Items) r.Add(x);
            return r;
        }
        if (e is IlArrayOf nIlArrayOf)
        {
            var n = nIlArrayOf;
            foreach (var x in n.Items) r.Add(x);
            return r;
        }
        if (e is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
            foreach (var x in n.Pairs)
            {
                r.Add(x.Key);
                r.Add(x.Value);
            }
            return r;
        }
        if (e is IlNewRecord nIlNewRecord)
        {
            var n = nIlNewRecord;
            foreach (var x in n.Members) r.Add(x.Value);
            return r;
        }
        if (e is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            r.Add(n.Length);
            if (n.Default != null) r.Add(n.Default);
            return r;
        }
        if (e is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            r.Add(n.Value);
            return r;
        }
        if (e is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            r.Add(n.Value);
            return r;
        }
        if (e is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            r.Add(n.E);
            return r;
        }
        if (e is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            r.Add(n.E);
            return r;
        }
        if (e is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            r.Add(n.E);
            return r;
        }
        if (e is IlAs nIlAs)
        {
            var n = nIlAs;
            r.Add(n.E);
            return r;
        }
        if (e is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            r.Add(n.E);
            return r;
        }
        if (e is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            r.Add(n.E);
            return r;
        }
        if (e is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            r.Add(n.E);
            return r;
        }
        if (e is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            r.Add(n.E);
            return r;
        }
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            r.Add(n.E);
            r.Add(n.Default);
            return r;
        }
        if (e is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            r.Add(n.L);
            r.Add(n.R);
            return r;
        }
        if (e is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            r.Add(n.E);
            return r;
        }
        if (e is IlCast nIlCast)
        {
            var n = nIlCast;
            r.Add(n.E);
            return r;
        }
        if (e is IlWith nIlWith)
        {
            var n = nIlWith;
            r.Add(n.Src);
            foreach (var x in n.Overrides) r.Add(x.Value);
            return r;
        }
        return r;
    }
}
