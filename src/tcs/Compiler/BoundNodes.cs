// Generated from Compiler/Bound.cs by Compiler/gen-boundnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

public static class BoundNodes
{
    /// <summary>The child expressions of an expression, in the order they are evaluated.</summary>
    public static List<BoundExpr> Operands(BoundExpr node)
    {
        var r = new List<BoundExpr>();
        if (node is BoundLiteral)
        {
        }
        else if (node is BoundLocal)
        {
        }
        else if (node is BoundThis)
        {
        }
        else if (node is BoundField fieldNode)
        {
            r.Add(fieldNode.Recv);
        }
        else if (node is BoundStaticField)
        {
        }
        else if (node is BoundProperty propertyNode)
        {
            if (propertyNode.Recv != null) r.Add(propertyNode.Recv);
        }
        else if (node is BoundCall callNode)
        {
            if (callNode.Recv != null) r.Add(callNode.Recv);
            foreach (var x in callNode.Args) r.Add(x);
        }
        else if (node is BoundElement elementNode)
        {
            r.Add(elementNode.Recv);
            r.Add(elementNode.Index);
        }
        else if (node is BoundBuiltinMember builtinmemberNode)
        {
            r.Add(builtinmemberNode.Recv);
        }
        else if (node is BoundBuiltinCall builtincallNode)
        {
            if (builtincallNode.Recv != null) r.Add(builtincallNode.Recv);
            foreach (var x in builtincallNode.Args) r.Add(x);
        }
        else if (node is BoundOutCall outcallNode)
        {
            r.Add(outcallNode.Call);
            foreach (var x in outcallNode.Outs) r.Add(x);
        }
        else if (node is BoundDiscard)
        {
        }
        else if (node is BoundNew newNode)
        {
            foreach (var x in newNode.Args) r.Add(x);
        }
        else if (node is BoundRecord recordNode)
        {
            foreach (var x in recordNode.Values) r.Add(x);
        }
        else if (node is BoundHostOperator hostoperatorNode)
        {
            foreach (var x in hostoperatorNode.Operands) r.Add(x);
        }
        else if (node is BoundWith withNode)
        {
            r.Add(withNode.Src);
            foreach (var x in withNode.Values) r.Add(x);
        }
        else if (node is BoundNewCollection)
        {
        }
        else if (node is BoundItems itemsNode)
        {
            foreach (var x in itemsNode.Items) r.Add(x);
        }
        else if (node is BoundEntries entriesNode)
        {
            foreach (var x in entriesNode.Pairs) r.Add(x);
        }
        else if (node is BoundListCopy listcopyNode)
        {
            r.Add(listcopyNode.Source);
        }
        else if (node is BoundNewArray newarrayNode)
        {
            r.Add(newarrayNode.Length);
        }
        else if (node is BoundBinary binaryNode)
        {
            r.Add(binaryNode.L);
            r.Add(binaryNode.R);
        }
        else if (node is BoundUnary unaryNode)
        {
            r.Add(unaryNode.E);
        }
        else if (node is BoundLifted liftedNode)
        {
            r.Add(liftedNode.L);
            r.Add(liftedNode.R);
        }
        else if (node is BoundLiftedUnary liftedunaryNode)
        {
            r.Add(liftedunaryNode.E);
        }
        else if (node is BoundConversion conversionNode)
        {
            r.Add(conversionNode.E);
        }
        else if (node is BoundFormat formatNode)
        {
            r.Add(formatNode.E);
        }
        else if (node is BoundPad padNode)
        {
            r.Add(padNode.E);
        }
        else if (node is BoundConditional conditionalNode)
        {
            r.Add(conditionalNode.Cond);
            r.Add(conditionalNode.WhenTrue);
            r.Add(conditionalNode.WhenFalse);
        }
        else if (node is BoundAssign assignNode)
        {
            r.Add(assignNode.Target);
            r.Add(assignNode.Value);
        }
        else if (node is BoundCompoundAssign compoundassignNode)
        {
            r.Add(compoundassignNode.Target);
            r.Add(compoundassignNode.Value);
        }
        else if (node is BoundNonNull nonnullNode)
        {
            r.Add(nonnullNode.E);
        }
        else if (node is BoundTypeTest typetestNode)
        {
            r.Add(typetestNode.E);
        }
        else if (node is BoundLambda)
        {
        }
        else if (node is BoundMethodGroup)
        {
        }
        else if (node is BoundTuple tupleNode)
        {
            foreach (var x in tupleNode.Items) r.Add(x);
        }
        else if (node is BoundDefault)
        {
        }
        else if (node is BoundCopy copyNode)
        {
            r.Add(copyNode.E);
        }
        else if (node is BoundInvoke invokeNode)
        {
            r.Add(invokeNode.Callee);
            foreach (var x in invokeNode.Args) r.Add(x);
        }
        else if (node is BoundSequence sequenceNode)
        {
            r.Add(sequenceNode.Value);
        }
        else if (node is BoundIs isNode)
        {
            r.Add(isNode.Input);
        }
        else if (node is BoundSwitchValue switchvalueNode)
        {
            r.Add(switchvalueNode.Input);
        }
        return r;
    }

