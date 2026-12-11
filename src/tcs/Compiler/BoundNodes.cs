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
        else if (node is BoundConversion conversionNode)
        {
            r.Add(conversionNode.E);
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
        return r;
    }
}
