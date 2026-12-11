// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

// Copies of a node with one thing replaced (the records are immutable)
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
        if (e is IlTable nIlTable) return nIlTable with { Ty = ty };
        if (e is IlNewArray nIlNewArray) return nIlNewArray with { Ty = ty };
        if (e is IlNewQueue nIlNewQueue) return nIlNewQueue with { Ty = ty };
        if (e is IlNewHashSet nIlNewHashSet) return nIlNewHashSet with { Ty = ty };
        if (e is IlNumericConvert nIlNumericConvert) return nIlNumericConvert with { Ty = ty };
        if (e is IlRefCast nIlRefCast) return nIlRefCast with { Ty = ty };
        if (e is IlIsType nIlIsType) return nIlIsType with { Ty = ty };
        if (e is IlIsPrimType nIlIsPrimType) return nIlIsPrimType with { Ty = ty };
        if (e is IlIife nIlIife) return nIlIife with { Ty = ty };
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
        if (e is IlStructDescriptor nIlStructDescriptor) return nIlStructDescriptor with { Ty = ty };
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
        if (e is IlTable nIlTable) return nIlTable with { Origin = origin };
        if (e is IlNewArray nIlNewArray) return nIlNewArray with { Origin = origin };
        if (e is IlNewQueue nIlNewQueue) return nIlNewQueue with { Origin = origin };
        if (e is IlNewHashSet nIlNewHashSet) return nIlNewHashSet with { Origin = origin };
        if (e is IlNumericConvert nIlNumericConvert) return nIlNumericConvert with { Origin = origin };
        if (e is IlRefCast nIlRefCast) return nIlRefCast with { Origin = origin };
        if (e is IlIsType nIlIsType) return nIlIsType with { Origin = origin };
        if (e is IlIsPrimType nIlIsPrimType) return nIlIsPrimType with { Origin = origin };
        if (e is IlIife nIlIife) return nIlIife with { Origin = origin };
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
        if (e is IlStructDescriptor nIlStructDescriptor) return nIlStructDescriptor with { Origin = origin };
        if (e is IlWith nIlWith) return nIlWith with { Origin = origin };
        return e;
    }

    // The statement with only its position replaced
    public static IlStat WithOrigin(IlStat s, IlPos? origin)
    {
        if (s is IlLocal nIlLocal) return nIlLocal with { Origin = origin };
        if (s is IlAssign nIlAssign) return nIlAssign with { Origin = origin };
        if (s is IlCallStat nIlCallStat) return nIlCallStat with { Origin = origin };
        if (s is IlIf nIlIf) return nIlIf with { Origin = origin };
        if (s is IlWhile nIlWhile) return nIlWhile with { Origin = origin };
        if (s is IlRepeat nIlRepeat) return nIlRepeat with { Origin = origin };
        if (s is IlNumericFor nIlNumericFor) return nIlNumericFor with { Origin = origin };
        if (s is IlForeachList nIlForeachList) return nIlForeachList with { Origin = origin };
        if (s is IlForeachDict nIlForeachDict) return nIlForeachDict with { Origin = origin };
        if (s is IlForeachRunes nIlForeachRunes) return nIlForeachRunes with { Origin = origin };
        if (s is IlBreak nIlBreak) return nIlBreak with { Origin = origin };
        if (s is IlContinue nIlContinue) return nIlContinue with { Origin = origin };
        if (s is IlReturn nIlReturn) return nIlReturn with { Origin = origin };
        if (s is IlDo nIlDo) return nIlDo with { Origin = origin };
        if (s is IlBreakScope nIlBreakScope) return nIlBreakScope with { Origin = origin };
        if (s is IlMultiAssign nIlMultiAssign) return nIlMultiAssign with { Origin = origin };
        return s;
    }

    // The child expressions of an expression, in the order of the record members (a table entry gives its key, if any, and its value).
    // An expression that holds statements (an IIFE, a closure) gives none: its inside is not a list of expressions
    public static List<IlExpr> Children(IlExpr e)
    {
        var r = new List<IlExpr>();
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
        if (e is IlBin nIlBin)
        {
            var n = nIlBin;
            r.Add(n.L);
            r.Add(n.R);
            return r;
        }
        if (e is IlUn nIlUn)
        {
            var n = nIlUn;
            r.Add(n.E);
            return r;
        }
        if (e is IlParen nIlParen)
        {
            var n = nIlParen;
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
        if (e is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            r.Add(n.Recv);
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            foreach (var x in n.Args) r.Add(x);
            return r;
        }
        if (e is IlTable nIlTable)
        {
            var n = nIlTable;
            foreach (var x in n.Entries)
            {
                if (x.Key != null) r.Add(x.Key);
                r.Add(x.Value);
            }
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
        if (e is IlStructDescriptor nIlStructDescriptor)
        {
            var n = nIlStructDescriptor;
            foreach (var x in n.NewArgs) r.Add(x);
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

    // The expression with its child expressions replaced by k (as many and in the same order as Children gives)
    public static IlExpr WithChildren(IlExpr e, List<IlExpr> k)
    {
        if (e is IlField nIlField)
        {
            var n = nIlField;
            int at = 0;
            var cRecv = k[at];
            at++;
            return n with { Recv = cRecv };
        }
        if (e is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            int at = 0;
            var cRecv = k[at];
            at++;
            var cIdx = k[at];
            at++;
            return n with { Recv = cRecv, Idx = cIdx };
        }
        if (e is IlLen nIlLen)
        {
            var n = nIlLen;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlBin nIlBin)
        {
            var n = nIlBin;
            int at = 0;
            var cL = k[at];
            at++;
            var cR = k[at];
            at++;
            return n with { L = cL, R = cR };
        }
        if (e is IlUn nIlUn)
        {
            var n = nIlUn;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlParen nIlParen)
        {
            var n = nIlParen;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            int at = 0;
            var cCond = k[at];
            at++;
            var cT = k[at];
            at++;
            var cF = k[at];
            at++;
            return n with { Cond = cCond, T = cT, F = cF };
        }
        if (e is IlCall nIlCall)
        {
            var n = nIlCall;
            int at = 0;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Args = cArgs };
        }
        if (e is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            int at = 0;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Args = cArgs };
        }
        if (e is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            int at = 0;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Args = cArgs };
        }
        if (e is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            int at = 0;
            var cCallee = k[at];
            at++;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Callee = cCallee, Args = cArgs };
        }
        if (e is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            int at = 0;
            var cRecv = k[at];
            at++;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Recv = cRecv, Args = cArgs };
        }
        if (e is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            int at = 0;
            var cArgs = new List<IlExpr>();
            for (int i = 0; i < n.Args.Count; i++)
            {
                cArgs.Add(k[at]);
                at++;
            }
            return n with { Args = cArgs };
        }
        if (e is IlTable nIlTable)
        {
            var n = nIlTable;
            int at = 0;
            var cEntries = new List<IlTableEntry>();
            foreach (var x in n.Entries)
            {
                IlExpr? key = null;
                if (x.Key != null)
                {
                    key = k[at];
                    at++;
                }
                cEntries.Add(x with { Key = key, Value = k[at] });
                at++;
            }
            return n with { Entries = cEntries };
        }
        if (e is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            int at = 0;
            var cLength = k[at];
            at++;
            IlExpr? cDefault = null;
            if (n.Default != null)
            {
                cDefault = k[at];
                at++;
            }
            return n with { Length = cLength, Default = cDefault };
        }
        if (e is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            int at = 0;
            var cValue = k[at];
            at++;
            return n with { Value = cValue };
        }
        if (e is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            int at = 0;
            var cValue = k[at];
            at++;
            return n with { Value = cValue };
        }
        if (e is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlAs nIlAs)
        {
            var n = nIlAs;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            int at = 0;
            var cE = k[at];
            at++;
            var cDefault = k[at];
            at++;
            return n with { E = cE, Default = cDefault };
        }
        if (e is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            int at = 0;
            var cL = k[at];
            at++;
            var cR = k[at];
            at++;
            return n with { L = cL, R = cR };
        }
        if (e is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlCast nIlCast)
        {
            var n = nIlCast;
            int at = 0;
            var cE = k[at];
            at++;
            return n with { E = cE };
        }
        if (e is IlStructDescriptor nIlStructDescriptor)
        {
            var n = nIlStructDescriptor;
            int at = 0;
            var cNewArgs = new List<IlExpr>();
            for (int i = 0; i < n.NewArgs.Count; i++)
            {
                cNewArgs.Add(k[at]);
                at++;
            }
            return n with { NewArgs = cNewArgs };
        }
        if (e is IlWith nIlWith)
        {
            var n = nIlWith;
            int at = 0;
            var cSrc = k[at];
            at++;
            var cOverrides = new List<IlOverride>();
            foreach (var x in n.Overrides)
            {
                cOverrides.Add(x with { Value = k[at] });
                at++;
            }
            return n with { Src = cSrc, Overrides = cOverrides };
        }
        return e;
    }

    // The expression with each child expression replaced by m.Expr of it and each list of statements by m.Stats of it.
    // Unlike WithChildren, this reaches into an expression that holds statements (an IIFE, a closure).
    // When m changed nothing (m.Changes() did not grow), this is e itself: a tree that stays the same is not copied
    public static IlExpr MapChildren(IlExpr e, IlMap m)
    {
        if (e is IlField nIlField)
        {
            var n = nIlField;
            int before = m.Changes();
            var cRecv = m.Expr(n.Recv);
            if (m.Changes() == before) return n;
            return n with { Recv = cRecv };
        }
        if (e is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            int before = m.Changes();
            var cRecv = m.Expr(n.Recv);
            var cIdx = m.Expr(n.Idx);
            if (m.Changes() == before) return n;
            return n with { Recv = cRecv, Idx = cIdx };
        }
        if (e is IlLen nIlLen)
        {
            var n = nIlLen;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlBin nIlBin)
        {
            var n = nIlBin;
            int before = m.Changes();
            var cL = m.Expr(n.L);
            var cR = m.Expr(n.R);
            if (m.Changes() == before) return n;
            return n with { L = cL, R = cR };
        }
        if (e is IlUn nIlUn)
        {
            var n = nIlUn;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlParen nIlParen)
        {
            var n = nIlParen;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            int before = m.Changes();
            var cCond = m.Expr(n.Cond);
            var cT = m.Expr(n.T);
            var cF = m.Expr(n.F);
            if (m.Changes() == before) return n;
            return n with { Cond = cCond, T = cT, F = cF };
        }
        if (e is IlCall nIlCall)
        {
            var n = nIlCall;
            int before = m.Changes();
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Args = cArgs };
        }
        if (e is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            int before = m.Changes();
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Args = cArgs };
        }
        if (e is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            int before = m.Changes();
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Args = cArgs };
        }
        if (e is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            int before = m.Changes();
            var cCallee = m.Expr(n.Callee);
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Callee = cCallee, Args = cArgs };
        }
        if (e is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            int before = m.Changes();
            var cRecv = m.Expr(n.Recv);
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Recv = cRecv, Args = cArgs };
        }
        if (e is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            int before = m.Changes();
            var cArgs = MapList(n.Args, m);
            if (m.Changes() == before) return n;
            return n with { Args = cArgs };
        }
        if (e is IlTable nIlTable)
        {
            var n = nIlTable;
            int before = m.Changes();
            var cEntries = new List<IlTableEntry>();
            foreach (var x in n.Entries)
            {
                var key = x.Key != null ? m.Expr(x.Key) : null;
                cEntries.Add(x with { Key = key, Value = m.Expr(x.Value) });
            }
            if (m.Changes() == before) return n;
            return n with { Entries = cEntries };
        }
        if (e is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            int before = m.Changes();
            var cLength = m.Expr(n.Length);
            var cDefault = n.Default != null ? m.Expr(n.Default) : null;
            if (m.Changes() == before) return n;
            return n with { Length = cLength, Default = cDefault };
        }
        if (e is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            int before = m.Changes();
            var cValue = m.Expr(n.Value);
            if (m.Changes() == before) return n;
            return n with { Value = cValue };
        }
        if (e is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            int before = m.Changes();
            var cValue = m.Expr(n.Value);
            if (m.Changes() == before) return n;
            return n with { Value = cValue };
        }
        if (e is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlIife nIlIife)
        {
            var n = nIlIife;
            int before = m.Changes();
            var cStats = m.Stats(n.Stats);
            if (m.Changes() == before) return n;
            return n with { Stats = cStats };
        }
        if (e is IlClosure nIlClosure)
        {
            var n = nIlClosure;
            int before = m.Changes();
            var cBody = n.Body != null ? MapBlock(n.Body, m) : null;
            var cExprBody = n.ExprBody != null ? m.Expr(n.ExprBody) : null;
            if (m.Changes() == before) return n;
            return n with { Body = cBody, ExprBody = cExprBody };
        }
        if (e is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlAs nIlAs)
        {
            var n = nIlAs;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            var cDefault = m.Expr(n.Default);
            if (m.Changes() == before) return n;
            return n with { E = cE, Default = cDefault };
        }
        if (e is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            int before = m.Changes();
            var cL = m.Expr(n.L);
            var cR = m.Expr(n.R);
            if (m.Changes() == before) return n;
            return n with { L = cL, R = cR };
        }
        if (e is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlCast nIlCast)
        {
            var n = nIlCast;
            int before = m.Changes();
            var cE = m.Expr(n.E);
            if (m.Changes() == before) return n;
            return n with { E = cE };
        }
        if (e is IlStructDescriptor nIlStructDescriptor)
        {
            var n = nIlStructDescriptor;
            int before = m.Changes();
            var cNewArgs = MapList(n.NewArgs, m);
            if (m.Changes() == before) return n;
            return n with { NewArgs = cNewArgs };
        }
        if (e is IlWith nIlWith)
        {
            var n = nIlWith;
            int before = m.Changes();
            var cSrc = m.Expr(n.Src);
            var cOverrides = new List<IlOverride>();
            foreach (var x in n.Overrides) cOverrides.Add(x with { Value = m.Expr(x.Value) });
            if (m.Changes() == before) return n;
            return n with { Src = cSrc, Overrides = cOverrides };
        }
        return e;
    }

    // The statement with each child expression replaced by m.Expr of it and each list of statements by m.Stats of it
    public static IlStat MapChildren(IlStat s, IlMap m)
    {
        if (s is IlLocal nIlLocal)
        {
            var n = nIlLocal;
            int before = m.Changes();
            var cInit = n.Init != null ? m.Expr(n.Init) : null;
            if (m.Changes() == before) return n;
            return n with { Init = cInit };
        }
        if (s is IlAssign nIlAssign)
        {
            var n = nIlAssign;
            int before = m.Changes();
            var cTarget = m.Expr(n.Target);
            var cValue = m.Expr(n.Value);
            if (m.Changes() == before) return n;
            return n with { Target = cTarget, Value = cValue };
        }
        if (s is IlCallStat nIlCallStat)
        {
            var n = nIlCallStat;
            int before = m.Changes();
            var cCall = m.Expr(n.Call);
            if (m.Changes() == before) return n;
            return n with { Call = cCall };
        }
        if (s is IlIf nIlIf)
        {
            var n = nIlIf;
            int before = m.Changes();
            var cArms = new List<IlArm>();
            foreach (var x in n.Arms)
            {
                var cond = m.Expr(x.Cond);
                cArms.Add(new IlArm(cond, MapBlock(x.Body, m)));
            }
            var cElse = n.Else != null ? MapBlock(n.Else, m) : null;
            if (m.Changes() == before) return n;
            return n with { Arms = cArms, Else = cElse };
        }
        if (s is IlWhile nIlWhile)
        {
            var n = nIlWhile;
            int before = m.Changes();
            var cCond = m.Expr(n.Cond);
            var cBody = MapBlock(n.Body, m);
            var cTrailer = n.Trailer != null ? MapBlock(n.Trailer, m) : null;
            if (m.Changes() == before) return n;
            return n with { Cond = cCond, Body = cBody, Trailer = cTrailer };
        }
        if (s is IlRepeat nIlRepeat)
        {
            var n = nIlRepeat;
            int before = m.Changes();
            var cBody = MapBlock(n.Body, m);
            var cCond = m.Expr(n.Cond);
            if (m.Changes() == before) return n;
            return n with { Body = cBody, Cond = cCond };
        }
        if (s is IlNumericFor nIlNumericFor)
        {
            var n = nIlNumericFor;
            int before = m.Changes();
            var cStart = m.Expr(n.Start);
            var cLimit = m.Expr(n.Limit);
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Start = cStart, Limit = cLimit, Body = cBody };
        }
        if (s is IlForeachList nIlForeachList)
        {
            var n = nIlForeachList;
            int before = m.Changes();
            var cColl = m.Expr(n.Coll);
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Coll = cColl, Body = cBody };
        }
        if (s is IlForeachDict nIlForeachDict)
        {
            var n = nIlForeachDict;
            int before = m.Changes();
            var cColl = m.Expr(n.Coll);
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Coll = cColl, Body = cBody };
        }
        if (s is IlForeachRunes nIlForeachRunes)
        {
            var n = nIlForeachRunes;
            int before = m.Changes();
            var cStr = m.Expr(n.Str);
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Str = cStr, Body = cBody };
        }
        if (s is IlReturn nIlReturn)
        {
            var n = nIlReturn;
            int before = m.Changes();
            var cValue = n.Value != null ? m.Expr(n.Value) : null;
            if (m.Changes() == before) return n;
            return n with { Value = cValue };
        }
        if (s is IlDo nIlDo)
        {
            var n = nIlDo;
            int before = m.Changes();
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Body = cBody };
        }
        if (s is IlBreakScope nIlBreakScope)
        {
            var n = nIlBreakScope;
            int before = m.Changes();
            var cBody = MapBlock(n.Body, m);
            if (m.Changes() == before) return n;
            return n with { Body = cBody };
        }
        if (s is IlMultiAssign nIlMultiAssign)
        {
            var n = nIlMultiAssign;
            int before = m.Changes();
            var cTargets = MapList(n.Targets, m);
            var cValues = MapList(n.Values, m);
            if (m.Changes() == before) return n;
            return n with { Targets = cTargets, Values = cValues };
        }
        return s;
    }

    public static IlBlock MapBlock(IlBlock b, IlMap m)
    {
        int before = m.Changes();
        var stats = m.Stats(b.Stats);
        return m.Changes() == before ? b : new IlBlock(stats);
    }

    // The list with each expression replaced by m.Expr of it; the list itself when m changed none
    public static List<IlExpr> MapList(List<IlExpr> list, IlMap m)
    {
        List<IlExpr>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            int before = m.Changes();
            var x = m.Expr(list[i]);
            if (r == null && m.Changes() != before)
            {
                r = new List<IlExpr>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            if (r != null) r.Add(x);
        }
        return r != null ? r : list;
    }
}

// What MapChildren puts in place of the children of a node
public interface IlMap
{
    IlExpr Expr(IlExpr e);
    List<IlStat> Stats(List<IlStat> stats);
    // A count that grows every time Expr or Stats gives something other than what it was given
    int Changes();
}
