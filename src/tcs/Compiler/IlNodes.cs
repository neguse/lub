// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

/// <summary>Child lists (Children) and diagnostic text (Dump) of IL nodes. Members follow the record declaration order (excluding Origin).
/// Dump is used as the fingerprint of a lambda body (the key that maps live closures to the new version on reload).</summary>
public static class IlNodes
{
    /// <summary>Children of a node (IL expressions and statements, IlBlock). For an if arm, the condition and the body; for a pair, the key and the value; for a member that is set, the value.</summary>
    public static List<object> Children(object node)
    {
        var r = new List<object>();
        if (node is IlVar nIlVar)
        {
            var n = nIlVar;
        }
        else if (node is IlLit nIlLit)
        {
            var n = nIlLit;
        }
        else if (node is IlBin nIlBin)
        {
            var n = nIlBin;
            if (n.L != null) r.Add(n.L);
            if (n.R != null) r.Add(n.R);
        }
        else if (node is IlField nIlField)
        {
            var n = nIlField;
            if (n.Recv != null) r.Add(n.Recv);
        }
        else if (node is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlBlock nIlBlock)
        {
            var n = nIlBlock;
            foreach (var x in n.Stats) r.Add(x);
        }
        else if (node is IlLocal nIlLocal)
        {
            var n = nIlLocal;
            if (n.Init != null) r.Add(n.Init);
        }
        else if (node is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            if (n.Recv != null) r.Add(n.Recv);
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlCall nIlCall)
        {
            var n = nIlCall;
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlReturn nIlReturn)
        {
            var n = nIlReturn;
            if (n.Value != null) r.Add(n.Value);
        }
        else if (node is IlIf nIlIf)
        {
            var n = nIlIf;
            foreach (var x in n.Arms)
            {
                r.Add(x.Cond);
                r.Add(x.Body);
            }
            if (n.Else != null) r.Add(n.Else);
        }
        else if (node is IlAssign nIlAssign)
        {
            var n = nIlAssign;
            if (n.Target != null) r.Add(n.Target);
            if (n.Value != null) r.Add(n.Value);
        }
        else if (node is IlCallStat nIlCallStat)
        {
            var n = nIlCallStat;
            if (n.Call != null) r.Add(n.Call);
        }
        else if (node is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlParen nIlParen)
        {
            var n = nIlParen;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            if (n.Recv != null) r.Add(n.Recv);
            if (n.Idx != null) r.Add(n.Idx);
        }
        else if (node is IlLen nIlLen)
        {
            var n = nIlLen;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlUn nIlUn)
        {
            var n = nIlUn;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            if (n.Cond != null) r.Add(n.Cond);
            if (n.T != null) r.Add(n.T);
            if (n.F != null) r.Add(n.F);
        }
        else if (node is IlStaticField nIlStaticField)
        {
            var n = nIlStaticField;
        }
        else if (node is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlHostValue nIlHostValue)
        {
            var n = nIlHostValue;
        }
        else if (node is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            if (n.Callee != null) r.Add(n.Callee);
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            foreach (var x in n.Args) r.Add(x);
        }
        else if (node is IlNewList nIlNewList)
        {
            var n = nIlNewList;
            foreach (var x in n.Items) r.Add(x);
        }
        else if (node is IlArrayOf nIlArrayOf)
        {
            var n = nIlArrayOf;
            foreach (var x in n.Items) r.Add(x);
        }
        else if (node is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
            foreach (var x in n.Pairs)
            {
                r.Add(x.Key);
                r.Add(x.Value);
            }
        }
        else if (node is IlNewRecord nIlNewRecord)
        {
            var n = nIlNewRecord;
            foreach (var x in n.Members) r.Add(x.Value);
        }
        else if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            if (n.Length != null) r.Add(n.Length);
            if (n.Default != null) r.Add(n.Default);
        }
        else if (node is IlNewQueue nIlNewQueue)
        {
            var n = nIlNewQueue;
        }
        else if (node is IlNewHashSet nIlNewHashSet)
        {
            var n = nIlNewHashSet;
        }
        else if (node is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            if (n.Value != null) r.Add(n.Value);
        }
        else if (node is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            if (n.Value != null) r.Add(n.Value);
        }
        else if (node is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlClosure nIlClosure)
        {
            var n = nIlClosure;
            if (n.Body != null) r.Add(n.Body);
            if (n.ExprBody != null) r.Add(n.ExprBody);
        }
        else if (node is IlMethodGroup nIlMethodGroup)
        {
            var n = nIlMethodGroup;
        }
        else if (node is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlAs nIlAs)
        {
            var n = nIlAs;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            if (n.E != null) r.Add(n.E);
            if (n.Default != null) r.Add(n.Default);
        }
        else if (node is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            if (n.L != null) r.Add(n.L);
            if (n.R != null) r.Add(n.R);
        }
        else if (node is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlCast nIlCast)
        {
            var n = nIlCast;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlWith nIlWith)
        {
            var n = nIlWith;
            if (n.Src != null) r.Add(n.Src);
            foreach (var x in n.Overrides) r.Add(x.Value);
        }
        else if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            if (n.Init != null) r.Add(n.Init);
        }
        else if (node is IlWhile nIlWhile)
        {
            var n = nIlWhile;
            if (n.Cond != null) r.Add(n.Cond);
            if (n.Body != null) r.Add(n.Body);
            if (n.Trailer != null) r.Add(n.Trailer);
        }
        else if (node is IlNumericFor nIlNumericFor)
        {
            var n = nIlNumericFor;
            if (n.Start != null) r.Add(n.Start);
            if (n.Limit != null) r.Add(n.Limit);
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlForeachList nIlForeachList)
        {
            var n = nIlForeachList;
            if (n.Coll != null) r.Add(n.Coll);
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlForeachDict nIlForeachDict)
        {
            var n = nIlForeachDict;
            if (n.Coll != null) r.Add(n.Coll);
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlForeachRunes nIlForeachRunes)
        {
            var n = nIlForeachRunes;
            if (n.Str != null) r.Add(n.Str);
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlBreak nIlBreak)
        {
            var n = nIlBreak;
        }
        else if (node is IlContinue nIlContinue)
        {
            var n = nIlContinue;
        }
        else if (node is IlDo nIlDo)
        {
            var n = nIlDo;
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlLabeled nIlLabeled)
        {
            var n = nIlLabeled;
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlLeave nIlLeave)
        {
            var n = nIlLeave;
        }
        else if (node is IlCallOut nIlCallOut)
        {
            var n = nIlCallOut;
            foreach (var x in n.Targets) r.Add(x);
            if (n.Call != null) r.Add(n.Call);
        }
        return r;
    }

    /// <summary>Gives each child of a node to f, in the order of Children. A walk of every node uses this: it makes no list for a node.</summary>
    public static void Each(object node, System.Action<object> f)
    {
        if (node is IlVar)
        {
        }
        else if (node is IlLit)
        {
        }
        else if (node is IlBin nIlBin)
        {
            var n = nIlBin;
            if (n.L != null) f(n.L);
            if (n.R != null) f(n.R);
        }
        else if (node is IlField nIlField)
        {
            var n = nIlField;
            if (n.Recv != null) f(n.Recv);
        }
        else if (node is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            if (n.E != null) f(n.E);
        }
        else if (node is IlBlock nIlBlock)
        {
            var n = nIlBlock;
            foreach (var x in n.Stats) f(x);
        }
        else if (node is IlLocal nIlLocal)
        {
            var n = nIlLocal;
            if (n.Init != null) f(n.Init);
        }
        else if (node is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            if (n.Recv != null) f(n.Recv);
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlCall nIlCall)
        {
            var n = nIlCall;
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlReturn nIlReturn)
        {
            var n = nIlReturn;
            if (n.Value != null) f(n.Value);
        }
        else if (node is IlIf nIlIf)
        {
            var n = nIlIf;
            foreach (var x in n.Arms)
            {
                f(x.Cond);
                f(x.Body);
            }
            if (n.Else != null) f(n.Else);
        }
        else if (node is IlAssign nIlAssign)
        {
            var n = nIlAssign;
            if (n.Target != null) f(n.Target);
            if (n.Value != null) f(n.Value);
        }
        else if (node is IlCallStat nIlCallStat)
        {
            var n = nIlCallStat;
            if (n.Call != null) f(n.Call);
        }
        else if (node is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlParen nIlParen)
        {
            var n = nIlParen;
            if (n.E != null) f(n.E);
        }
        else if (node is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            if (n.Recv != null) f(n.Recv);
            if (n.Idx != null) f(n.Idx);
        }
        else if (node is IlLen nIlLen)
        {
            var n = nIlLen;
            if (n.E != null) f(n.E);
        }
        else if (node is IlUn nIlUn)
        {
            var n = nIlUn;
            if (n.E != null) f(n.E);
        }
        else if (node is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            if (n.Cond != null) f(n.Cond);
            if (n.T != null) f(n.T);
            if (n.F != null) f(n.F);
        }
        else if (node is IlStaticField)
        {
        }
        else if (node is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlHostValue)
        {
        }
        else if (node is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            if (n.Callee != null) f(n.Callee);
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            foreach (var x in n.Args) f(x);
        }
        else if (node is IlNewList nIlNewList)
        {
            var n = nIlNewList;
            foreach (var x in n.Items) f(x);
        }
        else if (node is IlArrayOf nIlArrayOf)
        {
            var n = nIlArrayOf;
            foreach (var x in n.Items) f(x);
        }
        else if (node is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
            foreach (var x in n.Pairs)
            {
                f(x.Key);
                f(x.Value);
            }
        }
        else if (node is IlNewRecord nIlNewRecord)
        {
            var n = nIlNewRecord;
            foreach (var x in n.Members) f(x.Value);
        }
        else if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            if (n.Length != null) f(n.Length);
            if (n.Default != null) f(n.Default);
        }
        else if (node is IlNewQueue)
        {
        }
        else if (node is IlNewHashSet)
        {
        }
        else if (node is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            if (n.Value != null) f(n.Value);
        }
        else if (node is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            if (n.Value != null) f(n.Value);
        }
        else if (node is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            if (n.E != null) f(n.E);
        }
        else if (node is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            if (n.E != null) f(n.E);
        }
        else if (node is IlClosure nIlClosure)
        {
            var n = nIlClosure;
            if (n.Body != null) f(n.Body);
            if (n.ExprBody != null) f(n.ExprBody);
        }
        else if (node is IlMethodGroup)
        {
        }
        else if (node is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            if (n.E != null) f(n.E);
        }
        else if (node is IlAs nIlAs)
        {
            var n = nIlAs;
            if (n.E != null) f(n.E);
        }
        else if (node is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            if (n.E != null) f(n.E);
        }
        else if (node is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            if (n.E != null) f(n.E);
        }
        else if (node is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            if (n.E != null) f(n.E);
        }
        else if (node is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            if (n.E != null) f(n.E);
        }
        else if (node is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            if (n.E != null) f(n.E);
            if (n.Default != null) f(n.Default);
        }
        else if (node is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            if (n.L != null) f(n.L);
            if (n.R != null) f(n.R);
        }
        else if (node is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            if (n.E != null) f(n.E);
        }
        else if (node is IlCast nIlCast)
        {
            var n = nIlCast;
            if (n.E != null) f(n.E);
        }
        else if (node is IlWith nIlWith)
        {
            var n = nIlWith;
            if (n.Src != null) f(n.Src);
            foreach (var x in n.Overrides) f(x.Value);
        }
        else if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            if (n.Init != null) f(n.Init);
        }
        else if (node is IlWhile nIlWhile)
        {
            var n = nIlWhile;
            if (n.Cond != null) f(n.Cond);
            if (n.Body != null) f(n.Body);
            if (n.Trailer != null) f(n.Trailer);
        }
        else if (node is IlNumericFor nIlNumericFor)
        {
            var n = nIlNumericFor;
            if (n.Start != null) f(n.Start);
            if (n.Limit != null) f(n.Limit);
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlForeachList nIlForeachList)
        {
            var n = nIlForeachList;
            if (n.Coll != null) f(n.Coll);
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlForeachDict nIlForeachDict)
        {
            var n = nIlForeachDict;
            if (n.Coll != null) f(n.Coll);
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlForeachRunes nIlForeachRunes)
        {
            var n = nIlForeachRunes;
            if (n.Str != null) f(n.Str);
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlBreak)
        {
        }
        else if (node is IlContinue)
        {
        }
        else if (node is IlDo nIlDo)
        {
            var n = nIlDo;
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlLabeled nIlLabeled)
        {
            var n = nIlLabeled;
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlLeave)
        {
        }
        else if (node is IlCallOut nIlCallOut)
        {
            var n = nIlCallOut;
            foreach (var x in n.Targets) f(x);
            if (n.Call != null) f(n.Call);
        }
    }

    /// <summary>The record name of a node (GetType().Name in C#).</summary>
    public static string Name(object node)
    {
        if (node is IlLit) return "IlLit";
        if (node is IlVar) return "IlVar";
        if (node is IlField) return "IlField";
        if (node is IlNonNull) return "IlNonNull";
        if (node is IlIndex) return "IlIndex";
        if (node is IlLen) return "IlLen";
        if (node is IlBin) return "IlBin";
        if (node is IlUn) return "IlUn";
        if (node is IlParen) return "IlParen";
        if (node is IlTernary) return "IlTernary";
        if (node is IlCall) return "IlCall";
        if (node is IlStaticField) return "IlStaticField";
        if (node is IlStaticCall) return "IlStaticCall";
        if (node is IlHostCall) return "IlHostCall";
        if (node is IlHostValue) return "IlHostValue";
        if (node is IlDynCall) return "IlDynCall";
        if (node is IlInvoke) return "IlInvoke";
        if (node is IlNewObj) return "IlNewObj";
        if (node is IlNewList) return "IlNewList";
        if (node is IlArrayOf) return "IlArrayOf";
        if (node is IlPair) return "IlPair";
        if (node is IlNewDict) return "IlNewDict";
        if (node is IlNewRecord) return "IlNewRecord";
        if (node is IlNewArray) return "IlNewArray";
        if (node is IlNewQueue) return "IlNewQueue";
        if (node is IlNewHashSet) return "IlNewHashSet";
        if (node is IlNumericConvert) return "IlNumericConvert";
        if (node is IlRefCast) return "IlRefCast";
        if (node is IlIsType) return "IlIsType";
        if (node is IlIsPrimType) return "IlIsPrimType";
        if (node is IlClosure) return "IlClosure";
        if (node is IlMethodGroup) return "IlMethodGroup";
        if (node is IlUpcast) return "IlUpcast";
        if (node is IlAs) return "IlAs";
        if (node is IlStructCopy) return "IlStructCopy";
        if (node is IlNullableWrap) return "IlNullableWrap";
        if (node is IlNullableHasValue) return "IlNullableHasValue";
        if (node is IlNullableValue) return "IlNullableValue";
        if (node is IlNullableGetOrDefault) return "IlNullableGetOrDefault";
        if (node is IlLiftedBin) return "IlLiftedBin";
        if (node is IlLiftedUn) return "IlLiftedUn";
        if (node is IlCast) return "IlCast";
        if (node is IlOverride) return "IlOverride";
        if (node is IlWith) return "IlWith";
        if (node is IlBlock) return "IlBlock";
        if (node is IlLocal) return "IlLocal";
        if (node is IlTemp) return "IlTemp";
        if (node is IlAssign) return "IlAssign";
        if (node is IlCallStat) return "IlCallStat";
        if (node is IlArm) return "IlArm";
        if (node is IlIf) return "IlIf";
        if (node is IlWhile) return "IlWhile";
        if (node is IlNumericFor) return "IlNumericFor";
        if (node is IlForeachList) return "IlForeachList";
        if (node is IlForeachDict) return "IlForeachDict";
        if (node is IlForeachRunes) return "IlForeachRunes";
        if (node is IlBreak) return "IlBreak";
        if (node is IlContinue) return "IlContinue";
        if (node is IlReturn) return "IlReturn";
        if (node is IlDo) return "IlDo";
        if (node is IlLabeled) return "IlLabeled";
        if (node is IlLeave) return "IlLeave";
        if (node is IlCallOut) return "IlCallOut";
        return "?";
    }

    public static string Dump(object? node)
    {
        if (node == null) return "null";
        if (node is IlLit nIlLit)
        {
            var n = nIlLit;
            return "IlLit(" + IlLitKindName(n.Kind) + ", " + IlLiterals.Display(n) + ")";
        }
        if (node is IlVar nIlVar)
        {
            var n = nIlVar;
            return "IlVar(" + Str(n.Name) + ")";
        }
        if (node is IlField nIlField)
        {
            var n = nIlField;
            return "IlField(" + Dump(n.Recv) + ", " + Str(n.Field.Name) + ")";
        }
        if (node is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            return "IlNonNull(" + Dump(n.E) + ")";
        }
        if (node is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            return "IlIndex(" + Dump(n.Recv) + ", " + Dump(n.Idx) + ", " + (n.PlusOne ? "True" : "False") + ", " + (n.Unchecked ? "True" : "False") + ")";
        }
        if (node is IlLen nIlLen)
        {
            var n = nIlLen;
            return "IlLen(" + Dump(n.E) + ")";
        }
        if (node is IlBin nIlBin)
        {
            var n = nIlBin;
            return "IlBin(" + IlBinOpName(n.Op) + ", " + Dump(n.L) + ", " + Dump(n.R) + ")";
        }
        if (node is IlUn nIlUn)
        {
            var n = nIlUn;
            return "IlUn(" + IlUnOpName(n.Op) + ", " + Dump(n.E) + ")";
        }
        if (node is IlParen nIlParen)
        {
            var n = nIlParen;
            return "IlParen(" + Dump(n.E) + ")";
        }
        if (node is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            return "IlTernary(" + Dump(n.Cond) + ", " + Dump(n.T) + ", " + Dump(n.F) + ")";
        }
        if (node is IlCall nIlCall)
        {
            var n = nIlCall;
            return "IlCall(" + Str(n.Callee) + ", " + Nodes(n.Args) + ")";
        }
        if (node is IlStaticField nIlStaticField)
        {
            var n = nIlStaticField;
            return "IlStaticField(" + Str(n.Field.Owner) + ", " + Str(n.Field.Name) + ")";
        }
        if (node is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            return "IlStaticCall(" + Str(n.Callee.Owner) + ", " + Str(n.Callee.Name) + ", " + Nodes(n.Args) + ")";
        }
        if (node is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            return "IlHostCall(" + Str(n.Callee.Full) + ", " + Nodes(n.Args) + ")";
        }
        if (node is IlHostValue nIlHostValue)
        {
            var n = nIlHostValue;
            return "IlHostValue(" + Str(n.Value.Full) + ")";
        }
        if (node is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            return "IlDynCall(" + Dump(n.Callee) + ", " + Nodes(n.Args) + ")";
        }
        if (node is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            return "IlInvoke(" + Dump(n.Recv) + ", " + Str(n.Method.Name) + ", " + Nodes(n.Args) + ")";
        }
        if (node is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            return "IlNewObj(" + Str(n.Ctor.Owner) + ", " + Nodes(n.Args) + ", " + Str(n.Ctor.Name) + ")";
        }
        if (node is IlNewList nIlNewList)
        {
            var n = nIlNewList;
            return "IlNewList(" + TypeStr(n.ElementType) + ", " + Nodes(n.Items) + ")";
        }
        if (node is IlArrayOf nIlArrayOf)
        {
            var n = nIlArrayOf;
            return "IlArrayOf(" + TypeStr(n.ElementType) + ", " + Nodes(n.Items) + ")";
        }
        if (node is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
            return "IlNewDict(" + TypeStr(n.KeyType) + ", " + TypeStr(n.ValueType) + ", " + Pairs(n.Pairs) + ")";
        }
        if (node is IlNewRecord nIlNewRecord)
        {
            var n = nIlNewRecord;
            return "IlNewRecord(" + TypeStr(n.ObjectType) + ", " + Overrides(n.Members) + ")";
        }
        if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            return "IlNewArray(" + TypeStr(n.ElementType) + ", " + Dump(n.Length) + ", " + Dump(n.Default) + ")";
        }
        if (node is IlNewQueue nIlNewQueue)
        {
            var n = nIlNewQueue;
            return "IlNewQueue(" + TypeStr(n.Type) + ")";
        }
        if (node is IlNewHashSet nIlNewHashSet)
        {
            var n = nIlNewHashSet;
            return "IlNewHashSet(" + TypeStr(n.Type) + ")";
        }
        if (node is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            return "IlNumericConvert(" + Dump(n.Value) + ", " + TypeStr(n.TargetType) + ", " + (n.Unbox ? "True" : "False") + ")";
        }
        if (node is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            return "IlRefCast(" + Dump(n.Value) + ", " + TypeStr(n.TargetType) + ")";
        }
        if (node is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            return "IlIsType(" + Dump(n.E) + ", " + TypeStr(n.Target) + ")";
        }
        if (node is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            return "IlIsPrimType(" + Dump(n.E) + ", " + IlPrimTypeName(n.Type) + ")";
        }
        if (node is IlClosure nIlClosure)
        {
            var n = nIlClosure;
            return "IlClosure(" + Strs(n.Params) + ", " + Dump(n.Body) + ", " + Dump(n.ExprBody) + ")";
        }
        if (node is IlMethodGroup nIlMethodGroup)
        {
            var n = nIlMethodGroup;
            return "IlMethodGroup(" + Str(n.Method.Owner) + ", " + Str(n.Method.Name) + ")";
        }
        if (node is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            return "IlUpcast(" + Dump(n.E) + ")";
        }
        if (node is IlAs nIlAs)
        {
            var n = nIlAs;
            return "IlAs(" + Dump(n.E) + ")";
        }
        if (node is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            return "IlStructCopy(" + Dump(n.E) + ", " + (n.Nullable ? "True" : "False") + ")";
        }
        if (node is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            return "IlNullableWrap(" + Dump(n.E) + ", " + TypeStr(n.Type) + ")";
        }
        if (node is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            return "IlNullableHasValue(" + Dump(n.E) + ")";
        }
        if (node is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            return "IlNullableValue(" + Dump(n.E) + ")";
        }
        if (node is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            return "IlNullableGetOrDefault(" + Dump(n.E) + ", " + Dump(n.Default) + ")";
        }
        if (node is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            return "IlLiftedBin(" + IlLiftedOpName(n.Op) + ", " + Dump(n.L) + ", " + Dump(n.R) + ")";
        }
        if (node is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            return "IlLiftedUn(" + IlUnOpName(n.Op) + ", " + Dump(n.E) + ")";
        }
        if (node is IlCast nIlCast)
        {
            var n = nIlCast;
            return "IlCast(" + Dump(n.E) + ", " + Str(n.Type.Owner) + ")";
        }
        if (node is IlWith nIlWith)
        {
            var n = nIlWith;
            return "IlWith(" + Dump(n.Src) + ", " + Overrides(n.Overrides) + ")";
        }
        if (node is IlBlock nIlBlock)
        {
            var n = nIlBlock;
            var stats = new List<string>();
            foreach (var s in n.Stats) stats.Add(Dump(s));
            return "{ " + string.Join("; ", stats) + " }";
        }
        if (node is IlLocal nIlLocal)
        {
            var n = nIlLocal;
            return "IlLocal(" + Str(n.Name) + ", " + Dump(n.Init) + ", " + TypeStr(n.Type) + ")";
        }
        if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            return "IlTemp(" + Str(n.Name) + ", " + Dump(n.Init) + ", " + TypeStr(n.Type) + ")";
        }
        if (node is IlAssign nIlAssign)
        {
            var n = nIlAssign;
            return "IlAssign(" + Dump(n.Target) + ", " + Dump(n.Value) + ")";
        }
        if (node is IlCallStat nIlCallStat)
        {
            var n = nIlCallStat;
            return "IlCallStat(" + Dump(n.Call) + ")";
        }
        if (node is IlIf nIlIf)
        {
            var n = nIlIf;
            return "IlIf(" + Arms(n.Arms) + ", " + Dump(n.Else) + ")";
        }
        if (node is IlWhile nIlWhile)
        {
            var n = nIlWhile;
            return "IlWhile(" + Dump(n.Cond) + ", " + Dump(n.Body) + ", " + Dump(n.Trailer) + ")";
        }
        if (node is IlNumericFor nIlNumericFor)
        {
            var n = nIlNumericFor;
            return "IlNumericFor(" + Str(n.Var) + ", " + Dump(n.Start) + ", " + Dump(n.Limit) + ", " + (n.Inclusive ? "True" : "False") + ", " + Dump(n.Body) + ")";
        }
        if (node is IlForeachList nIlForeachList)
        {
            var n = nIlForeachList;
            return "IlForeachList(" + Str(n.Var) + ", " + Dump(n.Coll) + ", " + Dump(n.Body) + ")";
        }
        if (node is IlForeachDict nIlForeachDict)
        {
            var n = nIlForeachDict;
            return "IlForeachDict(" + Str(n.Var) + ", " + Dump(n.Coll) + ", " + Dump(n.Body) + ")";
        }
        if (node is IlForeachRunes nIlForeachRunes)
        {
            var n = nIlForeachRunes;
            return "IlForeachRunes(" + Str(n.Var) + ", " + Dump(n.Str) + ", " + Dump(n.Body) + ")";
        }
        if (node is IlBreak nIlBreak)
        {
            var n = nIlBreak;
            return "IlBreak(" + "" + ")";
        }
        if (node is IlContinue nIlContinue)
        {
            var n = nIlContinue;
            return "IlContinue(" + "" + ")";
        }
        if (node is IlReturn nIlReturn)
        {
            var n = nIlReturn;
            return "IlReturn(" + Dump(n.Value) + ")";
        }
        if (node is IlDo nIlDo)
        {
            var n = nIlDo;
            return "IlDo(" + Dump(n.Body) + ")";
        }
        if (node is IlLabeled nIlLabeled)
        {
            var n = nIlLabeled;
            return "IlLabeled(" + ("L" + n.Label.Number) + ", " + Dump(n.Body) + ")";
        }
        if (node is IlLeave nIlLeave)
        {
            var n = nIlLeave;
            return "IlLeave(" + ("L" + n.Label.Number) + ")";
        }
        if (node is IlCallOut nIlCallOut)
        {
            var n = nIlCallOut;
            return "IlCallOut(" + Nodes(n.Targets) + ", " + Dump(n.Call) + ")";
        }
        return "?";
    }

    private static string Str(string? s) => s == null ? "null" : "\"" + s + "\"";

    // A type is written as its display name
    private static string TypeStr(IlType? t) => t == null ? "null" : Str(t.Text);

    private static string Strs(List<string> items)
    {
        var parts = new List<string>();
        foreach (var s in items) parts.Add(Str(s));
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string NullableStrs(List<string?> items)
    {
        var parts = new List<string>();
        foreach (var s in items) parts.Add(Str(s));
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string Nodes(List<IlExpr> items)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add(Dump(x));
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string Nodes(List<IlStat> items)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add(Dump(x));
        return "[" + string.Join(", ", parts) + "]";
    }

    // In the C# version, if arms and with overrides are tuples
    private static string Arms(List<IlArm> items)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add("(" + Dump(x.Cond) + ", " + Dump(x.Body) + ")");
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string Pairs(List<IlPair> items)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add("(" + Dump(x.Key) + ", " + Dump(x.Value) + ")");
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string Overrides(List<IlOverride> items)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add("(" + Str(x.Member.Name) + ", " + Dump(x.Value) + ")");
        return "[" + string.Join(", ", parts) + "]";
    }

    public static string IlRefKindName(IlRefKind v)
    {
        if (v == IlRefKind.Type) return "Type";
        if (v == IlRefKind.Field) return "Field";
        if (v == IlRefKind.Method) return "Method";
        if (v == IlRefKind.Getter) return "Getter";
        if (v == IlRefKind.Setter) return "Setter";
        if (v == IlRefKind.Constructor) return "Constructor";
        if (v == IlRefKind.Equality) return "Equality";
        return "" + (int)v;
    }

    public static string IlLitKindName(IlLitKind v)
    {
        if (v == IlLitKind.Null) return "Null";
        if (v == IlLitKind.Bool) return "Bool";
        if (v == IlLitKind.Int) return "Int";
        if (v == IlLitKind.Float) return "Float";
        if (v == IlLitKind.String) return "String";
        return "" + (int)v;
    }

    public static string IlBinOpName(IlBinOp v)
    {
        if (v == IlBinOp.AddNum) return "AddNum";
        if (v == IlBinOp.Concat) return "Concat";
        if (v == IlBinOp.Sub) return "Sub";
        if (v == IlBinOp.Mul) return "Mul";
        if (v == IlBinOp.DivNum) return "DivNum";
        if (v == IlBinOp.RemNum) return "RemNum";
        if (v == IlBinOp.Eq) return "Eq";
        if (v == IlBinOp.Ne) return "Ne";
        if (v == IlBinOp.Lt) return "Lt";
        if (v == IlBinOp.Le) return "Le";
        if (v == IlBinOp.Gt) return "Gt";
        if (v == IlBinOp.Ge) return "Ge";
        if (v == IlBinOp.And) return "And";
        if (v == IlBinOp.Or) return "Or";
        if (v == IlBinOp.BitAnd) return "BitAnd";
        if (v == IlBinOp.BitOr) return "BitOr";
        if (v == IlBinOp.BitXor) return "BitXor";
        if (v == IlBinOp.Shl) return "Shl";
        if (v == IlBinOp.Shr) return "Shr";
        if (v == IlBinOp.Coalesce) return "Coalesce";
        return "" + (int)v;
    }

    public static string IlUnOpName(IlUnOp v)
    {
        if (v == IlUnOp.Neg) return "Neg";
        if (v == IlUnOp.Not) return "Not";
        if (v == IlUnOp.BitNot) return "BitNot";
        if (v == IlUnOp.ToFloat) return "ToFloat";
        return "" + (int)v;
    }

    public static string IlPrimTypeName(IlPrimType v)
    {
        if (v == IlPrimType.Number) return "Number";
        if (v == IlPrimType.Int) return "Int";
        if (v == IlPrimType.Float) return "Float";
        if (v == IlPrimType.Bool) return "Bool";
        if (v == IlPrimType.String) return "String";
        return "" + (int)v;
    }

    public static string IlLiftedOpName(IlLiftedOp v)
    {
        if (v == IlLiftedOp.Add) return "Add";
        if (v == IlLiftedOp.Sub) return "Sub";
        if (v == IlLiftedOp.Mul) return "Mul";
        if (v == IlLiftedOp.DivFloat) return "DivFloat";
        if (v == IlLiftedOp.DivInt) return "DivInt";
        if (v == IlLiftedOp.RemFloat) return "RemFloat";
        if (v == IlLiftedOp.RemInt) return "RemInt";
        if (v == IlLiftedOp.BitAnd) return "BitAnd";
        if (v == IlLiftedOp.BitOr) return "BitOr";
        if (v == IlLiftedOp.BitXor) return "BitXor";
        if (v == IlLiftedOp.Shl) return "Shl";
        if (v == IlLiftedOp.Shr) return "Shr";
        if (v == IlLiftedOp.Eq) return "Eq";
        if (v == IlLiftedOp.Ne) return "Ne";
        if (v == IlLiftedOp.Lt) return "Lt";
        if (v == IlLiftedOp.Le) return "Le";
        if (v == IlLiftedOp.Gt) return "Gt";
        if (v == IlLiftedOp.Ge) return "Ge";
        if (v == IlLiftedOp.And) return "And";
        if (v == IlLiftedOp.Or) return "Or";
        return "" + (int)v;
    }
}