    /// <summary>The expression with each child expression replaced by what f gives for it, in the order they are evaluated. The expression itself when f gives every child back.</summary>
    public static BoundExpr MapOperands(BoundExpr node, System.Func<BoundExpr, BoundExpr> f)
    {
        if (node is BoundLiteral) return node;
        if (node is BoundLocal) return node;
        if (node is BoundThis) return node;
        if (node is BoundField fieldNode)
        {
            var newRecv = f(fieldNode.Recv);
            if (newRecv == fieldNode.Recv) return node;
            return fieldNode with { Recv = newRecv };
        }
        if (node is BoundStaticField) return node;
        if (node is BoundProperty propertyNode)
        {
            var newRecv = propertyNode.Recv != null ? f(propertyNode.Recv) : null;
            if (newRecv == propertyNode.Recv) return node;
            return propertyNode with { Recv = newRecv };
        }
        if (node is BoundCall callNode)
        {
            var newRecv = callNode.Recv != null ? f(callNode.Recv) : null;
            var newArgs = Map(callNode.Args, f);
            if (newRecv == callNode.Recv && newArgs == callNode.Args) return node;
            return callNode with { Recv = newRecv, Args = newArgs };
        }
        if (node is BoundElement elementNode)
        {
            var newRecv = f(elementNode.Recv);
            var newIndex = f(elementNode.Index);
            if (newRecv == elementNode.Recv && newIndex == elementNode.Index) return node;
            return elementNode with { Recv = newRecv, Index = newIndex };
        }
        if (node is BoundBuiltinMember builtinmemberNode)
        {
            var newRecv = f(builtinmemberNode.Recv);
            if (newRecv == builtinmemberNode.Recv) return node;
            return builtinmemberNode with { Recv = newRecv };
        }
        if (node is BoundBuiltinCall builtincallNode)
        {
            var newRecv = builtincallNode.Recv != null ? f(builtincallNode.Recv) : null;
            var newArgs = Map(builtincallNode.Args, f);
            if (newRecv == builtincallNode.Recv && newArgs == builtincallNode.Args) return node;
            return builtincallNode with { Recv = newRecv, Args = newArgs };
        }
        if (node is BoundOutCall outcallNode)
        {
            var newCall = f(outcallNode.Call);
            var newOuts = Map(outcallNode.Outs, f);
            if (newCall == outcallNode.Call && newOuts == outcallNode.Outs) return node;
            return outcallNode with { Call = newCall, Outs = newOuts };
        }
        if (node is BoundDiscard) return node;
        if (node is BoundNew newNode)
        {
            var newArgs = Map(newNode.Args, f);
            if (newArgs == newNode.Args) return node;
            return newNode with { Args = newArgs };
        }
        if (node is BoundRecord recordNode)
        {
            var newValues = Map(recordNode.Values, f);
            if (newValues == recordNode.Values) return node;
            return recordNode with { Values = newValues };
        }
        if (node is BoundHostOperator hostoperatorNode)
        {
            var newOperands = Map(hostoperatorNode.Operands, f);
            if (newOperands == hostoperatorNode.Operands) return node;
            return hostoperatorNode with { Operands = newOperands };
        }
        if (node is BoundWith withNode)
        {
            var newSrc = f(withNode.Src);
            var newValues = Map(withNode.Values, f);
            if (newSrc == withNode.Src && newValues == withNode.Values) return node;
            return withNode with { Src = newSrc, Values = newValues };
        }
        if (node is BoundNewCollection) return node;
        if (node is BoundItems itemsNode)
        {
            var newItems = Map(itemsNode.Items, f);
            if (newItems == itemsNode.Items) return node;
            return itemsNode with { Items = newItems };
        }
        if (node is BoundEntries entriesNode)
        {
            var newPairs = Map(entriesNode.Pairs, f);
            if (newPairs == entriesNode.Pairs) return node;
            return entriesNode with { Pairs = newPairs };
        }
        if (node is BoundListCopy listcopyNode)
        {
            var newSource = f(listcopyNode.Source);
            if (newSource == listcopyNode.Source) return node;
            return listcopyNode with { Source = newSource };
        }
        if (node is BoundNewArray newarrayNode)
        {
            var newLength = f(newarrayNode.Length);
            if (newLength == newarrayNode.Length) return node;
            return newarrayNode with { Length = newLength };
        }
        if (node is BoundBinary binaryNode)
        {
            var newL = f(binaryNode.L);
            var newR = f(binaryNode.R);
            if (newL == binaryNode.L && newR == binaryNode.R) return node;
            return binaryNode with { L = newL, R = newR };
        }
        if (node is BoundUnary unaryNode)
        {
            var newE = f(unaryNode.E);
            if (newE == unaryNode.E) return node;
            return unaryNode with { E = newE };
        }
        if (node is BoundLifted liftedNode)
        {
            var newL = f(liftedNode.L);
            var newR = f(liftedNode.R);
            if (newL == liftedNode.L && newR == liftedNode.R) return node;
            return liftedNode with { L = newL, R = newR };
        }
        if (node is BoundLiftedUnary liftedunaryNode)
        {
            var newE = f(liftedunaryNode.E);
            if (newE == liftedunaryNode.E) return node;
            return liftedunaryNode with { E = newE };
        }
        if (node is BoundConversion conversionNode)
        {
            var newE = f(conversionNode.E);
            if (newE == conversionNode.E) return node;
            return conversionNode with { E = newE };
        }
        if (node is BoundFormat formatNode)
        {
            var newE = f(formatNode.E);
            if (newE == formatNode.E) return node;
            return formatNode with { E = newE };
        }
        if (node is BoundPad padNode)
        {
            var newE = f(padNode.E);
            if (newE == padNode.E) return node;
            return padNode with { E = newE };
        }
        if (node is BoundConditional conditionalNode)
        {
            var newCond = f(conditionalNode.Cond);
            var newWhenTrue = f(conditionalNode.WhenTrue);
            var newWhenFalse = f(conditionalNode.WhenFalse);
            if (newCond == conditionalNode.Cond && newWhenTrue == conditionalNode.WhenTrue && newWhenFalse == conditionalNode.WhenFalse) return node;
            return conditionalNode with { Cond = newCond, WhenTrue = newWhenTrue, WhenFalse = newWhenFalse };
        }
        if (node is BoundAssign assignNode)
        {
            var newTarget = f(assignNode.Target);
            var newValue = f(assignNode.Value);
            if (newTarget == assignNode.Target && newValue == assignNode.Value) return node;
            return assignNode with { Target = newTarget, Value = newValue };
        }
        if (node is BoundCompoundAssign compoundassignNode)
        {
            var newTarget = f(compoundassignNode.Target);
            var newValue = f(compoundassignNode.Value);
            if (newTarget == compoundassignNode.Target && newValue == compoundassignNode.Value) return node;
            return compoundassignNode with { Target = newTarget, Value = newValue };
        }
        if (node is BoundNonNull nonnullNode)
        {
            var newE = f(nonnullNode.E);
            if (newE == nonnullNode.E) return node;
            return nonnullNode with { E = newE };
        }
        if (node is BoundTypeTest typetestNode)
        {
            var newE = f(typetestNode.E);
            if (newE == typetestNode.E) return node;
            return typetestNode with { E = newE };
        }
        if (node is BoundLambda) return node;
        if (node is BoundMethodGroup) return node;
        if (node is BoundTuple tupleNode)
        {
            var newItems = Map(tupleNode.Items, f);
            if (newItems == tupleNode.Items) return node;
            return tupleNode with { Items = newItems };
        }
        if (node is BoundDefault) return node;
        if (node is BoundCopy copyNode)
        {
            var newE = f(copyNode.E);
            if (newE == copyNode.E) return node;
            return copyNode with { E = newE };
        }
        if (node is BoundInvoke invokeNode)
        {
            var newCallee = f(invokeNode.Callee);
            var newArgs = Map(invokeNode.Args, f);
            if (newCallee == invokeNode.Callee && newArgs == invokeNode.Args) return node;
            return invokeNode with { Callee = newCallee, Args = newArgs };
        }
        if (node is BoundSequence sequenceNode)
        {
            var newValue = f(sequenceNode.Value);
            if (newValue == sequenceNode.Value) return node;
            return sequenceNode with { Value = newValue };
        }
        if (node is BoundIs isNode)
        {
            var newInput = f(isNode.Input);
            if (newInput == isNode.Input) return node;
            return isNode with { Input = newInput };
        }
        if (node is BoundSwitchValue switchvalueNode)
        {
            var newInput = f(switchvalueNode.Input);
            if (newInput == switchvalueNode.Input) return node;
            return switchvalueNode with { Input = newInput };
        }
        return node;
    }

    /// <summary>The list with each expression replaced by what f gives for it. The list itself when f gives every expression back.</summary>
    public static List<BoundExpr> Map(List<BoundExpr> list, System.Func<BoundExpr, BoundExpr> f)
    {
        List<BoundExpr>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = f(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<BoundExpr>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }
}
