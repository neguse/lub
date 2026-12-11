// Generated from Compiler/Bound.cs by Compiler/gen-boundnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

public static class BoundNodes
{
    /// <summary>The child expressions of an expression, in the order they are evaluated.</summary>
    public static List<BoundExpr> Operands(BoundExpr node)
    {
        var r = new List<BoundExpr>();
        if (node is BoundField fieldNode)
        {
            r.Add(fieldNode.Recv);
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
        else if (node is BoundTuple tupleNode)
        {
            foreach (var x in tupleNode.Items) r.Add(x);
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

    /// <summary>The expression with each child expression replaced by what f gives for it, in the order they are evaluated.</summary>
    public static BoundExpr MapOperands(BoundExpr node, System.Func<BoundExpr, BoundExpr> f)
    {
        if (node is BoundField fieldNode)
        {
            var newRecv = f(fieldNode.Recv);
            return fieldNode with { Recv = newRecv };
        }
        if (node is BoundProperty propertyNode)
        {
            var newRecv = propertyNode.Recv != null ? f(propertyNode.Recv) : null;
            return propertyNode with { Recv = newRecv };
        }
        if (node is BoundCall callNode)
        {
            var newRecv = callNode.Recv != null ? f(callNode.Recv) : null;
            var newArgs = new List<BoundExpr>();
            foreach (var x in callNode.Args) newArgs.Add(f(x));
            return callNode with { Recv = newRecv, Args = newArgs };
        }
        if (node is BoundElement elementNode)
        {
            var newRecv = f(elementNode.Recv);
            var newIndex = f(elementNode.Index);
            return elementNode with { Recv = newRecv, Index = newIndex };
        }
        if (node is BoundBuiltinMember builtinmemberNode)
        {
            var newRecv = f(builtinmemberNode.Recv);
            return builtinmemberNode with { Recv = newRecv };
        }
        if (node is BoundBuiltinCall builtincallNode)
        {
            var newRecv = builtincallNode.Recv != null ? f(builtincallNode.Recv) : null;
            var newArgs = new List<BoundExpr>();
            foreach (var x in builtincallNode.Args) newArgs.Add(f(x));
            return builtincallNode with { Recv = newRecv, Args = newArgs };
        }
        if (node is BoundOutCall outcallNode)
        {
            var newCall = f(outcallNode.Call);
            var newOuts = new List<BoundExpr>();
            foreach (var x in outcallNode.Outs) newOuts.Add(f(x));
            return outcallNode with { Call = newCall, Outs = newOuts };
        }
        if (node is BoundNew newNode)
        {
            var newArgs = new List<BoundExpr>();
            foreach (var x in newNode.Args) newArgs.Add(f(x));
            return newNode with { Args = newArgs };
        }
        if (node is BoundRecord recordNode)
        {
            var newValues = new List<BoundExpr>();
            foreach (var x in recordNode.Values) newValues.Add(f(x));
            return recordNode with { Values = newValues };
        }
        if (node is BoundHostOperator hostoperatorNode)
        {
            var newOperands = new List<BoundExpr>();
            foreach (var x in hostoperatorNode.Operands) newOperands.Add(f(x));
            return hostoperatorNode with { Operands = newOperands };
        }
        if (node is BoundWith withNode)
        {
            var newSrc = f(withNode.Src);
            var newValues = new List<BoundExpr>();
            foreach (var x in withNode.Values) newValues.Add(f(x));
            return withNode with { Src = newSrc, Values = newValues };
        }
        if (node is BoundItems itemsNode)
        {
            var newItems = new List<BoundExpr>();
            foreach (var x in itemsNode.Items) newItems.Add(f(x));
            return itemsNode with { Items = newItems };
        }
        if (node is BoundEntries entriesNode)
        {
            var newPairs = new List<BoundExpr>();
            foreach (var x in entriesNode.Pairs) newPairs.Add(f(x));
            return entriesNode with { Pairs = newPairs };
        }
        if (node is BoundListCopy listcopyNode)
        {
            var newSource = f(listcopyNode.Source);
            return listcopyNode with { Source = newSource };
        }
        if (node is BoundNewArray newarrayNode)
        {
            var newLength = f(newarrayNode.Length);
            return newarrayNode with { Length = newLength };
        }
        if (node is BoundBinary binaryNode)
        {
            var newL = f(binaryNode.L);
            var newR = f(binaryNode.R);
            return binaryNode with { L = newL, R = newR };
        }
        if (node is BoundUnary unaryNode)
        {
            var newE = f(unaryNode.E);
            return unaryNode with { E = newE };
        }
        if (node is BoundLifted liftedNode)
        {
            var newL = f(liftedNode.L);
            var newR = f(liftedNode.R);
            return liftedNode with { L = newL, R = newR };
        }
        if (node is BoundLiftedUnary liftedunaryNode)
        {
            var newE = f(liftedunaryNode.E);
            return liftedunaryNode with { E = newE };
        }
        if (node is BoundConversion conversionNode)
        {
            var newE = f(conversionNode.E);
            return conversionNode with { E = newE };
        }
        if (node is BoundFormat formatNode)
        {
            var newE = f(formatNode.E);
            return formatNode with { E = newE };
        }
        if (node is BoundPad padNode)
        {
            var newE = f(padNode.E);
            return padNode with { E = newE };
        }
        if (node is BoundConditional conditionalNode)
        {
            var newCond = f(conditionalNode.Cond);
            var newWhenTrue = f(conditionalNode.WhenTrue);
            var newWhenFalse = f(conditionalNode.WhenFalse);
            return conditionalNode with { Cond = newCond, WhenTrue = newWhenTrue, WhenFalse = newWhenFalse };
        }
        if (node is BoundAssign assignNode)
        {
            var newTarget = f(assignNode.Target);
            var newValue = f(assignNode.Value);
            return assignNode with { Target = newTarget, Value = newValue };
        }
        if (node is BoundCompoundAssign compoundassignNode)
        {
            var newTarget = f(compoundassignNode.Target);
            var newValue = f(compoundassignNode.Value);
            return compoundassignNode with { Target = newTarget, Value = newValue };
        }
        if (node is BoundNonNull nonnullNode)
        {
            var newE = f(nonnullNode.E);
            return nonnullNode with { E = newE };
        }
        if (node is BoundTypeTest typetestNode)
        {
            var newE = f(typetestNode.E);
            return typetestNode with { E = newE };
        }
        if (node is BoundTuple tupleNode)
        {
            var newItems = new List<BoundExpr>();
            foreach (var x in tupleNode.Items) newItems.Add(f(x));
            return tupleNode with { Items = newItems };
        }
        if (node is BoundCopy copyNode)
        {
            var newE = f(copyNode.E);
            return copyNode with { E = newE };
        }
        if (node is BoundInvoke invokeNode)
        {
            var newCallee = f(invokeNode.Callee);
            var newArgs = new List<BoundExpr>();
            foreach (var x in invokeNode.Args) newArgs.Add(f(x));
            return invokeNode with { Callee = newCallee, Args = newArgs };
        }
        if (node is BoundSequence sequenceNode)
        {
            var newValue = f(sequenceNode.Value);
            return sequenceNode with { Value = newValue };
        }
        if (node is BoundIs isNode)
        {
            var newInput = f(isNode.Input);
            return isNode with { Input = newInput };
        }
        if (node is BoundSwitchValue switchvalueNode)
        {
            var newInput = f(switchvalueNode.Input);
            return switchvalueNode with { Input = newInput };
        }
        return node;
    }
}
