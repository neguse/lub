// Generated from Compiler/Il.cs by Compiler/gen-ilnodes.py. Do not edit by hand.
using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

/// <summary>Child lists (Children) and diagnostic text (Dump) of IL nodes. Members follow the record declaration order (excluding Origin).
/// </summary>
public static class IlNodes
{
    /// <summary>Children of a node (IL expressions and statements, IlBlock). For an if arm, the condition and the body.</summary>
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
        }
        else if (node is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
        }
        else if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            if (n.Length != null) r.Add(n.Length);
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
        else if (node is IlLifted nIlLifted)
        {
            var n = nIlLifted;
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlMakeClosure nIlMakeClosure)
        {
            var n = nIlMakeClosure;
        }
        else if (node is IlCellVar nIlCellVar)
        {
            var n = nIlCellVar;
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
        else if (node is IlByRef nIlByRef)
        {
            var n = nIlByRef;
            if (n.Place != null) r.Add(n.Place);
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
        else if (node is IlClone nIlClone)
        {
            var n = nIlClone;
            if (n.E != null) r.Add(n.E);
        }
        else if (node is IlCellLocal nIlCellLocal)
        {
            var n = nIlCellLocal;
            if (n.Init != null) r.Add(n.Init);
        }
        else if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            if (n.Init != null) r.Add(n.Init);
        }
        else if (node is IlLoop nIlLoop)
        {
            var n = nIlLoop;
            if (n.Body != null) r.Add(n.Body);
        }
        else if (node is IlScope nIlScope)
        {
            var n = nIlScope;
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
        else if (node is IlNewList)
        {
        }
        else if (node is IlNewDict)
        {
        }
        else if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            if (n.Length != null) f(n.Length);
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
        else if (node is IlLifted nIlLifted)
        {
            var n = nIlLifted;
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlMakeClosure)
        {
        }
        else if (node is IlCellVar)
        {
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
        else if (node is IlByRef nIlByRef)
        {
            var n = nIlByRef;
            if (n.Place != null) f(n.Place);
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
        else if (node is IlClone nIlClone)
        {
            var n = nIlClone;
            if (n.E != null) f(n.E);
        }
        else if (node is IlCellLocal nIlCellLocal)
        {
            var n = nIlCellLocal;
            if (n.Init != null) f(n.Init);
        }
        else if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            if (n.Init != null) f(n.Init);
        }
        else if (node is IlLoop nIlLoop)
        {
            var n = nIlLoop;
            if (n.Body != null) f(n.Body);
        }
        else if (node is IlScope nIlScope)
        {
            var n = nIlScope;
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
        if (node is IlNewDict) return "IlNewDict";
        if (node is IlNewArray) return "IlNewArray";
        if (node is IlNewQueue) return "IlNewQueue";
        if (node is IlNewHashSet) return "IlNewHashSet";
        if (node is IlNumericConvert) return "IlNumericConvert";
        if (node is IlRefCast) return "IlRefCast";
        if (node is IlIsType) return "IlIsType";
        if (node is IlIsPrimType) return "IlIsPrimType";
        if (node is IlLifted) return "IlLifted";
        if (node is IlMakeClosure) return "IlMakeClosure";
        if (node is IlCellVar) return "IlCellVar";
        if (node is IlMethodGroup) return "IlMethodGroup";
        if (node is IlUpcast) return "IlUpcast";
        if (node is IlAs) return "IlAs";
        if (node is IlStructCopy) return "IlStructCopy";
        if (node is IlByRef) return "IlByRef";
        if (node is IlNullableWrap) return "IlNullableWrap";
        if (node is IlNullableHasValue) return "IlNullableHasValue";
        if (node is IlNullableValue) return "IlNullableValue";
        if (node is IlNullableGetOrDefault) return "IlNullableGetOrDefault";
        if (node is IlLiftedBin) return "IlLiftedBin";
        if (node is IlLiftedUn) return "IlLiftedUn";
        if (node is IlCast) return "IlCast";
        if (node is IlClone) return "IlClone";
        if (node is IlBlock) return "IlBlock";
        if (node is IlLocal) return "IlLocal";
        if (node is IlCellLocal) return "IlCellLocal";
        if (node is IlTemp) return "IlTemp";
        if (node is IlAssign) return "IlAssign";
        if (node is IlCallStat) return "IlCallStat";
        if (node is IlArm) return "IlArm";
        if (node is IlIf) return "IlIf";
        if (node is IlLoop) return "IlLoop";
        if (node is IlReturn) return "IlReturn";
        if (node is IlScope) return "IlScope";
        if (node is IlLabeled) return "IlLabeled";
        if (node is IlLeave) return "IlLeave";
        if (node is IlCallOut) return "IlCallOut";
        return "?";
    }

    /// <summary>node の診断用の text。entity は labels の text (label) で書く。</summary>
    public static string Dump(object? node, Labels labels)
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
            return "IlField(" + Dump(n.Recv, labels) + ", " + Name(n.Field, labels) + ")";
        }
        if (node is IlNonNull nIlNonNull)
        {
            var n = nIlNonNull;
            return "IlNonNull(" + Dump(n.E, labels) + ")";
        }
        if (node is IlIndex nIlIndex)
        {
            var n = nIlIndex;
            return "IlIndex(" + Dump(n.Recv, labels) + ", " + Dump(n.Idx, labels) + ")";
        }
        if (node is IlLen nIlLen)
        {
            var n = nIlLen;
            return "IlLen(" + Dump(n.E, labels) + ")";
        }
        if (node is IlBin nIlBin)
        {
            var n = nIlBin;
            return "IlBin(" + IlBinOpName(n.Op) + ", " + Dump(n.L, labels) + ", " + Dump(n.R, labels) + ")";
        }
        if (node is IlUn nIlUn)
        {
            var n = nIlUn;
            return "IlUn(" + IlUnOpName(n.Op) + ", " + Dump(n.E, labels) + ")";
        }
        if (node is IlTernary nIlTernary)
        {
            var n = nIlTernary;
            return "IlTernary(" + Dump(n.Cond, labels) + ", " + Dump(n.T, labels) + ", " + Dump(n.F, labels) + ")";
        }
        if (node is IlCall nIlCall)
        {
            var n = nIlCall;
            return "IlCall(" + Str(BuiltinTable.Row(n.Op).Name) + ", " + Nodes(n.Args, labels) + ")";
        }
        if (node is IlStaticField nIlStaticField)
        {
            var n = nIlStaticField;
            return "IlStaticField(" + Owner(n.Field, labels) + ", " + Name(n.Field, labels) + ")";
        }
        if (node is IlStaticCall nIlStaticCall)
        {
            var n = nIlStaticCall;
            return "IlStaticCall(" + Owner(n.Callee, labels) + ", " + Name(n.Callee, labels) + ", " + Nodes(n.Args, labels) + ")";
        }
        if (node is IlHostCall nIlHostCall)
        {
            var n = nIlHostCall;
            return "IlHostCall(" + Full(n.Callee, labels) + ", " + Nodes(n.Args, labels) + ")";
        }
        if (node is IlHostValue nIlHostValue)
        {
            var n = nIlHostValue;
            return "IlHostValue(" + Full(n.Value, labels) + ")";
        }
        if (node is IlDynCall nIlDynCall)
        {
            var n = nIlDynCall;
            return "IlDynCall(" + Dump(n.Callee, labels) + ", " + Nodes(n.Args, labels) + ")";
        }
        if (node is IlInvoke nIlInvoke)
        {
            var n = nIlInvoke;
            return "IlInvoke(" + Dump(n.Recv, labels) + ", " + Name(n.Method, labels) + ", " + Nodes(n.Args, labels) + ")";
        }
        if (node is IlNewObj nIlNewObj)
        {
            var n = nIlNewObj;
            return "IlNewObj(" + Owner(n.Ctor, labels) + ", " + Nodes(n.Args, labels) + ", " + Name(n.Ctor, labels) + ")";
        }
        if (node is IlNewList nIlNewList)
        {
            var n = nIlNewList;
            return "IlNewList(" + TypeStr(n.ElementType, labels) + ")";
        }
        if (node is IlNewDict nIlNewDict)
        {
            var n = nIlNewDict;
            return "IlNewDict(" + TypeStr(n.KeyType, labels) + ", " + TypeStr(n.ValueType, labels) + ")";
        }
        if (node is IlNewArray nIlNewArray)
        {
            var n = nIlNewArray;
            return "IlNewArray(" + TypeStr(n.ElementType, labels) + ", " + Dump(n.Length, labels) + ")";
        }
        if (node is IlNewQueue nIlNewQueue)
        {
            var n = nIlNewQueue;
            return "IlNewQueue(" + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlNewHashSet nIlNewHashSet)
        {
            var n = nIlNewHashSet;
            return "IlNewHashSet(" + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlNumericConvert nIlNumericConvert)
        {
            var n = nIlNumericConvert;
            return "IlNumericConvert(" + Dump(n.Value, labels) + ", " + TypeStr(n.TargetType, labels) + ", " + (n.Unbox ? "True" : "False") + ")";
        }
        if (node is IlRefCast nIlRefCast)
        {
            var n = nIlRefCast;
            return "IlRefCast(" + Dump(n.Value, labels) + ", " + TypeStr(n.TargetType, labels) + ")";
        }
        if (node is IlIsType nIlIsType)
        {
            var n = nIlIsType;
            return "IlIsType(" + Dump(n.E, labels) + ", " + TypeStr(n.Target, labels) + ")";
        }
        if (node is IlIsPrimType nIlIsPrimType)
        {
            var n = nIlIsPrimType;
            return "IlIsPrimType(" + Dump(n.E, labels) + ", " + IlPrimTypeName(n.Type) + ")";
        }
        if (node is IlLifted nIlLifted)
        {
            var n = nIlLifted;
            return "IlLifted(" + Name(n.Id, labels) + ", " + TypeStr(n.Type, labels) + ", " + Strs(n.Params) + ", " + Dump(n.Body, labels) + ")";
        }
        if (node is IlMakeClosure nIlMakeClosure)
        {
            var n = nIlMakeClosure;
            return "IlMakeClosure(" + Name(n.Fn, labels) + ")";
        }
        if (node is IlCellVar nIlCellVar)
        {
            var n = nIlCellVar;
            return "IlCellVar(" + Str(n.Name) + ")";
        }
        if (node is IlMethodGroup nIlMethodGroup)
        {
            var n = nIlMethodGroup;
            return "IlMethodGroup(" + Owner(n.Method, labels) + ", " + Name(n.Method, labels) + ")";
        }
        if (node is IlUpcast nIlUpcast)
        {
            var n = nIlUpcast;
            return "IlUpcast(" + Dump(n.E, labels) + ")";
        }
        if (node is IlAs nIlAs)
        {
            var n = nIlAs;
            return "IlAs(" + Dump(n.E, labels) + ")";
        }
        if (node is IlStructCopy nIlStructCopy)
        {
            var n = nIlStructCopy;
            return "IlStructCopy(" + Dump(n.E, labels) + ", " + (n.Nullable ? "True" : "False") + ")";
        }
        if (node is IlByRef nIlByRef)
        {
            var n = nIlByRef;
            return "IlByRef(" + Dump(n.Place, labels) + ")";
        }
        if (node is IlNullableWrap nIlNullableWrap)
        {
            var n = nIlNullableWrap;
            return "IlNullableWrap(" + Dump(n.E, labels) + ", " + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlNullableHasValue nIlNullableHasValue)
        {
            var n = nIlNullableHasValue;
            return "IlNullableHasValue(" + Dump(n.E, labels) + ")";
        }
        if (node is IlNullableValue nIlNullableValue)
        {
            var n = nIlNullableValue;
            return "IlNullableValue(" + Dump(n.E, labels) + ")";
        }
        if (node is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            var n = nIlNullableGetOrDefault;
            return "IlNullableGetOrDefault(" + Dump(n.E, labels) + ", " + Dump(n.Default, labels) + ")";
        }
        if (node is IlLiftedBin nIlLiftedBin)
        {
            var n = nIlLiftedBin;
            return "IlLiftedBin(" + IlLiftedOpName(n.Op) + ", " + Dump(n.L, labels) + ", " + Dump(n.R, labels) + ")";
        }
        if (node is IlLiftedUn nIlLiftedUn)
        {
            var n = nIlLiftedUn;
            return "IlLiftedUn(" + IlUnOpName(n.Op) + ", " + Dump(n.E, labels) + ")";
        }
        if (node is IlCast nIlCast)
        {
            var n = nIlCast;
            return "IlCast(" + Dump(n.E, labels) + ", " + Owner(n.Type, labels) + ")";
        }
        if (node is IlClone nIlClone)
        {
            var n = nIlClone;
            return "IlClone(" + Dump(n.E, labels) + ")";
        }
        if (node is IlBlock nIlBlock)
        {
            var n = nIlBlock;
            var stats = new List<string>();
            foreach (var s in n.Stats) stats.Add(Dump(s, labels));
            return "{ " + string.Join("; ", stats) + " }";
        }
        if (node is IlLocal nIlLocal)
        {
            var n = nIlLocal;
            return "IlLocal(" + Str(n.Name) + ", " + Dump(n.Init, labels) + ", " + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlCellLocal nIlCellLocal)
        {
            var n = nIlCellLocal;
            return "IlCellLocal(" + Str(n.Name) + ", " + Dump(n.Init, labels) + ", " + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlTemp nIlTemp)
        {
            var n = nIlTemp;
            return "IlTemp(" + Str(n.Name) + ", " + Dump(n.Init, labels) + ", " + TypeStr(n.Type, labels) + ")";
        }
        if (node is IlAssign nIlAssign)
        {
            var n = nIlAssign;
            return "IlAssign(" + Dump(n.Target, labels) + ", " + Dump(n.Value, labels) + ")";
        }
        if (node is IlCallStat nIlCallStat)
        {
            var n = nIlCallStat;
            return "IlCallStat(" + Dump(n.Call, labels) + ")";
        }
        if (node is IlIf nIlIf)
        {
            var n = nIlIf;
            return "IlIf(" + Arms(n.Arms, labels) + ", " + Dump(n.Else, labels) + ")";
        }
        if (node is IlLoop nIlLoop)
        {
            var n = nIlLoop;
            return "IlLoop(" + ("L" + n.Label.Number) + ", " + Dump(n.Body, labels) + ")";
        }
        if (node is IlReturn nIlReturn)
        {
            var n = nIlReturn;
            return "IlReturn(" + Dump(n.Value, labels) + ")";
        }
        if (node is IlScope nIlScope)
        {
            var n = nIlScope;
            return "IlScope(" + Dump(n.Body, labels) + ")";
        }
        if (node is IlLabeled nIlLabeled)
        {
            var n = nIlLabeled;
            return "IlLabeled(" + ("L" + n.Label.Number) + ", " + Dump(n.Body, labels) + ")";
        }
        if (node is IlLeave nIlLeave)
        {
            var n = nIlLeave;
            return "IlLeave(" + ("L" + n.Label.Number) + ")";
        }
        if (node is IlCallOut nIlCallOut)
        {
            var n = nIlCallOut;
            return "IlCallOut(" + Nodes(n.Targets, labels) + ", " + Dump(n.Call, labels) + ")";
        }
        return "?";
    }

    private static string Str(string? s) => s == null ? "null" : "\"" + s + "\"";

    // A type is written as C# shows it (IlType.Text)
    private static string TypeStr(IlType? t, Labels labels) => t == null ? "null" : Str(IlType.Text(t, labels));

    // An entity is written by its label (the name of its entry, its owner)
    private static string Name(EntityId id, Labels labels) => Str(labels.Name(id));

    private static string Owner(EntityId id, Labels labels) => Str(labels.Owner(id));

    private static string Full(EntityId id, Labels labels) => Str(labels.Full(id));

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

    private static string Nodes(List<IlExpr> items, Labels labels)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add(Dump(x, labels));
        return "[" + string.Join(", ", parts) + "]";
    }

    private static string Nodes(List<IlStat> items, Labels labels)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add(Dump(x, labels));
        return "[" + string.Join(", ", parts) + "]";
    }

    // In the C# version, if arms and with overrides are tuples
    private static string Arms(List<IlArm> items, Labels labels)
    {
        var parts = new List<string>();
        foreach (var x in items) parts.Add("(" + Dump(x.Cond, labels) + ", " + Dump(x.Body, labels) + ")");
        return "[" + string.Join(", ", parts) + "]";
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

/// <summary>
/// IL の木の hash。node ごとに record の番号と member を入れ、子は IlNodes.Each の順に続けて入れるので、hash が等しい 2 つの木は同じ木である。
/// 型は形 (kind、宣言の identity、型の引数)、entity の参照は identity、label は木の中で初めて現れた順の番号、位置は body の先頭 (anchor) からの byte 数で入れる。
/// closure (IlMakeClosure) は、作る関数の中での関数値の番号で入れる (関数値の identity の残りは、hash する関数の identity である)。
/// 1 つの木は Tree で入れる。木を歩く pass は、歩くときに node ごとに Members を呼んでもよい (IlNodes.Each の順に歩くなら Tree と同じ hash になる)。
/// </summary>
public sealed class IlHash
{
    // The format of the hash: gen-ilnodes.py derives it from the records and from how it hashes them, so a change of either changes every hash
    public const int Format = 212591893;
    private readonly Hasher _h = new Hasher(Format);
    private readonly int _anchor;
    // Whether positions are hashed: a hash without them is the same when only the layout of the text changed
    private readonly bool _positions;
    private readonly Dictionary<IlLabel, int> _labels = new Dictionary<IlLabel, int>();
    // The walk of one child, made once: IlNodes.Each gives it each child of a node
    private readonly System.Action<object> _tree;
    // Of a hash of the content: the hash of the content of each function a closure makes
    private readonly System.Func<EntityId, Hash128>? _closures;

    /// <summary>anchor は body の先頭の byte offset。</summary>
    public IlHash(int anchor)
    {
        _anchor = anchor;
        _positions = true;
        _tree = x => Tree(x);
    }

    /// <summary>位置を入れない hash。</summary>
    public IlHash()
    {
        _tree = x => Tree(x);
    }

    /// <summary>A hash of the content, without positions: a closure also adds the hash of the content of the function it makes (what closures returns),
    /// so two trees hash the same only when the function values they make have the same content too.</summary>
    public IlHash(System.Func<EntityId, Hash128> closures)
    {
        _closures = closures;
        _tree = x => Tree(x);
    }

    /// <summary>node と、その下の木を入れる。</summary>
    public void Tree(object node)
    {
        Members(node);
        IlNodes.Each(node, _tree);
    }

    public Hash128 Finish() => _h.Finish();

    /// <summary>node の record と member を入れる (子は入れない)。</summary>
    public void Members(object node)
    {
        if (node is IlVar nIlVar)
        {
            _h.Int(1);
            Str(nIlVar.Name);
            Type(nIlVar.Ty);
            Pos(nIlVar.Origin);
            return;
        }
        if (node is IlLit nIlLit)
        {
            _h.Int(0);
            _h.Int((int)nIlLit.Kind);
            _h.Int(nIlLit.I);
            _h.Float(nIlLit.F);
            Str(nIlLit.S);
            Type(nIlLit.Ty);
            Pos(nIlLit.Origin);
            return;
        }
        if (node is IlBin nIlBin)
        {
            _h.Int(6);
            _h.Int((int)nIlBin.Op);
            Type(nIlBin.Ty);
            Pos(nIlBin.Origin);
            return;
        }
        if (node is IlField nIlField)
        {
            _h.Int(2);
            _h.Hash(nIlField.Field.Hash);
            Type(nIlField.Ty);
            Pos(nIlField.Origin);
            return;
        }
        if (node is IlNonNull nIlNonNull)
        {
            _h.Int(3);
            Type(nIlNonNull.Ty);
            Pos(nIlNonNull.Origin);
            return;
        }
        if (node is IlBlock nIlBlock)
        {
            _h.Int(42);
            _h.Int(nIlBlock.Stats.Count);
            return;
        }
        if (node is IlLocal nIlLocal)
        {
            _h.Int(43);
            Str(nIlLocal.Name);
            _h.Int(nIlLocal.Init != null ? 1 : 0);
            Type(nIlLocal.Type);
            Pos(nIlLocal.Origin);
            return;
        }
        if (node is IlInvoke nIlInvoke)
        {
            _h.Int(15);
            _h.Hash(nIlInvoke.Method.Hash);
            _h.Int(nIlInvoke.Args.Count);
            Type(nIlInvoke.Ty);
            Pos(nIlInvoke.Origin);
            return;
        }
        if (node is IlCall nIlCall)
        {
            _h.Int(9);
            _h.Int((int)nIlCall.Op);
            _h.Int(nIlCall.Args.Count);
            Type(nIlCall.Ty);
            Pos(nIlCall.Origin);
            return;
        }
        if (node is IlReturn nIlReturn)
        {
            _h.Int(51);
            _h.Int(nIlReturn.Value != null ? 1 : 0);
            Pos(nIlReturn.Origin);
            return;
        }
        if (node is IlIf nIlIf)
        {
            _h.Int(49);
            _h.Int(nIlIf.Arms.Count);
            _h.Int(nIlIf.Else != null ? 1 : 0);
            Pos(nIlIf.Origin);
            return;
        }
        if (node is IlAssign nIlAssign)
        {
            _h.Int(46);
            Pos(nIlAssign.Origin);
            return;
        }
        if (node is IlCallStat nIlCallStat)
        {
            _h.Int(47);
            Pos(nIlCallStat.Origin);
            return;
        }
        if (node is IlStaticCall nIlStaticCall)
        {
            _h.Int(11);
            _h.Hash(nIlStaticCall.Callee.Hash);
            _h.Int(nIlStaticCall.Args.Count);
            Type(nIlStaticCall.Ty);
            Pos(nIlStaticCall.Origin);
            return;
        }
        if (node is IlIndex nIlIndex)
        {
            _h.Int(4);
            Type(nIlIndex.Ty);
            Pos(nIlIndex.Origin);
            return;
        }
        if (node is IlLen nIlLen)
        {
            _h.Int(5);
            Type(nIlLen.Ty);
            Pos(nIlLen.Origin);
            return;
        }
        if (node is IlUn nIlUn)
        {
            _h.Int(7);
            _h.Int((int)nIlUn.Op);
            Type(nIlUn.Ty);
            Pos(nIlUn.Origin);
            return;
        }
        if (node is IlTernary nIlTernary)
        {
            _h.Int(8);
            Type(nIlTernary.Ty);
            Pos(nIlTernary.Origin);
            return;
        }
        if (node is IlStaticField nIlStaticField)
        {
            _h.Int(10);
            _h.Hash(nIlStaticField.Field.Hash);
            Type(nIlStaticField.Ty);
            Pos(nIlStaticField.Origin);
            return;
        }
        if (node is IlHostCall nIlHostCall)
        {
            _h.Int(12);
            _h.Hash(nIlHostCall.Callee.Hash);
            _h.Int(nIlHostCall.Args.Count);
            Type(nIlHostCall.Ty);
            Pos(nIlHostCall.Origin);
            return;
        }
        if (node is IlHostValue nIlHostValue)
        {
            _h.Int(13);
            _h.Hash(nIlHostValue.Value.Hash);
            Type(nIlHostValue.Ty);
            Pos(nIlHostValue.Origin);
            return;
        }
        if (node is IlDynCall nIlDynCall)
        {
            _h.Int(14);
            _h.Int(nIlDynCall.Args.Count);
            Type(nIlDynCall.Ty);
            Pos(nIlDynCall.Origin);
            return;
        }
        if (node is IlNewObj nIlNewObj)
        {
            _h.Int(16);
            _h.Hash(nIlNewObj.Ctor.Hash);
            _h.Int(nIlNewObj.Args.Count);
            Type(nIlNewObj.Ty);
            Pos(nIlNewObj.Origin);
            return;
        }
        if (node is IlNewList nIlNewList)
        {
            _h.Int(17);
            Type(nIlNewList.ElementType);
            Type(nIlNewList.Ty);
            Pos(nIlNewList.Origin);
            return;
        }
        if (node is IlNewDict nIlNewDict)
        {
            _h.Int(18);
            Type(nIlNewDict.KeyType);
            Type(nIlNewDict.ValueType);
            Type(nIlNewDict.Ty);
            Pos(nIlNewDict.Origin);
            return;
        }
        if (node is IlNewArray nIlNewArray)
        {
            _h.Int(19);
            Type(nIlNewArray.ElementType);
            Type(nIlNewArray.Ty);
            Pos(nIlNewArray.Origin);
            return;
        }
        if (node is IlNewQueue nIlNewQueue)
        {
            _h.Int(20);
            Type(nIlNewQueue.Type);
            Type(nIlNewQueue.Ty);
            Pos(nIlNewQueue.Origin);
            return;
        }
        if (node is IlNewHashSet nIlNewHashSet)
        {
            _h.Int(21);
            Type(nIlNewHashSet.Type);
            Type(nIlNewHashSet.Ty);
            Pos(nIlNewHashSet.Origin);
            return;
        }
        if (node is IlNumericConvert nIlNumericConvert)
        {
            _h.Int(22);
            Type(nIlNumericConvert.TargetType);
            _h.Int(nIlNumericConvert.Unbox ? 1 : 0);
            Type(nIlNumericConvert.Ty);
            Pos(nIlNumericConvert.Origin);
            return;
        }
        if (node is IlRefCast nIlRefCast)
        {
            _h.Int(23);
            Type(nIlRefCast.TargetType);
            Type(nIlRefCast.Ty);
            Pos(nIlRefCast.Origin);
            return;
        }
        if (node is IlIsType nIlIsType)
        {
            _h.Int(24);
            Type(nIlIsType.Target);
            Type(nIlIsType.Ty);
            Pos(nIlIsType.Origin);
            return;
        }
        if (node is IlIsPrimType nIlIsPrimType)
        {
            _h.Int(25);
            _h.Int((int)nIlIsPrimType.Type);
            Type(nIlIsPrimType.Ty);
            Pos(nIlIsPrimType.Origin);
            return;
        }
        if (node is IlLifted nIlLifted)
        {
            _h.Int(26);
            _h.Hash(nIlLifted.Id.Hash);
            Type(nIlLifted.Type);
            Strs(nIlLifted.Params);
            Captures(nIlLifted.Captures);
            Pos(nIlLifted.Origin);
            return;
        }
        if (node is IlMakeClosure nIlMakeClosure)
        {
            _h.Int(27);
            Closure(nIlMakeClosure.Fn);
            Strs(nIlMakeClosure.Cells);
            Type(nIlMakeClosure.Ty);
            Pos(nIlMakeClosure.Origin);
            return;
        }
        if (node is IlCellVar nIlCellVar)
        {
            _h.Int(28);
            Str(nIlCellVar.Name);
            Type(nIlCellVar.Ty);
            Pos(nIlCellVar.Origin);
            return;
        }
        if (node is IlMethodGroup nIlMethodGroup)
        {
            _h.Int(29);
            _h.Hash(nIlMethodGroup.Method.Hash);
            Type(nIlMethodGroup.Ty);
            Pos(nIlMethodGroup.Origin);
            return;
        }
        if (node is IlUpcast nIlUpcast)
        {
            _h.Int(30);
            Type(nIlUpcast.Ty);
            Pos(nIlUpcast.Origin);
            return;
        }
        if (node is IlAs nIlAs)
        {
            _h.Int(31);
            Type(nIlAs.Ty);
            Pos(nIlAs.Origin);
            return;
        }
        if (node is IlStructCopy nIlStructCopy)
        {
            _h.Int(32);
            _h.Int(nIlStructCopy.Nullable ? 1 : 0);
            Type(nIlStructCopy.Ty);
            Pos(nIlStructCopy.Origin);
            return;
        }
        if (node is IlByRef nIlByRef)
        {
            _h.Int(33);
            Type(nIlByRef.Ty);
            Pos(nIlByRef.Origin);
            return;
        }
        if (node is IlNullableWrap nIlNullableWrap)
        {
            _h.Int(34);
            Type(nIlNullableWrap.Type);
            Type(nIlNullableWrap.Ty);
            Pos(nIlNullableWrap.Origin);
            return;
        }
        if (node is IlNullableHasValue nIlNullableHasValue)
        {
            _h.Int(35);
            Type(nIlNullableHasValue.Ty);
            Pos(nIlNullableHasValue.Origin);
            return;
        }
        if (node is IlNullableValue nIlNullableValue)
        {
            _h.Int(36);
            Type(nIlNullableValue.Ty);
            Pos(nIlNullableValue.Origin);
            return;
        }
        if (node is IlNullableGetOrDefault nIlNullableGetOrDefault)
        {
            _h.Int(37);
            Type(nIlNullableGetOrDefault.Ty);
            Pos(nIlNullableGetOrDefault.Origin);
            return;
        }
        if (node is IlLiftedBin nIlLiftedBin)
        {
            _h.Int(38);
            _h.Int((int)nIlLiftedBin.Op);
            Type(nIlLiftedBin.Ty);
            Pos(nIlLiftedBin.Origin);
            return;
        }
        if (node is IlLiftedUn nIlLiftedUn)
        {
            _h.Int(39);
            _h.Int((int)nIlLiftedUn.Op);
            Type(nIlLiftedUn.Ty);
            Pos(nIlLiftedUn.Origin);
            return;
        }
        if (node is IlCast nIlCast)
        {
            _h.Int(40);
            _h.Hash(nIlCast.Type.Hash);
            Type(nIlCast.Ty);
            Pos(nIlCast.Origin);
            return;
        }
        if (node is IlClone nIlClone)
        {
            _h.Int(41);
            Type(nIlClone.Ty);
            Pos(nIlClone.Origin);
            return;
        }
        if (node is IlCellLocal nIlCellLocal)
        {
            _h.Int(44);
            Str(nIlCellLocal.Name);
            _h.Int(nIlCellLocal.Init != null ? 1 : 0);
            Type(nIlCellLocal.Type);
            Pos(nIlCellLocal.Origin);
            return;
        }
        if (node is IlTemp nIlTemp)
        {
            _h.Int(45);
            Str(nIlTemp.Name);
            Type(nIlTemp.Type);
            Pos(nIlTemp.Origin);
            return;
        }
        if (node is IlLoop nIlLoop)
        {
            _h.Int(50);
            Label(nIlLoop.Label);
            Pos(nIlLoop.Origin);
            return;
        }
        if (node is IlScope nIlScope)
        {
            _h.Int(52);
            Pos(nIlScope.Origin);
            return;
        }
        if (node is IlLabeled nIlLabeled)
        {
            _h.Int(53);
            Label(nIlLabeled.Label);
            Pos(nIlLabeled.Origin);
            return;
        }
        if (node is IlLeave nIlLeave)
        {
            _h.Int(54);
            Label(nIlLeave.Label);
            Pos(nIlLeave.Origin);
            return;
        }
        if (node is IlCallOut nIlCallOut)
        {
            _h.Int(55);
            _h.Int(nIlCallOut.Targets.Count);
            Pos(nIlCallOut.Origin);
            return;
        }
    }

    // A type is its shape: its kind, the identity of its declaration, whether it is an annotation, and the types it is made of
    private void Type(IlType? t)
    {
        if (t == null)
        {
            _h.Int(-1);
            return;
        }
        _h.Int((int)t.Kind);
        if (t.Def != null) _h.Hash(t.Def.Hash);
        _h.Int(t.IsAnnotation ? 1 : 0);
        _h.Int(t.Args.Count);
        foreach (var a in t.Args) Type(a);
        Type(t.Ret);
    }

    private void Label(IlLabel label)
    {
        int n;
        if (!_labels.TryGetValue(label, out n))
        {
            n = _labels.Count;
            _labels[label] = n;
        }
        _h.Int(n);
    }

    // A closure is the number of the function value it makes, and in a hash of the content the content of that function
    private void Closure(EntityId fn)
    {
        _h.Int(fn.Arity);
        if (_closures != null) _h.Hash(_closures(fn));
    }

    // A position is where it is in the body; none is -1
    private void Pos(IlPos? p)
    {
        if (_positions) _h.Int(p != null ? p.Pos - _anchor : -1);
    }

    private void Strs(List<string> items)
    {
        _h.Int(items.Count);
        foreach (var s in items) Str(s);
    }

    private void Captures(List<IlCapture> items)
    {
        _h.Int(items.Count);
        foreach (var c in items)
        {
            Str(c.Name);
            Type(c.Type);
        }
    }

    private void NullableStrs(List<string?> items)
    {
        _h.Int(items.Count);
        foreach (var s in items)
        {
            if (s == null) _h.Int(-1);
            else Str(s);
        }
    }

    // A text is its length and its bytes
    private void Str(string s)
    {
        var b = new Utf8Bytes(s);
        _h.Int(b.Length);
        _h.Bytes(b);
    }
}
