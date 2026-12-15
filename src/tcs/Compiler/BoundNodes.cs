// Generated from Compiler/Bound.cs by Compiler/gen-boundnodes.py. Do not edit by hand.
using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

public static class BoundNodes
{
    /// <summary>The child expressions of an expression, in the order they are evaluated.</summary>
    public static List<BoundExpr> Operands(BoundExpr node)
    {
        var r = new List<BoundExpr>();
        if (node is LocalPlace)
        {
        }
        else if (node is BoundConst)
        {
        }
        else if (node is FieldPlace fieldplaceNode)
        {
            r.Add(fieldplaceNode.Recv);
        }
        else if (node is BoundBinary binaryNode)
        {
            r.Add(binaryNode.L);
            r.Add(binaryNode.R);
        }
        else if (node is BoundCall callNode)
        {
            if (callNode.Recv != null) r.Add(callNode.Recv);
            foreach (var x in callNode.Args) r.Add(x);
        }
        else if (node is ThisValue)
        {
        }
        else if (node is BoundAssign assignNode)
        {
            r.Add(assignNode.Target);
            r.Add(assignNode.Value);
        }
        else if (node is BoundNonNull nonnullNode)
        {
            r.Add(nonnullNode.E);
        }
        else if (node is PropertyPlace propertyplaceNode)
        {
            if (propertyplaceNode.Recv != null) r.Add(propertyplaceNode.Recv);
        }
        else if (node is BoundBuiltinCall builtincallNode)
        {
            if (builtincallNode.Recv != null) r.Add(builtincallNode.Recv);
            foreach (var x in builtincallNode.Args) r.Add(x);
        }
        else if (node is ElementPlace elementplaceNode)
        {
            r.Add(elementplaceNode.Recv);
            r.Add(elementplaceNode.Index);
        }
        else if (node is BoundConversion conversionNode)
        {
            r.Add(conversionNode.E);
        }
        else if (node is BoundNew newNode)
        {
            foreach (var x in newNode.Args) r.Add(x);
        }
        else if (node is BoundIsPattern ispatternNode)
        {
            r.Add(ispatternNode.Input);
        }
        else if (node is BoundUnary unaryNode)
        {
            r.Add(unaryNode.E);
        }
        else if (node is BoundBuiltinMember builtinmemberNode)
        {
            r.Add(builtinmemberNode.Recv);
        }
        else if (node is BoundConditional conditionalNode)
        {
            r.Add(conditionalNode.Cond);
            r.Add(conditionalNode.WhenTrue);
            r.Add(conditionalNode.WhenFalse);
        }
        else if (node is BoundNewCollection)
        {
        }
        else if (node is StaticPlace)
        {
        }
        else if (node is BoundCompoundAssign compoundassignNode)
        {
            r.Add(compoundassignNode.Target);
            r.Add(compoundassignNode.Value);
        }
        else if (node is BoundWith withNode)
        {
            r.Add(withNode.Src);
            foreach (var x in withNode.Values) r.Add(x);
        }
        else if (node is BoundOutCall outcallNode)
        {
            r.Add(outcallNode.Call);
            foreach (var x in outcallNode.Outs) r.Add(x);
        }
        else if (node is BoundInvoke invokeNode)
        {
            r.Add(invokeNode.Callee);
            foreach (var x in invokeNode.Args) r.Add(x);
        }
        else if (node is ThisPlace)
        {
        }
        else if (node is IndexerPlace indexerplaceNode)
        {
            r.Add(indexerplaceNode.Recv);
            r.Add(indexerplaceNode.Index);
        }
        else if (node is CellPlace)
        {
        }
        else if (node is StructFieldPlace structfieldplaceNode)
        {
            r.Add(structfieldplaceNode.Recv);
        }
        else if (node is DiscardPlace)
        {
        }
        else if (node is PlaceArg placeargNode)
        {
            r.Add(placeargNode.Place);
        }
        else if (node is BoundRecord recordNode)
        {
            foreach (var x in recordNode.Values) r.Add(x);
        }
        else if (node is BoundHostOperator hostoperatorNode)
        {
            foreach (var x in hostoperatorNode.Operands) r.Add(x);
        }
        else if (node is BoundObjectInit objectinitNode)
        {
            r.Add(objectinitNode.Source);
        }
        else if (node is BoundClone cloneNode)
        {
            r.Add(cloneNode.E);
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
        else if (node is BoundCount countNode)
        {
            r.Add(countNode.E);
        }
        else if (node is BoundNewArray newarrayNode)
        {
            r.Add(newarrayNode.Length);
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
        else if (node is BoundCoalesce coalesceNode)
        {
            r.Add(coalesceNode.L);
            r.Add(coalesceNode.R);
        }
        else if (node is BoundConditionalAccess conditionalaccessNode)
        {
            r.Add(conditionalaccessNode.Recv);
            r.Add(conditionalaccessNode.WhenNotNull);
        }
        else if (node is BoundFormat formatNode)
        {
            r.Add(formatNode.E);
        }
        else if (node is BoundPad padNode)
        {
            r.Add(padNode.E);
        }
        else if (node is BoundInterpolation interpolationNode)
        {
            foreach (var x in interpolationNode.Parts) r.Add(x);
        }
        else if (node is BoundInterpHole interpholeNode)
        {
            r.Add(interpholeNode.Value);
        }
        else if (node is BoundTypeTest typetestNode)
        {
            r.Add(typetestNode.E);
        }
        else if (node is BoundLambda)
        {
        }
        else if (node is BoundMakeClosure)
        {
        }
        else if (node is BoundMethodGroup)
        {
        }
        else if (node is BoundOp opNode)
        {
            foreach (var x in opNode.Args) r.Add(x);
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
        else if (node is BoundGet getNode)
        {
            if (getNode.Recv != null) r.Add(getNode.Recv);
        }
        else if (node is BoundSet setNode)
        {
            if (setNode.Recv != null) r.Add(setNode.Recv);
            r.Add(setNode.Value);
        }
        else if (node is BoundBox boxNode)
        {
            r.Add(boxNode.E);
        }
        else if (node is BoundUnbox unboxNode)
        {
            r.Add(unboxNode.E);
        }
        else if (node is BoundUpcast upcastNode)
        {
            r.Add(upcastNode.E);
        }
        else if (node is BoundCast castNode)
        {
            r.Add(castNode.E);
        }
        else if (node is BoundAs asNode)
        {
            r.Add(asNode.E);
        }
        else if (node is BoundNumConvert numconvertNode)
        {
            r.Add(numconvertNode.E);
        }
        else if (node is BoundNullableWrap nullablewrapNode)
        {
            r.Add(nullablewrapNode.E);
        }
        else if (node is BoundNullableValue nullablevalueNode)
        {
            r.Add(nullablevalueNode.E);
        }
        else if (node is BoundEquality equalityNode)
        {
            r.Add(equalityNode.L);
            r.Add(equalityNode.R);
        }
        else if (node is BoundEqualityFunction)
        {
        }
        else if (node is BoundSequence sequenceNode)
        {
            r.Add(sequenceNode.Value);
        }
        else if (node is BoundSwitchExpr switchexprNode)
        {
            r.Add(switchexprNode.Input);
        }
        return r;
    }

    /// <summary>Gives each child of a node to f, in the order of the record members: the expressions, statements, patterns and blocks it has,
    /// and its parts (an arm, a case, a section, a member of a property pattern). The body of a function value is a child. A walk of every node uses this: it makes no list for a node.</summary>
    public static void Each(object node, System.Action<object> f)
    {
        if (node is LocalPlace)
        {
        }
        else if (node is BoundConst)
        {
        }
        else if (node is FieldPlace fieldplaceNode)
        {
            f(fieldplaceNode.Recv);
        }
        else if (node is BoundBinary binaryNode)
        {
            f(binaryNode.L);
            f(binaryNode.R);
        }
        else if (node is BoundBlock blockNode)
        {
            foreach (var x in blockNode.Stats) f(x);
        }
        else if (node is BoundCall callNode)
        {
            if (callNode.Recv != null) f(callNode.Recv);
            foreach (var x in callNode.Args) f(x);
        }
        else if (node is ThisValue)
        {
        }
        else if (node is BoundExprStat exprstatNode)
        {
            f(exprstatNode.E);
        }
        else if (node is BoundReturn returnNode)
        {
            if (returnNode.Value != null) f(returnNode.Value);
        }
        else if (node is BoundIf ifNode)
        {
            f(ifNode.Cond);
            f(ifNode.Then);
            if (ifNode.Else != null) f(ifNode.Else);
        }
        else if (node is BoundLocalDecl localdeclNode)
        {
            if (localdeclNode.Init != null) f(localdeclNode.Init);
        }
        else if (node is BoundAssign assignNode)
        {
            f(assignNode.Target);
            f(assignNode.Value);
        }
        else if (node is BoundNonNull nonnullNode)
        {
            f(nonnullNode.E);
        }
        else if (node is PropertyPlace propertyplaceNode)
        {
            if (propertyplaceNode.Recv != null) f(propertyplaceNode.Recv);
        }
        else if (node is BoundBuiltinCall builtincallNode)
        {
            if (builtincallNode.Recv != null) f(builtincallNode.Recv);
            foreach (var x in builtincallNode.Args) f(x);
        }
        else if (node is ElementPlace elementplaceNode)
        {
            f(elementplaceNode.Recv);
            f(elementplaceNode.Index);
        }
        else if (node is BoundConversion conversionNode)
        {
            f(conversionNode.E);
        }
        else if (node is BoundCase caseNode)
        {
            f(caseNode.Pattern);
            if (caseNode.When != null) f(caseNode.When);
        }
        else if (node is BoundTypePattern)
        {
        }
        else if (node is BoundNew newNode)
        {
            foreach (var x in newNode.Args) f(x);
        }
        else if (node is BoundConstPattern constpatternNode)
        {
            f(constpatternNode.Value);
        }
        else if (node is BoundIsPattern ispatternNode)
        {
            f(ispatternNode.Input);
            f(ispatternNode.Pattern);
        }
        else if (node is BoundSwitchSection switchsectionNode)
        {
            foreach (var x in switchsectionNode.Cases) f(x);
            f(switchsectionNode.Body);
        }
        else if (node is BoundUnary unaryNode)
        {
            f(unaryNode.E);
        }
        else if (node is BoundBuiltinMember builtinmemberNode)
        {
            f(builtinmemberNode.Recv);
        }
        else if (node is BoundConditional conditionalNode)
        {
            f(conditionalNode.Cond);
            f(conditionalNode.WhenTrue);
            f(conditionalNode.WhenFalse);
        }
        else if (node is BoundForeach foreachNode)
        {
            f(foreachNode.Collection);
            f(foreachNode.Body);
        }
        else if (node is BoundNewCollection)
        {
        }
        else if (node is StaticPlace)
        {
        }
        else if (node is BoundCompoundAssign compoundassignNode)
        {
            f(compoundassignNode.Target);
            f(compoundassignNode.Value);
        }
        else if (node is BoundWhile whileNode)
        {
            f(whileNode.Cond);
            f(whileNode.Body);
            if (whileNode.Step != null) f(whileNode.Step);
        }
        else if (node is BoundBreak)
        {
        }
        else if (node is BoundScope scopeNode)
        {
            f(scopeNode.Body);
        }
        else if (node is BoundContinue)
        {
        }
        else if (node is BoundWith withNode)
        {
            f(withNode.Src);
            foreach (var x in withNode.Values) f(x);
        }
        else if (node is BoundSwitch switchNode)
        {
            f(switchNode.Input);
            foreach (var x in switchNode.Sections) f(x);
        }
        else if (node is BoundOutCall outcallNode)
        {
            f(outcallNode.Call);
            foreach (var x in outcallNode.Outs) f(x);
        }
        else if (node is BoundInvoke invokeNode)
        {
            f(invokeNode.Callee);
            foreach (var x in invokeNode.Args) f(x);
        }
        else if (node is ThisPlace)
        {
        }
        else if (node is IndexerPlace indexerplaceNode)
        {
            f(indexerplaceNode.Recv);
            f(indexerplaceNode.Index);
        }
        else if (node is CellPlace)
        {
        }
        else if (node is StructFieldPlace structfieldplaceNode)
        {
            f(structfieldplaceNode.Recv);
        }
        else if (node is DiscardPlace)
        {
        }
        else if (node is PlaceArg placeargNode)
        {
            f(placeargNode.Place);
        }
        else if (node is BoundRecord recordNode)
        {
            foreach (var x in recordNode.Values) f(x);
        }
        else if (node is BoundHostOperator hostoperatorNode)
        {
            foreach (var x in hostoperatorNode.Operands) f(x);
        }
        else if (node is BoundObjectInit objectinitNode)
        {
            f(objectinitNode.Source);
            foreach (var x in objectinitNode.Inits) f(x);
        }
        else if (node is BoundClone cloneNode)
        {
            f(cloneNode.E);
        }
        else if (node is BoundItems itemsNode)
        {
            foreach (var x in itemsNode.Items) f(x);
        }
        else if (node is BoundEntries entriesNode)
        {
            foreach (var x in entriesNode.Pairs) f(x);
        }
        else if (node is BoundListCopy listcopyNode)
        {
            f(listcopyNode.Source);
        }
        else if (node is BoundCount countNode)
        {
            f(countNode.E);
        }
        else if (node is BoundNewArray newarrayNode)
        {
            f(newarrayNode.Length);
        }
        else if (node is BoundLifted liftedNode)
        {
            f(liftedNode.L);
            f(liftedNode.R);
        }
        else if (node is BoundLiftedUnary liftedunaryNode)
        {
            f(liftedunaryNode.E);
        }
        else if (node is BoundCoalesce coalesceNode)
        {
            f(coalesceNode.L);
            f(coalesceNode.R);
        }
        else if (node is BoundConditionalAccess conditionalaccessNode)
        {
            f(conditionalaccessNode.Recv);
            f(conditionalaccessNode.WhenNotNull);
        }
        else if (node is BoundFormat formatNode)
        {
            f(formatNode.E);
        }
        else if (node is BoundPad padNode)
        {
            f(padNode.E);
        }
        else if (node is BoundInterpolation interpolationNode)
        {
            foreach (var x in interpolationNode.Parts) f(x);
        }
        else if (node is BoundInterpHole interpholeNode)
        {
            f(interpholeNode.Value);
        }
        else if (node is BoundTypeTest typetestNode)
        {
            f(typetestNode.E);
        }
        else if (node is BoundLambda lambdaNode)
        {
            f(lambdaNode.Body);
        }
        else if (node is BoundMakeClosure)
        {
        }
        else if (node is BoundMethodGroup)
        {
        }
        else if (node is BoundOp opNode)
        {
            foreach (var x in opNode.Args) f(x);
        }
        else if (node is BoundTuple tupleNode)
        {
            foreach (var x in tupleNode.Items) f(x);
        }
        else if (node is BoundDefault)
        {
        }
        else if (node is BoundCopy copyNode)
        {
            f(copyNode.E);
        }
        else if (node is BoundGet getNode)
        {
            if (getNode.Recv != null) f(getNode.Recv);
        }
        else if (node is BoundSet setNode)
        {
            if (setNode.Recv != null) f(setNode.Recv);
            f(setNode.Value);
        }
        else if (node is BoundBox boxNode)
        {
            f(boxNode.E);
        }
        else if (node is BoundUnbox unboxNode)
        {
            f(unboxNode.E);
        }
        else if (node is BoundUpcast upcastNode)
        {
            f(upcastNode.E);
        }
        else if (node is BoundCast castNode)
        {
            f(castNode.E);
        }
        else if (node is BoundAs asNode)
        {
            f(asNode.E);
        }
        else if (node is BoundNumConvert numconvertNode)
        {
            f(numconvertNode.E);
        }
        else if (node is BoundNullableWrap nullablewrapNode)
        {
            f(nullablewrapNode.E);
        }
        else if (node is BoundNullableValue nullablevalueNode)
        {
            f(nullablevalueNode.E);
        }
        else if (node is BoundEquality equalityNode)
        {
            f(equalityNode.L);
            f(equalityNode.R);
        }
        else if (node is BoundEqualityFunction)
        {
        }
        else if (node is BoundSequence sequenceNode)
        {
            foreach (var x in sequenceNode.Before) f(x);
            f(sequenceNode.Value);
        }
        else if (node is BoundSwitchExpr switchexprNode)
        {
            f(switchexprNode.Input);
            foreach (var x in switchexprNode.Arms) f(x);
        }
        else if (node is BoundSwitchArm switcharmNode)
        {
            f(switcharmNode.Case);
            f(switcharmNode.Value);
        }
        else if (node is BoundRelationalPattern relationalpatternNode)
        {
            f(relationalpatternNode.Value);
        }
        else if (node is BoundPropertyPattern propertypatternNode)
        {
            foreach (var x in propertypatternNode.Members) f(x);
        }
        else if (node is BoundMemberPattern memberpatternNode)
        {
            f(memberpatternNode.Pattern);
        }
        else if (node is BoundNotPattern notpatternNode)
        {
            f(notpatternNode.Pattern);
        }
        else if (node is BoundAndPattern andpatternNode)
        {
            f(andpatternNode.Left);
            f(andpatternNode.Right);
        }
        else if (node is BoundOrPattern orpatternNode)
        {
            f(orpatternNode.Left);
            f(orpatternNode.Right);
        }
        else if (node is BoundDiscardPattern)
        {
        }
        else if (node is BoundCellDecl celldeclNode)
        {
            if (celldeclNode.Init != null) f(celldeclNode.Init);
        }
        else if (node is BoundDoWhile dowhileNode)
        {
            f(dowhileNode.Body);
            f(dowhileNode.Cond);
        }
        else if (node is BoundDeconstruct deconstructNode)
        {
            foreach (var x in deconstructNode.Targets) f(x);
            f(deconstructNode.Before);
            foreach (var x in deconstructNode.Values) f(x);
        }
        else if (node is BoundLabeled labeledNode)
        {
            f(labeledNode.Body);
        }
        else if (node is BoundLoop loopNode)
        {
            f(loopNode.Body);
        }
        else if (node is BoundLeave)
        {
        }
        else if (node is BoundNoMatch)
        {
        }
    }

    /// <summary>The record name of a node.</summary>
    public static string Name(object node)
    {
        if (node is LocalPlace) return "LocalPlace";
        if (node is BoundConst) return "BoundConst";
        if (node is FieldPlace) return "FieldPlace";
        if (node is BoundBinary) return "BoundBinary";
        if (node is BoundBlock) return "BoundBlock";
        if (node is BoundCall) return "BoundCall";
        if (node is ThisValue) return "ThisValue";
        if (node is BoundExprStat) return "BoundExprStat";
        if (node is BoundReturn) return "BoundReturn";
        if (node is BoundIf) return "BoundIf";
        if (node is BoundLocalDecl) return "BoundLocalDecl";
        if (node is BoundAssign) return "BoundAssign";
        if (node is BoundNonNull) return "BoundNonNull";
        if (node is PropertyPlace) return "PropertyPlace";
        if (node is BoundBuiltinCall) return "BoundBuiltinCall";
        if (node is ElementPlace) return "ElementPlace";
        if (node is BoundConversion) return "BoundConversion";
        if (node is BoundCase) return "BoundCase";
        if (node is BoundTypePattern) return "BoundTypePattern";
        if (node is BoundNew) return "BoundNew";
        if (node is BoundConstPattern) return "BoundConstPattern";
        if (node is BoundIsPattern) return "BoundIsPattern";
        if (node is BoundSwitchSection) return "BoundSwitchSection";
        if (node is BoundUnary) return "BoundUnary";
        if (node is BoundBuiltinMember) return "BoundBuiltinMember";
        if (node is BoundConditional) return "BoundConditional";
        if (node is BoundForeach) return "BoundForeach";
        if (node is BoundNewCollection) return "BoundNewCollection";
        if (node is StaticPlace) return "StaticPlace";
        if (node is BoundCompoundAssign) return "BoundCompoundAssign";
        if (node is BoundWhile) return "BoundWhile";
        if (node is BoundBreak) return "BoundBreak";
        if (node is BoundScope) return "BoundScope";
        if (node is BoundContinue) return "BoundContinue";
        if (node is BoundWith) return "BoundWith";
        if (node is BoundSwitch) return "BoundSwitch";
        if (node is BoundOutCall) return "BoundOutCall";
        if (node is BoundInvoke) return "BoundInvoke";
        if (node is ThisPlace) return "ThisPlace";
        if (node is IndexerPlace) return "IndexerPlace";
        if (node is CellPlace) return "CellPlace";
        if (node is StructFieldPlace) return "StructFieldPlace";
        if (node is DiscardPlace) return "DiscardPlace";
        if (node is PlaceArg) return "PlaceArg";
        if (node is BoundRecord) return "BoundRecord";
        if (node is BoundHostOperator) return "BoundHostOperator";
        if (node is BoundObjectInit) return "BoundObjectInit";
        if (node is BoundClone) return "BoundClone";
        if (node is BoundItems) return "BoundItems";
        if (node is BoundEntries) return "BoundEntries";
        if (node is BoundListCopy) return "BoundListCopy";
        if (node is BoundCount) return "BoundCount";
        if (node is BoundNewArray) return "BoundNewArray";
        if (node is BoundLifted) return "BoundLifted";
        if (node is BoundLiftedUnary) return "BoundLiftedUnary";
        if (node is BoundCoalesce) return "BoundCoalesce";
        if (node is BoundConditionalAccess) return "BoundConditionalAccess";
        if (node is BoundFormat) return "BoundFormat";
        if (node is BoundPad) return "BoundPad";
        if (node is BoundInterpolation) return "BoundInterpolation";
        if (node is BoundInterpHole) return "BoundInterpHole";
        if (node is BoundTypeTest) return "BoundTypeTest";
        if (node is BoundLambda) return "BoundLambda";
        if (node is BoundMakeClosure) return "BoundMakeClosure";
        if (node is BoundMethodGroup) return "BoundMethodGroup";
        if (node is BoundOp) return "BoundOp";
        if (node is BoundTuple) return "BoundTuple";
        if (node is BoundDefault) return "BoundDefault";
        if (node is BoundCopy) return "BoundCopy";
        if (node is BoundGet) return "BoundGet";
        if (node is BoundSet) return "BoundSet";
        if (node is BoundBox) return "BoundBox";
        if (node is BoundUnbox) return "BoundUnbox";
        if (node is BoundUpcast) return "BoundUpcast";
        if (node is BoundCast) return "BoundCast";
        if (node is BoundAs) return "BoundAs";
        if (node is BoundNumConvert) return "BoundNumConvert";
        if (node is BoundNullableWrap) return "BoundNullableWrap";
        if (node is BoundNullableValue) return "BoundNullableValue";
        if (node is BoundEquality) return "BoundEquality";
        if (node is BoundEqualityFunction) return "BoundEqualityFunction";
        if (node is BoundSequence) return "BoundSequence";
        if (node is BoundSwitchExpr) return "BoundSwitchExpr";
        if (node is BoundSwitchArm) return "BoundSwitchArm";
        if (node is BoundRelationalPattern) return "BoundRelationalPattern";
        if (node is BoundPropertyPattern) return "BoundPropertyPattern";
        if (node is BoundMemberPattern) return "BoundMemberPattern";
        if (node is BoundNotPattern) return "BoundNotPattern";
        if (node is BoundAndPattern) return "BoundAndPattern";
        if (node is BoundOrPattern) return "BoundOrPattern";
        if (node is BoundDiscardPattern) return "BoundDiscardPattern";
        if (node is BoundCellDecl) return "BoundCellDecl";
        if (node is BoundDoWhile) return "BoundDoWhile";
        if (node is BoundDeconstruct) return "BoundDeconstruct";
        if (node is BoundLabeled) return "BoundLabeled";
        if (node is BoundLoop) return "BoundLoop";
        if (node is BoundLeave) return "BoundLeave";
        if (node is BoundNoMatch) return "BoundNoMatch";
        return "?";
    }
}

/// <summary>A pass that rewrites a tree: BoundRewrite gives it each child of a node, and makes the node again from what it gives back.</summary>
public interface BoundRewriter
{
    BoundExpr Expr(BoundExpr e);
    Place Place(Place p);
    BoundStat Stat(BoundStat s);
    BoundBlock Block(BoundBlock b);
    BoundPattern Pattern(BoundPattern p);
}

/// <summary>A node with each child replaced by what the rewriter gives for it, in the order of the record members. The node itself when the rewriter gives every child back,
/// so a pass that changes nothing in a part of a tree makes nothing for that part. The constant of a pattern is not given to the rewriter (it has no child).</summary>
public static class BoundRewrite
{
    public static BoundExpr Expr(BoundExpr e, BoundRewriter r)
    {
        if (e is LocalPlace) return e;
        if (e is BoundConst) return e;
        if (e is FieldPlace fieldplaceNode)
        {
            var newRecv = r.Expr(fieldplaceNode.Recv);
            if (newRecv == fieldplaceNode.Recv) return fieldplaceNode;
            return fieldplaceNode with { Recv = newRecv };
        }
        if (e is BoundBinary binaryNode)
        {
            var newL = r.Expr(binaryNode.L);
            var newR = r.Expr(binaryNode.R);
            if (newL == binaryNode.L && newR == binaryNode.R) return binaryNode;
            return binaryNode with { L = newL, R = newR };
        }
        if (e is BoundCall callNode)
        {
            var newRecv = callNode.Recv != null ? r.Expr(callNode.Recv) : null;
            var newArgs = Exprs(callNode.Args, r);
            if (newRecv == callNode.Recv && newArgs == callNode.Args) return callNode;
            return callNode with { Recv = newRecv, Args = newArgs };
        }
        if (e is ThisValue) return e;
        if (e is BoundAssign assignNode)
        {
            var newTarget = r.Place(assignNode.Target);
            var newValue = r.Expr(assignNode.Value);
            if (newTarget == assignNode.Target && newValue == assignNode.Value) return assignNode;
            return assignNode with { Target = newTarget, Value = newValue };
        }
        if (e is BoundNonNull nonnullNode)
        {
            var newE = r.Expr(nonnullNode.E);
            if (newE == nonnullNode.E) return nonnullNode;
            return nonnullNode with { E = newE };
        }
        if (e is PropertyPlace propertyplaceNode)
        {
            var newRecv = propertyplaceNode.Recv != null ? r.Expr(propertyplaceNode.Recv) : null;
            if (newRecv == propertyplaceNode.Recv) return propertyplaceNode;
            return propertyplaceNode with { Recv = newRecv };
        }
        if (e is BoundBuiltinCall builtincallNode)
        {
            var newRecv = builtincallNode.Recv != null ? r.Expr(builtincallNode.Recv) : null;
            var newArgs = Exprs(builtincallNode.Args, r);
            if (newRecv == builtincallNode.Recv && newArgs == builtincallNode.Args) return builtincallNode;
            return builtincallNode with { Recv = newRecv, Args = newArgs };
        }
        if (e is ElementPlace elementplaceNode)
        {
            var newRecv = r.Expr(elementplaceNode.Recv);
            var newIndex = r.Expr(elementplaceNode.Index);
            if (newRecv == elementplaceNode.Recv && newIndex == elementplaceNode.Index) return elementplaceNode;
            return elementplaceNode with { Recv = newRecv, Index = newIndex };
        }
        if (e is BoundConversion conversionNode)
        {
            var newE = r.Expr(conversionNode.E);
            if (newE == conversionNode.E) return conversionNode;
            return conversionNode with { E = newE };
        }
        if (e is BoundNew newNode)
        {
            var newArgs = Exprs(newNode.Args, r);
            if (newArgs == newNode.Args) return newNode;
            return newNode with { Args = newArgs };
        }
        if (e is BoundIsPattern ispatternNode)
        {
            var newInput = r.Expr(ispatternNode.Input);
            var newPattern = r.Pattern(ispatternNode.Pattern);
            if (newInput == ispatternNode.Input && newPattern == ispatternNode.Pattern) return ispatternNode;
            return ispatternNode with { Input = newInput, Pattern = newPattern };
        }
        if (e is BoundUnary unaryNode)
        {
            var newE = r.Expr(unaryNode.E);
            if (newE == unaryNode.E) return unaryNode;
            return unaryNode with { E = newE };
        }
        if (e is BoundBuiltinMember builtinmemberNode)
        {
            var newRecv = r.Expr(builtinmemberNode.Recv);
            if (newRecv == builtinmemberNode.Recv) return builtinmemberNode;
            return builtinmemberNode with { Recv = newRecv };
        }
        if (e is BoundConditional conditionalNode)
        {
            var newCond = r.Expr(conditionalNode.Cond);
            var newWhenTrue = r.Expr(conditionalNode.WhenTrue);
            var newWhenFalse = r.Expr(conditionalNode.WhenFalse);
            if (newCond == conditionalNode.Cond && newWhenTrue == conditionalNode.WhenTrue && newWhenFalse == conditionalNode.WhenFalse) return conditionalNode;
            return conditionalNode with { Cond = newCond, WhenTrue = newWhenTrue, WhenFalse = newWhenFalse };
        }
        if (e is BoundNewCollection) return e;
        if (e is StaticPlace) return e;
        if (e is BoundCompoundAssign compoundassignNode)
        {
            var newTarget = r.Place(compoundassignNode.Target);
            var newValue = r.Expr(compoundassignNode.Value);
            if (newTarget == compoundassignNode.Target && newValue == compoundassignNode.Value) return compoundassignNode;
            return compoundassignNode with { Target = newTarget, Value = newValue };
        }
        if (e is BoundWith withNode)
        {
            var newSrc = r.Expr(withNode.Src);
            var newValues = Exprs(withNode.Values, r);
            if (newSrc == withNode.Src && newValues == withNode.Values) return withNode;
            return withNode with { Src = newSrc, Values = newValues };
        }
        if (e is BoundOutCall outcallNode)
        {
            var newCall = r.Expr(outcallNode.Call);
            var newOuts = Places(outcallNode.Outs, r);
            if (newCall == outcallNode.Call && newOuts == outcallNode.Outs) return outcallNode;
            return outcallNode with { Call = newCall, Outs = newOuts };
        }
        if (e is BoundInvoke invokeNode)
        {
            var newCallee = r.Expr(invokeNode.Callee);
            var newArgs = Exprs(invokeNode.Args, r);
            if (newCallee == invokeNode.Callee && newArgs == invokeNode.Args) return invokeNode;
            return invokeNode with { Callee = newCallee, Args = newArgs };
        }
        if (e is ThisPlace) return e;
        if (e is IndexerPlace indexerplaceNode)
        {
            var newRecv = r.Expr(indexerplaceNode.Recv);
            var newIndex = r.Expr(indexerplaceNode.Index);
            if (newRecv == indexerplaceNode.Recv && newIndex == indexerplaceNode.Index) return indexerplaceNode;
            return indexerplaceNode with { Recv = newRecv, Index = newIndex };
        }
        if (e is StructFieldPlace structfieldplaceNode)
        {
            var newRecv = r.Expr(structfieldplaceNode.Recv);
            if (newRecv == structfieldplaceNode.Recv) return structfieldplaceNode;
            return structfieldplaceNode with { Recv = newRecv };
        }
        if (e is PlaceArg placeargNode)
        {
            var newPlace = r.Place(placeargNode.Place);
            if (newPlace == placeargNode.Place) return placeargNode;
            return placeargNode with { Place = newPlace };
        }
        if (e is BoundRecord recordNode)
        {
            var newValues = Exprs(recordNode.Values, r);
            if (newValues == recordNode.Values) return recordNode;
            return recordNode with { Values = newValues };
        }
        if (e is BoundHostOperator hostoperatorNode)
        {
            var newOperands = Exprs(hostoperatorNode.Operands, r);
            if (newOperands == hostoperatorNode.Operands) return hostoperatorNode;
            return hostoperatorNode with { Operands = newOperands };
        }
        if (e is BoundObjectInit objectinitNode)
        {
            var newSource = r.Expr(objectinitNode.Source);
            var newInits = Stats(objectinitNode.Inits, r);
            if (newSource == objectinitNode.Source && newInits == objectinitNode.Inits) return objectinitNode;
            return objectinitNode with { Source = newSource, Inits = newInits };
        }
        if (e is BoundClone cloneNode)
        {
            var newE = r.Expr(cloneNode.E);
            if (newE == cloneNode.E) return cloneNode;
            return cloneNode with { E = newE };
        }
        if (e is BoundItems itemsNode)
        {
            var newItems = Exprs(itemsNode.Items, r);
            if (newItems == itemsNode.Items) return itemsNode;
            return itemsNode with { Items = newItems };
        }
        if (e is BoundEntries entriesNode)
        {
            var newPairs = Exprs(entriesNode.Pairs, r);
            if (newPairs == entriesNode.Pairs) return entriesNode;
            return entriesNode with { Pairs = newPairs };
        }
        if (e is BoundListCopy listcopyNode)
        {
            var newSource = r.Expr(listcopyNode.Source);
            if (newSource == listcopyNode.Source) return listcopyNode;
            return listcopyNode with { Source = newSource };
        }
        if (e is BoundCount countNode)
        {
            var newE = r.Expr(countNode.E);
            if (newE == countNode.E) return countNode;
            return countNode with { E = newE };
        }
        if (e is BoundNewArray newarrayNode)
        {
            var newLength = r.Expr(newarrayNode.Length);
            if (newLength == newarrayNode.Length) return newarrayNode;
            return newarrayNode with { Length = newLength };
        }
        if (e is BoundLifted liftedNode)
        {
            var newL = r.Expr(liftedNode.L);
            var newR = r.Expr(liftedNode.R);
            if (newL == liftedNode.L && newR == liftedNode.R) return liftedNode;
            return liftedNode with { L = newL, R = newR };
        }
        if (e is BoundLiftedUnary liftedunaryNode)
        {
            var newE = r.Expr(liftedunaryNode.E);
            if (newE == liftedunaryNode.E) return liftedunaryNode;
            return liftedunaryNode with { E = newE };
        }
        if (e is BoundCoalesce coalesceNode)
        {
            var newL = r.Expr(coalesceNode.L);
            var newR = r.Expr(coalesceNode.R);
            if (newL == coalesceNode.L && newR == coalesceNode.R) return coalesceNode;
            return coalesceNode with { L = newL, R = newR };
        }
        if (e is BoundConditionalAccess conditionalaccessNode)
        {
            var newRecv = r.Expr(conditionalaccessNode.Recv);
            var newWhenNotNull = r.Expr(conditionalaccessNode.WhenNotNull);
            if (newRecv == conditionalaccessNode.Recv && newWhenNotNull == conditionalaccessNode.WhenNotNull) return conditionalaccessNode;
            return conditionalaccessNode with { Recv = newRecv, WhenNotNull = newWhenNotNull };
        }
        if (e is BoundFormat formatNode)
        {
            var newE = r.Expr(formatNode.E);
            if (newE == formatNode.E) return formatNode;
            return formatNode with { E = newE };
        }
        if (e is BoundPad padNode)
        {
            var newE = r.Expr(padNode.E);
            if (newE == padNode.E) return padNode;
            return padNode with { E = newE };
        }
        if (e is BoundInterpolation interpolationNode)
        {
            var newParts = Exprs(interpolationNode.Parts, r);
            if (newParts == interpolationNode.Parts) return interpolationNode;
            return interpolationNode with { Parts = newParts };
        }
        if (e is BoundInterpHole interpholeNode)
        {
            var newValue = r.Expr(interpholeNode.Value);
            if (newValue == interpholeNode.Value) return interpholeNode;
            return interpholeNode with { Value = newValue };
        }
        if (e is BoundTypeTest typetestNode)
        {
            var newE = r.Expr(typetestNode.E);
            if (newE == typetestNode.E) return typetestNode;
            return typetestNode with { E = newE };
        }
        if (e is BoundLambda lambdaNode)
        {
            var newBody = r.Block(lambdaNode.Body);
            if (newBody.Stats == lambdaNode.Body.Stats) return lambdaNode;
            return lambdaNode with { Body = newBody };
        }
        if (e is BoundOp opNode)
        {
            var newArgs = Exprs(opNode.Args, r);
            if (newArgs == opNode.Args) return opNode;
            return opNode with { Args = newArgs };
        }
        if (e is BoundTuple tupleNode)
        {
            var newItems = Exprs(tupleNode.Items, r);
            if (newItems == tupleNode.Items) return tupleNode;
            return tupleNode with { Items = newItems };
        }
        if (e is BoundCopy copyNode)
        {
            var newE = r.Expr(copyNode.E);
            if (newE == copyNode.E) return copyNode;
            return copyNode with { E = newE };
        }
        if (e is BoundGet getNode)
        {
            var newRecv = getNode.Recv != null ? r.Expr(getNode.Recv) : null;
            if (newRecv == getNode.Recv) return getNode;
            return getNode with { Recv = newRecv };
        }
        if (e is BoundSet setNode)
        {
            var newRecv = setNode.Recv != null ? r.Expr(setNode.Recv) : null;
            var newValue = r.Expr(setNode.Value);
            if (newRecv == setNode.Recv && newValue == setNode.Value) return setNode;
            return setNode with { Recv = newRecv, Value = newValue };
        }
        if (e is BoundBox boxNode)
        {
            var newE = r.Expr(boxNode.E);
            if (newE == boxNode.E) return boxNode;
            return boxNode with { E = newE };
        }
        if (e is BoundUnbox unboxNode)
        {
            var newE = r.Expr(unboxNode.E);
            if (newE == unboxNode.E) return unboxNode;
            return unboxNode with { E = newE };
        }
        if (e is BoundUpcast upcastNode)
        {
            var newE = r.Expr(upcastNode.E);
            if (newE == upcastNode.E) return upcastNode;
            return upcastNode with { E = newE };
        }
        if (e is BoundCast castNode)
        {
            var newE = r.Expr(castNode.E);
            if (newE == castNode.E) return castNode;
            return castNode with { E = newE };
        }
        if (e is BoundAs asNode)
        {
            var newE = r.Expr(asNode.E);
            if (newE == asNode.E) return asNode;
            return asNode with { E = newE };
        }
        if (e is BoundNumConvert numconvertNode)
        {
            var newE = r.Expr(numconvertNode.E);
            if (newE == numconvertNode.E) return numconvertNode;
            return numconvertNode with { E = newE };
        }
        if (e is BoundNullableWrap nullablewrapNode)
        {
            var newE = r.Expr(nullablewrapNode.E);
            if (newE == nullablewrapNode.E) return nullablewrapNode;
            return nullablewrapNode with { E = newE };
        }
        if (e is BoundNullableValue nullablevalueNode)
        {
            var newE = r.Expr(nullablevalueNode.E);
            if (newE == nullablevalueNode.E) return nullablevalueNode;
            return nullablevalueNode with { E = newE };
        }
        if (e is BoundEquality equalityNode)
        {
            var newL = r.Expr(equalityNode.L);
            var newR = r.Expr(equalityNode.R);
            if (newL == equalityNode.L && newR == equalityNode.R) return equalityNode;
            return equalityNode with { L = newL, R = newR };
        }
        if (e is BoundSequence sequenceNode)
        {
            var newBefore = Stats(sequenceNode.Before, r);
            var newValue = r.Expr(sequenceNode.Value);
            if (newBefore == sequenceNode.Before && newValue == sequenceNode.Value) return sequenceNode;
            return sequenceNode with { Before = newBefore, Value = newValue };
        }
        if (e is BoundSwitchExpr switchexprNode)
        {
            var newInput = r.Expr(switchexprNode.Input);
            var newArms = SwitchArms(switchexprNode.Arms, r);
            if (newInput == switchexprNode.Input && newArms == switchexprNode.Arms) return switchexprNode;
            return switchexprNode with { Input = newInput, Arms = newArms };
        }
        return e;
    }

    public static Place Place(Place p, BoundRewriter r)
    {
        if (p is LocalPlace) return p;
        if (p is FieldPlace fieldplaceNode)
        {
            var newRecv = r.Expr(fieldplaceNode.Recv);
            if (newRecv == fieldplaceNode.Recv) return fieldplaceNode;
            return fieldplaceNode with { Recv = newRecv };
        }
        if (p is PropertyPlace propertyplaceNode)
        {
            var newRecv = propertyplaceNode.Recv != null ? r.Expr(propertyplaceNode.Recv) : null;
            if (newRecv == propertyplaceNode.Recv) return propertyplaceNode;
            return propertyplaceNode with { Recv = newRecv };
        }
        if (p is ElementPlace elementplaceNode)
        {
            var newRecv = r.Expr(elementplaceNode.Recv);
            var newIndex = r.Expr(elementplaceNode.Index);
            if (newRecv == elementplaceNode.Recv && newIndex == elementplaceNode.Index) return elementplaceNode;
            return elementplaceNode with { Recv = newRecv, Index = newIndex };
        }
        if (p is StaticPlace) return p;
        if (p is ThisPlace) return p;
        if (p is IndexerPlace indexerplaceNode)
        {
            var newRecv = r.Expr(indexerplaceNode.Recv);
            var newIndex = r.Expr(indexerplaceNode.Index);
            if (newRecv == indexerplaceNode.Recv && newIndex == indexerplaceNode.Index) return indexerplaceNode;
            return indexerplaceNode with { Recv = newRecv, Index = newIndex };
        }
        if (p is StructFieldPlace structfieldplaceNode)
        {
            var newRecv = r.Expr(structfieldplaceNode.Recv);
            if (newRecv == structfieldplaceNode.Recv) return structfieldplaceNode;
            return structfieldplaceNode with { Recv = newRecv };
        }
        return p;
    }

    public static BoundStat Stat(BoundStat s, BoundRewriter r)
    {
        if (s is BoundExprStat exprstatNode)
        {
            var newE = r.Expr(exprstatNode.E);
            if (newE == exprstatNode.E) return exprstatNode;
            return exprstatNode with { E = newE };
        }
        if (s is BoundReturn returnNode)
        {
            var newValue = returnNode.Value != null ? r.Expr(returnNode.Value) : null;
            if (newValue == returnNode.Value) return returnNode;
            return returnNode with { Value = newValue };
        }
        if (s is BoundIf ifNode)
        {
            var newCond = r.Expr(ifNode.Cond);
            var newThen = r.Block(ifNode.Then);
            var newElse = ifNode.Else != null ? r.Block(ifNode.Else) : null;
            if (newCond == ifNode.Cond && newThen.Stats == ifNode.Then.Stats && SameBlock(newElse, ifNode.Else)) return ifNode;
            return ifNode with { Cond = newCond, Then = newThen, Else = newElse };
        }
        if (s is BoundLocalDecl localdeclNode)
        {
            var newInit = localdeclNode.Init != null ? r.Expr(localdeclNode.Init) : null;
            if (newInit == localdeclNode.Init) return localdeclNode;
            return localdeclNode with { Init = newInit };
        }
        if (s is BoundForeach foreachNode)
        {
            var newCollection = r.Expr(foreachNode.Collection);
            var newBody = r.Block(foreachNode.Body);
            if (newCollection == foreachNode.Collection && newBody.Stats == foreachNode.Body.Stats) return foreachNode;
            return foreachNode with { Collection = newCollection, Body = newBody };
        }
        if (s is BoundWhile whileNode)
        {
            var newCond = r.Expr(whileNode.Cond);
            var newBody = r.Block(whileNode.Body);
            var newStep = whileNode.Step != null ? r.Block(whileNode.Step) : null;
            if (newCond == whileNode.Cond && newBody.Stats == whileNode.Body.Stats && SameBlock(newStep, whileNode.Step)) return whileNode;
            return whileNode with { Cond = newCond, Body = newBody, Step = newStep };
        }
        if (s is BoundBreak) return s;
        if (s is BoundScope scopeNode)
        {
            var newBody = r.Block(scopeNode.Body);
            if (newBody.Stats == scopeNode.Body.Stats) return scopeNode;
            return scopeNode with { Body = newBody };
        }
        if (s is BoundContinue) return s;
        if (s is BoundSwitch switchNode)
        {
            var newInput = r.Expr(switchNode.Input);
            var newSections = SwitchSections(switchNode.Sections, r);
            if (newInput == switchNode.Input && newSections == switchNode.Sections) return switchNode;
            return switchNode with { Input = newInput, Sections = newSections };
        }
        if (s is BoundCellDecl celldeclNode)
        {
            var newInit = celldeclNode.Init != null ? r.Expr(celldeclNode.Init) : null;
            if (newInit == celldeclNode.Init) return celldeclNode;
            return celldeclNode with { Init = newInit };
        }
        if (s is BoundDoWhile dowhileNode)
        {
            var newBody = r.Block(dowhileNode.Body);
            var newCond = r.Expr(dowhileNode.Cond);
            if (newBody.Stats == dowhileNode.Body.Stats && newCond == dowhileNode.Cond) return dowhileNode;
            return dowhileNode with { Body = newBody, Cond = newCond };
        }
        if (s is BoundDeconstruct deconstructNode)
        {
            var newTargets = Places(deconstructNode.Targets, r);
            var newBefore = r.Block(deconstructNode.Before);
            var newValues = Exprs(deconstructNode.Values, r);
            if (newTargets == deconstructNode.Targets && newBefore.Stats == deconstructNode.Before.Stats && newValues == deconstructNode.Values) return deconstructNode;
            return deconstructNode with { Targets = newTargets, Before = newBefore, Values = newValues };
        }
        if (s is BoundLabeled labeledNode)
        {
            var newBody = r.Block(labeledNode.Body);
            if (newBody.Stats == labeledNode.Body.Stats) return labeledNode;
            return labeledNode with { Body = newBody };
        }
        if (s is BoundLoop loopNode)
        {
            var newBody = r.Block(loopNode.Body);
            if (newBody.Stats == loopNode.Body.Stats) return loopNode;
            return loopNode with { Body = newBody };
        }
        return s;
    }

    public static BoundPattern Pattern(BoundPattern p, BoundRewriter r)
    {
        if (p is BoundTypePattern) return p;
        if (p is BoundConstPattern) return p;
        if (p is BoundPropertyPattern propertypatternNode)
        {
            var newMembers = MemberPatterns(propertypatternNode.Members, r);
            if (newMembers == propertypatternNode.Members) return propertypatternNode;
            return propertypatternNode with { Members = newMembers };
        }
        if (p is BoundNotPattern notpatternNode)
        {
            var newPattern = r.Pattern(notpatternNode.Pattern);
            if (newPattern == notpatternNode.Pattern) return notpatternNode;
            return notpatternNode with { Pattern = newPattern };
        }
        if (p is BoundAndPattern andpatternNode)
        {
            var newLeft = r.Pattern(andpatternNode.Left);
            var newRight = r.Pattern(andpatternNode.Right);
            if (newLeft == andpatternNode.Left && newRight == andpatternNode.Right) return andpatternNode;
            return andpatternNode with { Left = newLeft, Right = newRight };
        }
        if (p is BoundOrPattern orpatternNode)
        {
            var newLeft = r.Pattern(orpatternNode.Left);
            var newRight = r.Pattern(orpatternNode.Right);
            if (newLeft == orpatternNode.Left && newRight == orpatternNode.Right) return orpatternNode;
            return orpatternNode with { Left = newLeft, Right = newRight };
        }
        return p;
    }

    public static BoundBlock Block(BoundBlock b, BoundRewriter r)
    {
        var stats = Stats(b.Stats, r);
        return stats == b.Stats ? b : new BoundBlock(stats);
    }

    // Whether a is the block b itself (or both are none). A block is a record, which `==` compares by what it has
    private static bool SameBlock(BoundBlock? a, BoundBlock? b)
    {
        if (a == null || b == null) return a == null && b == null;
        return a.Stats == b.Stats;
    }

    // The part with its children replaced, or null when it is the part itself
    private static BoundSwitchArm? SwitchArm(BoundSwitchArm part, BoundRewriter r)
    {
        var newCase = Case(part.Case, r);
        var newValue = r.Expr(part.Value);
        if (newCase == null && newValue == part.Value) return null;
        return part with { Case = newCase != null ? newCase : part.Case, Value = newValue };
    }

    // The part with its children replaced, or null when it is the part itself
    private static BoundCase? Case(BoundCase part, BoundRewriter r)
    {
        var newPattern = r.Pattern(part.Pattern);
        var newWhen = part.When != null ? r.Expr(part.When) : null;
        if (newPattern == part.Pattern && newWhen == part.When) return null;
        return part with { Pattern = newPattern, When = newWhen };
    }

    // The part with its children replaced, or null when it is the part itself
    private static BoundSwitchSection? SwitchSection(BoundSwitchSection part, BoundRewriter r)
    {
        var newCases = Cases(part.Cases, r);
        var newBody = r.Block(part.Body);
        if (newCases == part.Cases && newBody.Stats == part.Body.Stats) return null;
        return part with { Cases = newCases, Body = newBody };
    }

    // The part with its children replaced, or null when it is the part itself
    private static BoundMemberPattern? MemberPattern(BoundMemberPattern part, BoundRewriter r)
    {
        var newPattern = r.Pattern(part.Pattern);
        if (newPattern == part.Pattern) return null;
        return part with { Pattern = newPattern };
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundExpr> Exprs(List<BoundExpr> list, BoundRewriter r)
    {
        List<BoundExpr>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = r.Expr(list[i]);
            if (acc == null)
            {
                if (x == list[i]) continue;
                acc = new List<BoundExpr>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<Place> Places(List<Place> list, BoundRewriter r)
    {
        List<Place>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = r.Place(list[i]);
            if (acc == null)
            {
                if (x == list[i]) continue;
                acc = new List<Place>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundStat> Stats(List<BoundStat> list, BoundRewriter r)
    {
        List<BoundStat>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = r.Stat(list[i]);
            if (acc == null)
            {
                if (x == list[i]) continue;
                acc = new List<BoundStat>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundSwitchArm> SwitchArms(List<BoundSwitchArm> list, BoundRewriter r)
    {
        List<BoundSwitchArm>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = SwitchArm(list[i], r);
            if (acc == null)
            {
                if (x == null) continue;
                acc = new List<BoundSwitchArm>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x != null ? x : list[i]);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundCase> Cases(List<BoundCase> list, BoundRewriter r)
    {
        List<BoundCase>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Case(list[i], r);
            if (acc == null)
            {
                if (x == null) continue;
                acc = new List<BoundCase>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x != null ? x : list[i]);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundMemberPattern> MemberPatterns(List<BoundMemberPattern> list, BoundRewriter r)
    {
        List<BoundMemberPattern>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = MemberPattern(list[i], r);
            if (acc == null)
            {
                if (x == null) continue;
                acc = new List<BoundMemberPattern>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x != null ? x : list[i]);
        }
        return acc != null ? acc : list;
    }

    // The list with each element replaced, or the list itself when every element is
    private static List<BoundSwitchSection> SwitchSections(List<BoundSwitchSection> list, BoundRewriter r)
    {
        List<BoundSwitchSection>? acc = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = SwitchSection(list[i], r);
            if (acc == null)
            {
                if (x == null) continue;
                acc = new List<BoundSwitchSection>();
                for (int j = 0; j < i; j++) acc.Add(list[j]);
            }
            acc.Add(x != null ? x : list[i]);
        }
        return acc != null ? acc : list;
    }
}

/// <summary>
/// bound tree の hash。node ごとに record の番号と member を入れ、子は Each の順に続けて入れるので、hash が等しい 2 つの木は同じ木である。
/// 型は identity (TypeSym.Id)、symbol は entity の identity と宣言の行の hash (Signatures。組み込みの member は catalog の名前)、local と label は body の中で初めて現れた順の番号 (local は名前、型、parameter か out かも)、
/// 位置は node が持つとおり (body の anchor からの byte 数) に入れる。位置を入れるのは、この hash を key に残す結果 (flow の診断、IL) が body の中の位置を持つから。
/// 1 つの木は Tree で入れる。木を歩く pass は、歩くときに node ごとに Members を呼んでもよい (Each の順に歩くなら Tree と同じ hash になる)。
/// </summary>
public sealed class BoundHash
{
    // The format of the hash: gen-boundnodes.py derives it from the records and from how it hashes them, so a change of either changes every hash
    public const int Format = 1889935142;
    private readonly Hasher _h = new Hasher(Format);
    private readonly Dictionary<LocalSym, int> _locals = new Dictionary<LocalSym, int>();
    private readonly Dictionary<BoundLabel, int> _labels = new Dictionary<BoundLabel, int>();
    // The Sig of each symbol hashed so far
    private readonly Dictionary<Symbol, Hash128> _sigs = new Dictionary<Symbol, Hash128>();

    public Hash128 Finish() => _h.Finish();

    /// <summary>node と、その下の木を入れる。</summary>
    public void Tree(object node)
    {
        if (node is LocalPlace localplaceNode)
        {
            _h.Int(0);
            Local(localplaceNode.Local);
            Type(localplaceNode.Type);
            _h.Int(localplaceNode.Pos);
            return;
        }
        if (node is BoundConst constNode)
        {
            _h.Int(11);
            Const(constNode.Value);
            Type(constNode.Type);
            _h.Int(constNode.Pos);
            return;
        }
        if (node is FieldPlace fieldplaceNode)
        {
            _h.Int(3);
            Sym(fieldplaceNode.Field);
            Type(fieldplaceNode.Type);
            _h.Int(fieldplaceNode.Pos);
            Tree(fieldplaceNode.Recv);
            return;
        }
        if (node is BoundBinary binaryNode)
        {
            _h.Int(29);
            _h.Int((int)binaryNode.Op);
            Type(binaryNode.Type);
            _h.Int(binaryNode.Pos);
            Tree(binaryNode.L);
            Tree(binaryNode.R);
            return;
        }
        if (node is BoundBlock blockNode)
        {
            _h.Int(80);
            _h.Int(blockNode.Stats.Count);
            foreach (var x in blockNode.Stats) Tree(x);
            return;
        }
        if (node is BoundCall callNode)
        {
            _h.Int(13);
            _h.Int(callNode.Recv != null ? 1 : 0);
            Sym(callNode.Method);
            _h.Int(callNode.Args.Count);
            Types(callNode.OwnerArgs);
            Types(callNode.TypeArgs);
            Type(callNode.Type);
            _h.Int(callNode.Pos);
            if (callNode.Recv != null) Tree(callNode.Recv);
            foreach (var x in callNode.Args) Tree(x);
            return;
        }
        if (node is ThisValue thisvalueNode)
        {
            _h.Int(12);
            Type(thisvalueNode.Type);
            _h.Int(thisvalueNode.Pos);
            return;
        }
        if (node is BoundExprStat exprstatNode)
        {
            _h.Int(82);
            _h.Int(exprstatNode.Pos);
            Tree(exprstatNode.E);
            return;
        }
        if (node is BoundReturn returnNode)
        {
            _h.Int(89);
            _h.Int(returnNode.Value != null ? 1 : 0);
            _h.Int(returnNode.Pos);
            if (returnNode.Value != null) Tree(returnNode.Value);
            return;
        }
        if (node is BoundIf ifNode)
        {
            _h.Int(84);
            _h.Int(ifNode.Else != null ? 1 : 0);
            _h.Int(ifNode.Pos);
            Tree(ifNode.Cond);
            Tree(ifNode.Then);
            if (ifNode.Else != null) Tree(ifNode.Else);
            return;
        }
        if (node is BoundLocalDecl localdeclNode)
        {
            _h.Int(81);
            Local(localdeclNode.Local);
            _h.Int(localdeclNode.Init != null ? 1 : 0);
            Type(localdeclNode.DeclaredType);
            _h.Int(localdeclNode.Pos);
            if (localdeclNode.Init != null) Tree(localdeclNode.Init);
            return;
        }
        if (node is BoundAssign assignNode)
        {
            _h.Int(41);
            Type(assignNode.Type);
            _h.Int(assignNode.Pos);
            Tree(assignNode.Target);
            Tree(assignNode.Value);
            return;
        }
        if (node is BoundNonNull nonnullNode)
        {
            _h.Int(43);
            Type(nonnullNode.Type);
            _h.Int(nonnullNode.Pos);
            Tree(nonnullNode.E);
            return;
        }
        if (node is PropertyPlace propertyplaceNode)
        {
            _h.Int(6);
            _h.Int(propertyplaceNode.Recv != null ? 1 : 0);
            Sym(propertyplaceNode.Property);
            Types(propertyplaceNode.TypeArgs);
            Type(propertyplaceNode.Type);
            _h.Int(propertyplaceNode.Pos);
            if (propertyplaceNode.Recv != null) Tree(propertyplaceNode.Recv);
            return;
        }
        if (node is BoundBuiltinCall builtincallNode)
        {
            _h.Int(15);
            _h.Int(builtincallNode.Recv != null ? 1 : 0);
            Sym(builtincallNode.Method);
            _h.Int(builtincallNode.Args.Count);
            TypeOrNone(builtincallNode.Facade);
            Type(builtincallNode.Type);
            _h.Int(builtincallNode.Pos);
            if (builtincallNode.Recv != null) Tree(builtincallNode.Recv);
            foreach (var x in builtincallNode.Args) Tree(x);
            return;
        }
        if (node is ElementPlace elementplaceNode)
        {
            _h.Int(7);
            Type(elementplaceNode.Type);
            _h.Int(elementplaceNode.Pos);
            Tree(elementplaceNode.Recv);
            Tree(elementplaceNode.Index);
            return;
        }
        if (node is BoundConversion conversionNode)
        {
            _h.Int(33);
            _h.Int((int)conversionNode.Kind);
            Type(conversionNode.Type);
            _h.Int(conversionNode.Pos);
            Tree(conversionNode.E);
            return;
        }
        if (node is BoundCase caseNode)
        {
            _h.Int(69);
            LocalOrNone(caseNode.Local);
            _h.Int(caseNode.When != null ? 1 : 0);
            Tree(caseNode.Pattern);
            if (caseNode.When != null) Tree(caseNode.When);
            return;
        }
        if (node is BoundTypePattern typepatternNode)
        {
            _h.Int(73);
            Type(typepatternNode.Target);
            _h.Int(typepatternNode.Pos);
            return;
        }
        if (node is BoundNew newNode)
        {
            _h.Int(17);
            SymOrNone(newNode.Ctor);
            _h.Int(newNode.Args.Count);
            Type(newNode.Type);
            _h.Int(newNode.Pos);
            foreach (var x in newNode.Args) Tree(x);
            return;
        }
        if (node is BoundConstPattern constpatternNode)
        {
            _h.Int(71);
            _h.Int(constpatternNode.Pos);
            Tree(constpatternNode.Value);
            return;
        }
        if (node is BoundIsPattern ispatternNode)
        {
            _h.Int(66);
            LocalOrNone(ispatternNode.Local);
            Type(ispatternNode.Type);
            _h.Int(ispatternNode.Pos);
            Tree(ispatternNode.Input);
            Tree(ispatternNode.Pattern);
            return;
        }
        if (node is BoundSwitchSection switchsectionNode)
        {
            _h.Int(70);
            _h.Int(switchsectionNode.Cases.Count);
            _h.Int(switchsectionNode.Default ? 1 : 0);
            _h.Int(switchsectionNode.Pos);
            foreach (var x in switchsectionNode.Cases) Tree(x);
            Tree(switchsectionNode.Body);
            return;
        }
        if (node is BoundUnary unaryNode)
        {
            _h.Int(30);
            _h.Int((int)unaryNode.Op);
            Type(unaryNode.Type);
            _h.Int(unaryNode.Pos);
            Tree(unaryNode.E);
            return;
        }
        if (node is BoundBuiltinMember builtinmemberNode)
        {
            _h.Int(14);
            Sym(builtinmemberNode.Member);
            Type(builtinmemberNode.Type);
            _h.Int(builtinmemberNode.Pos);
            Tree(builtinmemberNode.Recv);
            return;
        }
        if (node is BoundConditional conditionalNode)
        {
            _h.Int(40);
            Type(conditionalNode.Type);
            _h.Int(conditionalNode.Pos);
            Tree(conditionalNode.Cond);
            Tree(conditionalNode.WhenTrue);
            Tree(conditionalNode.WhenFalse);
            return;
        }
        if (node is BoundForeach foreachNode)
        {
            _h.Int(88);
            Local(foreachNode.Local);
            _h.Int(foreachNode.Pos);
            Tree(foreachNode.Collection);
            Tree(foreachNode.Body);
            return;
        }
        if (node is BoundNewCollection newcollectionNode)
        {
            _h.Int(23);
            Type(newcollectionNode.Type);
            _h.Int(newcollectionNode.Pos);
            return;
        }
        if (node is StaticPlace staticplaceNode)
        {
            _h.Int(5);
            Sym(staticplaceNode.Field);
            Types(staticplaceNode.TypeArgs);
            Type(staticplaceNode.Type);
            _h.Int(staticplaceNode.Pos);
            return;
        }
        if (node is BoundCompoundAssign compoundassignNode)
        {
            _h.Int(42);
            _h.Int((int)compoundassignNode.Op);
            SymOrNone(compoundassignNode.Operator);
            _h.Int(compoundassignNode.ValueIsOld ? 1 : 0);
            Type(compoundassignNode.Type);
            _h.Int(compoundassignNode.Pos);
            Tree(compoundassignNode.Target);
            Tree(compoundassignNode.Value);
            return;
        }
        if (node is BoundWhile whileNode)
        {
            _h.Int(85);
            _h.Int(whileNode.Step != null ? 1 : 0);
            _h.Int(whileNode.Pos);
            Tree(whileNode.Cond);
            Tree(whileNode.Body);
            if (whileNode.Step != null) Tree(whileNode.Step);
            return;
        }
        if (node is BoundBreak breakNode)
        {
            _h.Int(96);
            _h.Int(breakNode.Pos);
            return;
        }
        if (node is BoundScope scopeNode)
        {
            _h.Int(87);
            _h.Int(scopeNode.Pos);
            Tree(scopeNode.Body);
            return;
        }
        if (node is BoundContinue continueNode)
        {
            _h.Int(97);
            _h.Int(continueNode.Pos);
            return;
        }
        if (node is BoundWith withNode)
        {
            _h.Int(20);
            Syms(withNode.Members);
            _h.Int(withNode.Values.Count);
            Type(withNode.Type);
            _h.Int(withNode.Pos);
            Tree(withNode.Src);
            foreach (var x in withNode.Values) Tree(x);
            return;
        }
        if (node is BoundSwitch switchNode)
        {
            _h.Int(91);
            _h.Int(switchNode.Sections.Count);
            _h.Int(switchNode.Pos);
            Tree(switchNode.Input);
            foreach (var x in switchNode.Sections) Tree(x);
            return;
        }
        if (node is BoundOutCall outcallNode)
        {
            _h.Int(16);
            _h.Int(outcallNode.Outs.Count);
            Type(outcallNode.Type);
            _h.Int(outcallNode.Pos);
            Tree(outcallNode.Call);
            foreach (var x in outcallNode.Outs) Tree(x);
            return;
        }
        if (node is BoundInvoke invokeNode)
        {
            _h.Int(64);
            _h.Int(invokeNode.Args.Count);
            Type(invokeNode.Type);
            _h.Int(invokeNode.Pos);
            Tree(invokeNode.Callee);
            foreach (var x in invokeNode.Args) Tree(x);
            return;
        }
        if (node is ThisPlace thisplaceNode)
        {
            _h.Int(2);
            Type(thisplaceNode.Type);
            _h.Int(thisplaceNode.Pos);
            return;
        }
        if (node is IndexerPlace indexerplaceNode)
        {
            _h.Int(8);
            Type(indexerplaceNode.Type);
            _h.Int(indexerplaceNode.Pos);
            Tree(indexerplaceNode.Recv);
            Tree(indexerplaceNode.Index);
            return;
        }
        if (node is CellPlace cellplaceNode)
        {
            _h.Int(1);
            Local(cellplaceNode.Local);
            Type(cellplaceNode.Type);
            _h.Int(cellplaceNode.Pos);
            return;
        }
        if (node is StructFieldPlace structfieldplaceNode)
        {
            _h.Int(4);
            Sym(structfieldplaceNode.Field);
            Type(structfieldplaceNode.Type);
            _h.Int(structfieldplaceNode.Pos);
            Tree(structfieldplaceNode.Recv);
            return;
        }
        if (node is DiscardPlace discardplaceNode)
        {
            _h.Int(9);
            Type(discardplaceNode.Type);
            _h.Int(discardplaceNode.Pos);
            return;
        }
        if (node is PlaceArg placeargNode)
        {
            _h.Int(10);
            Type(placeargNode.Type);
            _h.Int(placeargNode.Pos);
            Tree(placeargNode.Place);
            return;
        }
        if (node is BoundRecord recordNode)
        {
            _h.Int(18);
            Syms(recordNode.Members);
            _h.Int(recordNode.Values.Count);
            Type(recordNode.Type);
            _h.Int(recordNode.Pos);
            foreach (var x in recordNode.Values) Tree(x);
            return;
        }
        if (node is BoundHostOperator hostoperatorNode)
        {
            _h.Int(19);
            Str(hostoperatorNode.Op);
            _h.Int(hostoperatorNode.Operands.Count);
            Type(hostoperatorNode.Type);
            _h.Int(hostoperatorNode.Pos);
            foreach (var x in hostoperatorNode.Operands) Tree(x);
            return;
        }
        if (node is BoundObjectInit objectinitNode)
        {
            _h.Int(21);
            Local(objectinitNode.Hole);
            _h.Int(objectinitNode.Inits.Count);
            Type(objectinitNode.Type);
            _h.Int(objectinitNode.Pos);
            Tree(objectinitNode.Source);
            foreach (var x in objectinitNode.Inits) Tree(x);
            return;
        }
        if (node is BoundClone cloneNode)
        {
            _h.Int(22);
            Type(cloneNode.Type);
            _h.Int(cloneNode.Pos);
            Tree(cloneNode.E);
            return;
        }
        if (node is BoundItems itemsNode)
        {
            _h.Int(24);
            _h.Int(itemsNode.Items.Count);
            Type(itemsNode.Type);
            _h.Int(itemsNode.Pos);
            foreach (var x in itemsNode.Items) Tree(x);
            return;
        }
        if (node is BoundEntries entriesNode)
        {
            _h.Int(25);
            _h.Int(entriesNode.Pairs.Count);
            Type(entriesNode.Type);
            _h.Int(entriesNode.Pos);
            foreach (var x in entriesNode.Pairs) Tree(x);
            return;
        }
        if (node is BoundListCopy listcopyNode)
        {
            _h.Int(26);
            Type(listcopyNode.Type);
            _h.Int(listcopyNode.Pos);
            Tree(listcopyNode.Source);
            return;
        }
        if (node is BoundCount countNode)
        {
            _h.Int(27);
            Type(countNode.Type);
            _h.Int(countNode.Pos);
            Tree(countNode.E);
            return;
        }
        if (node is BoundNewArray newarrayNode)
        {
            _h.Int(28);
            Type(newarrayNode.Type);
            _h.Int(newarrayNode.Pos);
            Tree(newarrayNode.Length);
            return;
        }
        if (node is BoundLifted liftedNode)
        {
            _h.Int(31);
            _h.Int((int)liftedNode.Op);
            Type(liftedNode.Type);
            _h.Int(liftedNode.Pos);
            Tree(liftedNode.L);
            Tree(liftedNode.R);
            return;
        }
        if (node is BoundLiftedUnary liftedunaryNode)
        {
            _h.Int(32);
            _h.Int((int)liftedunaryNode.Op);
            Type(liftedunaryNode.Type);
            _h.Int(liftedunaryNode.Pos);
            Tree(liftedunaryNode.E);
            return;
        }
        if (node is BoundCoalesce coalesceNode)
        {
            _h.Int(34);
            Type(coalesceNode.Type);
            _h.Int(coalesceNode.Pos);
            Tree(coalesceNode.L);
            Tree(coalesceNode.R);
            return;
        }
        if (node is BoundConditionalAccess conditionalaccessNode)
        {
            _h.Int(35);
            Local(conditionalaccessNode.Hole);
            Type(conditionalaccessNode.Type);
            _h.Int(conditionalaccessNode.Pos);
            Tree(conditionalaccessNode.Recv);
            Tree(conditionalaccessNode.WhenNotNull);
            return;
        }
        if (node is BoundFormat formatNode)
        {
            _h.Int(36);
            Str(formatNode.Format);
            Type(formatNode.Type);
            _h.Int(formatNode.Pos);
            Tree(formatNode.E);
            return;
        }
        if (node is BoundPad padNode)
        {
            _h.Int(37);
            _h.Int(padNode.Width);
            Type(padNode.Type);
            _h.Int(padNode.Pos);
            Tree(padNode.E);
            return;
        }
        if (node is BoundInterpolation interpolationNode)
        {
            _h.Int(38);
            _h.Int(interpolationNode.Parts.Count);
            Type(interpolationNode.Type);
            _h.Int(interpolationNode.Pos);
            foreach (var x in interpolationNode.Parts) Tree(x);
            return;
        }
        if (node is BoundInterpHole interpholeNode)
        {
            _h.Int(39);
            Str(interpholeNode.Format);
            _h.Int(interpholeNode.Aligned ? 1 : 0);
            _h.Int(interpholeNode.Width);
            Type(interpholeNode.Type);
            _h.Int(interpholeNode.Pos);
            Tree(interpholeNode.Value);
            return;
        }
        if (node is BoundTypeTest typetestNode)
        {
            _h.Int(44);
            Type(typetestNode.Target);
            Type(typetestNode.Type);
            _h.Int(typetestNode.Pos);
            Tree(typetestNode.E);
            return;
        }
        if (node is BoundLambda lambdaNode)
        {
            _h.Int(45);
            Function(lambdaNode.Lambda);
            Locals(lambdaNode.Params);
            Type(lambdaNode.Type);
            _h.Int(lambdaNode.Pos);
            Tree(lambdaNode.Body);
            return;
        }
        if (node is BoundMakeClosure makeclosureNode)
        {
            _h.Int(46);
            Function(makeclosureNode.Lambda);
            Locals(makeclosureNode.Cells);
            Type(makeclosureNode.Type);
            _h.Int(makeclosureNode.Pos);
            return;
        }
        if (node is BoundMethodGroup methodgroupNode)
        {
            _h.Int(47);
            Sym(methodgroupNode.Method);
            Types(methodgroupNode.OwnerArgs);
            Types(methodgroupNode.TypeArgs);
            Type(methodgroupNode.Type);
            _h.Int(methodgroupNode.Pos);
            return;
        }
        if (node is BoundOp opNode)
        {
            _h.Int(48);
            _h.Int((int)opNode.Op);
            _h.Int(opNode.Args.Count);
            Type(opNode.Type);
            _h.Int(opNode.Pos);
            foreach (var x in opNode.Args) Tree(x);
            return;
        }
        if (node is BoundTuple tupleNode)
        {
            _h.Int(49);
            _h.Int(tupleNode.Items.Count);
            Type(tupleNode.Type);
            _h.Int(tupleNode.Pos);
            foreach (var x in tupleNode.Items) Tree(x);
            return;
        }
        if (node is BoundDefault defaultNode)
        {
            _h.Int(50);
            Type(defaultNode.Type);
            _h.Int(defaultNode.Pos);
            return;
        }
        if (node is BoundCopy copyNode)
        {
            _h.Int(51);
            Type(copyNode.Type);
            _h.Int(copyNode.Pos);
            Tree(copyNode.E);
            return;
        }
        if (node is BoundGet getNode)
        {
            _h.Int(52);
            _h.Int(getNode.Recv != null ? 1 : 0);
            Sym(getNode.Property);
            Type(getNode.Type);
            _h.Int(getNode.Pos);
            if (getNode.Recv != null) Tree(getNode.Recv);
            return;
        }
        if (node is BoundSet setNode)
        {
            _h.Int(53);
            _h.Int(setNode.Recv != null ? 1 : 0);
            Sym(setNode.Property);
            Type(setNode.Type);
            _h.Int(setNode.Pos);
            if (setNode.Recv != null) Tree(setNode.Recv);
            Tree(setNode.Value);
            return;
        }
        if (node is BoundBox boxNode)
        {
            _h.Int(54);
            Type(boxNode.Type);
            _h.Int(boxNode.Pos);
            Tree(boxNode.E);
            return;
        }
        if (node is BoundUnbox unboxNode)
        {
            _h.Int(55);
            Type(unboxNode.Type);
            _h.Int(unboxNode.Pos);
            Tree(unboxNode.E);
            return;
        }
        if (node is BoundUpcast upcastNode)
        {
            _h.Int(56);
            Type(upcastNode.Type);
            _h.Int(upcastNode.Pos);
            Tree(upcastNode.E);
            return;
        }
        if (node is BoundCast castNode)
        {
            _h.Int(57);
            Type(castNode.Type);
            _h.Int(castNode.Pos);
            Tree(castNode.E);
            return;
        }
        if (node is BoundAs asNode)
        {
            _h.Int(58);
            Type(asNode.Type);
            _h.Int(asNode.Pos);
            Tree(asNode.E);
            return;
        }
        if (node is BoundNumConvert numconvertNode)
        {
            _h.Int(59);
            _h.Int((int)numconvertNode.Kind);
            Type(numconvertNode.Type);
            _h.Int(numconvertNode.Pos);
            Tree(numconvertNode.E);
            return;
        }
        if (node is BoundNullableWrap nullablewrapNode)
        {
            _h.Int(60);
            Type(nullablewrapNode.Type);
            _h.Int(nullablewrapNode.Pos);
            Tree(nullablewrapNode.E);
            return;
        }
        if (node is BoundNullableValue nullablevalueNode)
        {
            _h.Int(61);
            Type(nullablevalueNode.Type);
            _h.Int(nullablevalueNode.Pos);
            Tree(nullablevalueNode.E);
            return;
        }
        if (node is BoundEquality equalityNode)
        {
            _h.Int(62);
            _h.Int(equalityNode.Equal ? 1 : 0);
            Type(equalityNode.Type);
            _h.Int(equalityNode.Pos);
            Tree(equalityNode.L);
            Tree(equalityNode.R);
            return;
        }
        if (node is BoundEqualityFunction equalityfunctionNode)
        {
            _h.Int(63);
            Type(equalityfunctionNode.Element);
            Type(equalityfunctionNode.Type);
            _h.Int(equalityfunctionNode.Pos);
            return;
        }
        if (node is BoundSequence sequenceNode)
        {
            _h.Int(65);
            _h.Int(sequenceNode.Before.Count);
            Type(sequenceNode.Type);
            _h.Int(sequenceNode.Pos);
            foreach (var x in sequenceNode.Before) Tree(x);
            Tree(sequenceNode.Value);
            return;
        }
        if (node is BoundSwitchExpr switchexprNode)
        {
            _h.Int(67);
            _h.Int(switchexprNode.Arms.Count);
            Type(switchexprNode.Type);
            _h.Int(switchexprNode.Pos);
            Tree(switchexprNode.Input);
            foreach (var x in switchexprNode.Arms) Tree(x);
            return;
        }
        if (node is BoundSwitchArm switcharmNode)
        {
            _h.Int(68);
            Tree(switcharmNode.Case);
            Tree(switcharmNode.Value);
            return;
        }
        if (node is BoundRelationalPattern relationalpatternNode)
        {
            _h.Int(72);
            _h.Int((int)relationalpatternNode.Op);
            _h.Int(relationalpatternNode.Pos);
            Tree(relationalpatternNode.Value);
            return;
        }
        if (node is BoundPropertyPattern propertypatternNode)
        {
            _h.Int(74);
            TypeOrNone(propertypatternNode.Target);
            _h.Int(propertypatternNode.Members.Count);
            _h.Int(propertypatternNode.Pos);
            foreach (var x in propertypatternNode.Members) Tree(x);
            return;
        }
        if (node is BoundMemberPattern memberpatternNode)
        {
            _h.Int(75);
            Sym(memberpatternNode.Member);
            _h.Int(memberpatternNode.Accessed ? 1 : 0);
            Type(memberpatternNode.Type);
            Tree(memberpatternNode.Pattern);
            return;
        }
        if (node is BoundNotPattern notpatternNode)
        {
            _h.Int(76);
            _h.Int(notpatternNode.Pos);
            Tree(notpatternNode.Pattern);
            return;
        }
        if (node is BoundAndPattern andpatternNode)
        {
            _h.Int(77);
            TypeOrNone(andpatternNode.Narrowed);
            _h.Int(andpatternNode.Pos);
            Tree(andpatternNode.Left);
            Tree(andpatternNode.Right);
            return;
        }
        if (node is BoundOrPattern orpatternNode)
        {
            _h.Int(78);
            _h.Int(orpatternNode.Pos);
            Tree(orpatternNode.Left);
            Tree(orpatternNode.Right);
            return;
        }
        if (node is BoundDiscardPattern discardpatternNode)
        {
            _h.Int(79);
            _h.Int(discardpatternNode.Pos);
            return;
        }
        if (node is BoundCellDecl celldeclNode)
        {
            _h.Int(83);
            Local(celldeclNode.Local);
            _h.Int(celldeclNode.Init != null ? 1 : 0);
            Type(celldeclNode.DeclaredType);
            _h.Int(celldeclNode.Pos);
            if (celldeclNode.Init != null) Tree(celldeclNode.Init);
            return;
        }
        if (node is BoundDoWhile dowhileNode)
        {
            _h.Int(86);
            _h.Int(dowhileNode.Pos);
            Tree(dowhileNode.Body);
            Tree(dowhileNode.Cond);
            return;
        }
        if (node is BoundDeconstruct deconstructNode)
        {
            _h.Int(90);
            _h.Int(deconstructNode.Targets.Count);
            _h.Int(deconstructNode.Values.Count);
            _h.Int(deconstructNode.Pos);
            foreach (var x in deconstructNode.Targets) Tree(x);
            Tree(deconstructNode.Before);
            foreach (var x in deconstructNode.Values) Tree(x);
            return;
        }
        if (node is BoundLabeled labeledNode)
        {
            _h.Int(92);
            Label(labeledNode.Label);
            _h.Int(labeledNode.Pos);
            Tree(labeledNode.Body);
            return;
        }
        if (node is BoundLoop loopNode)
        {
            _h.Int(93);
            Label(loopNode.Label);
            _h.Int(loopNode.Pos);
            Tree(loopNode.Body);
            return;
        }
        if (node is BoundLeave leaveNode)
        {
            _h.Int(94);
            Label(leaveNode.Label);
            _h.Int(leaveNode.Pos);
            return;
        }
        if (node is BoundNoMatch nomatchNode)
        {
            _h.Int(95);
            _h.Int(nomatchNode.Pos);
            return;
        }
    }

    /// <summary>node の record と member を入れる (子は入れない)。BoundNodes.Each の順に歩いて node ごとに呼べば、Tree と同じ hash になる。</summary>
    public void Members(object node)
    {
        if (node is LocalPlace localplaceNode)
        {
            _h.Int(0);
            Local(localplaceNode.Local);
            Type(localplaceNode.Type);
            _h.Int(localplaceNode.Pos);
            return;
        }
        if (node is BoundConst constNode)
        {
            _h.Int(11);
            Const(constNode.Value);
            Type(constNode.Type);
            _h.Int(constNode.Pos);
            return;
        }
        if (node is FieldPlace fieldplaceNode)
        {
            _h.Int(3);
            Sym(fieldplaceNode.Field);
            Type(fieldplaceNode.Type);
            _h.Int(fieldplaceNode.Pos);
            return;
        }
        if (node is BoundBinary binaryNode)
        {
            _h.Int(29);
            _h.Int((int)binaryNode.Op);
            Type(binaryNode.Type);
            _h.Int(binaryNode.Pos);
            return;
        }
        if (node is BoundBlock blockNode)
        {
            _h.Int(80);
            _h.Int(blockNode.Stats.Count);
            return;
        }
        if (node is BoundCall callNode)
        {
            _h.Int(13);
            _h.Int(callNode.Recv != null ? 1 : 0);
            Sym(callNode.Method);
            _h.Int(callNode.Args.Count);
            Types(callNode.OwnerArgs);
            Types(callNode.TypeArgs);
            Type(callNode.Type);
            _h.Int(callNode.Pos);
            return;
        }
        if (node is ThisValue thisvalueNode)
        {
            _h.Int(12);
            Type(thisvalueNode.Type);
            _h.Int(thisvalueNode.Pos);
            return;
        }
        if (node is BoundExprStat exprstatNode)
        {
            _h.Int(82);
            _h.Int(exprstatNode.Pos);
            return;
        }
        if (node is BoundReturn returnNode)
        {
            _h.Int(89);
            _h.Int(returnNode.Value != null ? 1 : 0);
            _h.Int(returnNode.Pos);
            return;
        }
        if (node is BoundIf ifNode)
        {
            _h.Int(84);
            _h.Int(ifNode.Else != null ? 1 : 0);
            _h.Int(ifNode.Pos);
            return;
        }
        if (node is BoundLocalDecl localdeclNode)
        {
            _h.Int(81);
            Local(localdeclNode.Local);
            _h.Int(localdeclNode.Init != null ? 1 : 0);
            Type(localdeclNode.DeclaredType);
            _h.Int(localdeclNode.Pos);
            return;
        }
        if (node is BoundAssign assignNode)
        {
            _h.Int(41);
            Type(assignNode.Type);
            _h.Int(assignNode.Pos);
            return;
        }
        if (node is BoundNonNull nonnullNode)
        {
            _h.Int(43);
            Type(nonnullNode.Type);
            _h.Int(nonnullNode.Pos);
            return;
        }
        if (node is PropertyPlace propertyplaceNode)
        {
            _h.Int(6);
            _h.Int(propertyplaceNode.Recv != null ? 1 : 0);
            Sym(propertyplaceNode.Property);
            Types(propertyplaceNode.TypeArgs);
            Type(propertyplaceNode.Type);
            _h.Int(propertyplaceNode.Pos);
            return;
        }
        if (node is BoundBuiltinCall builtincallNode)
        {
            _h.Int(15);
            _h.Int(builtincallNode.Recv != null ? 1 : 0);
            Sym(builtincallNode.Method);
            _h.Int(builtincallNode.Args.Count);
            TypeOrNone(builtincallNode.Facade);
            Type(builtincallNode.Type);
            _h.Int(builtincallNode.Pos);
            return;
        }
        if (node is ElementPlace elementplaceNode)
        {
            _h.Int(7);
            Type(elementplaceNode.Type);
            _h.Int(elementplaceNode.Pos);
            return;
        }
        if (node is BoundConversion conversionNode)
        {
            _h.Int(33);
            _h.Int((int)conversionNode.Kind);
            Type(conversionNode.Type);
            _h.Int(conversionNode.Pos);
            return;
        }
        if (node is BoundCase caseNode)
        {
            _h.Int(69);
            LocalOrNone(caseNode.Local);
            _h.Int(caseNode.When != null ? 1 : 0);
            return;
        }
        if (node is BoundTypePattern typepatternNode)
        {
            _h.Int(73);
            Type(typepatternNode.Target);
            _h.Int(typepatternNode.Pos);
            return;
        }
        if (node is BoundNew newNode)
        {
            _h.Int(17);
            SymOrNone(newNode.Ctor);
            _h.Int(newNode.Args.Count);
            Type(newNode.Type);
            _h.Int(newNode.Pos);
            return;
        }
        if (node is BoundConstPattern constpatternNode)
        {
            _h.Int(71);
            _h.Int(constpatternNode.Pos);
            return;
        }
        if (node is BoundIsPattern ispatternNode)
        {
            _h.Int(66);
            LocalOrNone(ispatternNode.Local);
            Type(ispatternNode.Type);
            _h.Int(ispatternNode.Pos);
            return;
        }
        if (node is BoundSwitchSection switchsectionNode)
        {
            _h.Int(70);
            _h.Int(switchsectionNode.Cases.Count);
            _h.Int(switchsectionNode.Default ? 1 : 0);
            _h.Int(switchsectionNode.Pos);
            return;
        }
        if (node is BoundUnary unaryNode)
        {
            _h.Int(30);
            _h.Int((int)unaryNode.Op);
            Type(unaryNode.Type);
            _h.Int(unaryNode.Pos);
            return;
        }
        if (node is BoundBuiltinMember builtinmemberNode)
        {
            _h.Int(14);
            Sym(builtinmemberNode.Member);
            Type(builtinmemberNode.Type);
            _h.Int(builtinmemberNode.Pos);
            return;
        }
        if (node is BoundConditional conditionalNode)
        {
            _h.Int(40);
            Type(conditionalNode.Type);
            _h.Int(conditionalNode.Pos);
            return;
        }
        if (node is BoundForeach foreachNode)
        {
            _h.Int(88);
            Local(foreachNode.Local);
            _h.Int(foreachNode.Pos);
            return;
        }
        if (node is BoundNewCollection newcollectionNode)
        {
            _h.Int(23);
            Type(newcollectionNode.Type);
            _h.Int(newcollectionNode.Pos);
            return;
        }
        if (node is StaticPlace staticplaceNode)
        {
            _h.Int(5);
            Sym(staticplaceNode.Field);
            Types(staticplaceNode.TypeArgs);
            Type(staticplaceNode.Type);
            _h.Int(staticplaceNode.Pos);
            return;
        }
        if (node is BoundCompoundAssign compoundassignNode)
        {
            _h.Int(42);
            _h.Int((int)compoundassignNode.Op);
            SymOrNone(compoundassignNode.Operator);
            _h.Int(compoundassignNode.ValueIsOld ? 1 : 0);
            Type(compoundassignNode.Type);
            _h.Int(compoundassignNode.Pos);
            return;
        }
        if (node is BoundWhile whileNode)
        {
            _h.Int(85);
            _h.Int(whileNode.Step != null ? 1 : 0);
            _h.Int(whileNode.Pos);
            return;
        }
        if (node is BoundBreak breakNode)
        {
            _h.Int(96);
            _h.Int(breakNode.Pos);
            return;
        }
        if (node is BoundScope scopeNode)
        {
            _h.Int(87);
            _h.Int(scopeNode.Pos);
            return;
        }
        if (node is BoundContinue continueNode)
        {
            _h.Int(97);
            _h.Int(continueNode.Pos);
            return;
        }
        if (node is BoundWith withNode)
        {
            _h.Int(20);
            Syms(withNode.Members);
            _h.Int(withNode.Values.Count);
            Type(withNode.Type);
            _h.Int(withNode.Pos);
            return;
        }
        if (node is BoundSwitch switchNode)
        {
            _h.Int(91);
            _h.Int(switchNode.Sections.Count);
            _h.Int(switchNode.Pos);
            return;
        }
        if (node is BoundOutCall outcallNode)
        {
            _h.Int(16);
            _h.Int(outcallNode.Outs.Count);
            Type(outcallNode.Type);
            _h.Int(outcallNode.Pos);
            return;
        }
        if (node is BoundInvoke invokeNode)
        {
            _h.Int(64);
            _h.Int(invokeNode.Args.Count);
            Type(invokeNode.Type);
            _h.Int(invokeNode.Pos);
            return;
        }
        if (node is ThisPlace thisplaceNode)
        {
            _h.Int(2);
            Type(thisplaceNode.Type);
            _h.Int(thisplaceNode.Pos);
            return;
        }
        if (node is IndexerPlace indexerplaceNode)
        {
            _h.Int(8);
            Type(indexerplaceNode.Type);
            _h.Int(indexerplaceNode.Pos);
            return;
        }
        if (node is CellPlace cellplaceNode)
        {
            _h.Int(1);
            Local(cellplaceNode.Local);
            Type(cellplaceNode.Type);
            _h.Int(cellplaceNode.Pos);
            return;
        }
        if (node is StructFieldPlace structfieldplaceNode)
        {
            _h.Int(4);
            Sym(structfieldplaceNode.Field);
            Type(structfieldplaceNode.Type);
            _h.Int(structfieldplaceNode.Pos);
            return;
        }
        if (node is DiscardPlace discardplaceNode)
        {
            _h.Int(9);
            Type(discardplaceNode.Type);
            _h.Int(discardplaceNode.Pos);
            return;
        }
        if (node is PlaceArg placeargNode)
        {
            _h.Int(10);
            Type(placeargNode.Type);
            _h.Int(placeargNode.Pos);
            return;
        }
        if (node is BoundRecord recordNode)
        {
            _h.Int(18);
            Syms(recordNode.Members);
            _h.Int(recordNode.Values.Count);
            Type(recordNode.Type);
            _h.Int(recordNode.Pos);
            return;
        }
        if (node is BoundHostOperator hostoperatorNode)
        {
            _h.Int(19);
            Str(hostoperatorNode.Op);
            _h.Int(hostoperatorNode.Operands.Count);
            Type(hostoperatorNode.Type);
            _h.Int(hostoperatorNode.Pos);
            return;
        }
        if (node is BoundObjectInit objectinitNode)
        {
            _h.Int(21);
            Local(objectinitNode.Hole);
            _h.Int(objectinitNode.Inits.Count);
            Type(objectinitNode.Type);
            _h.Int(objectinitNode.Pos);
            return;
        }
        if (node is BoundClone cloneNode)
        {
            _h.Int(22);
            Type(cloneNode.Type);
            _h.Int(cloneNode.Pos);
            return;
        }
        if (node is BoundItems itemsNode)
        {
            _h.Int(24);
            _h.Int(itemsNode.Items.Count);
            Type(itemsNode.Type);
            _h.Int(itemsNode.Pos);
            return;
        }
        if (node is BoundEntries entriesNode)
        {
            _h.Int(25);
            _h.Int(entriesNode.Pairs.Count);
            Type(entriesNode.Type);
            _h.Int(entriesNode.Pos);
            return;
        }
        if (node is BoundListCopy listcopyNode)
        {
            _h.Int(26);
            Type(listcopyNode.Type);
            _h.Int(listcopyNode.Pos);
            return;
        }
        if (node is BoundCount countNode)
        {
            _h.Int(27);
            Type(countNode.Type);
            _h.Int(countNode.Pos);
            return;
        }
        if (node is BoundNewArray newarrayNode)
        {
            _h.Int(28);
            Type(newarrayNode.Type);
            _h.Int(newarrayNode.Pos);
            return;
        }
        if (node is BoundLifted liftedNode)
        {
            _h.Int(31);
            _h.Int((int)liftedNode.Op);
            Type(liftedNode.Type);
            _h.Int(liftedNode.Pos);
            return;
        }
        if (node is BoundLiftedUnary liftedunaryNode)
        {
            _h.Int(32);
            _h.Int((int)liftedunaryNode.Op);
            Type(liftedunaryNode.Type);
            _h.Int(liftedunaryNode.Pos);
            return;
        }
        if (node is BoundCoalesce coalesceNode)
        {
            _h.Int(34);
            Type(coalesceNode.Type);
            _h.Int(coalesceNode.Pos);
            return;
        }
        if (node is BoundConditionalAccess conditionalaccessNode)
        {
            _h.Int(35);
            Local(conditionalaccessNode.Hole);
            Type(conditionalaccessNode.Type);
            _h.Int(conditionalaccessNode.Pos);
            return;
        }
        if (node is BoundFormat formatNode)
        {
            _h.Int(36);
            Str(formatNode.Format);
            Type(formatNode.Type);
            _h.Int(formatNode.Pos);
            return;
        }
        if (node is BoundPad padNode)
        {
            _h.Int(37);
            _h.Int(padNode.Width);
            Type(padNode.Type);
            _h.Int(padNode.Pos);
            return;
        }
        if (node is BoundInterpolation interpolationNode)
        {
            _h.Int(38);
            _h.Int(interpolationNode.Parts.Count);
            Type(interpolationNode.Type);
            _h.Int(interpolationNode.Pos);
            return;
        }
        if (node is BoundInterpHole interpholeNode)
        {
            _h.Int(39);
            Str(interpholeNode.Format);
            _h.Int(interpholeNode.Aligned ? 1 : 0);
            _h.Int(interpholeNode.Width);
            Type(interpholeNode.Type);
            _h.Int(interpholeNode.Pos);
            return;
        }
        if (node is BoundTypeTest typetestNode)
        {
            _h.Int(44);
            Type(typetestNode.Target);
            Type(typetestNode.Type);
            _h.Int(typetestNode.Pos);
            return;
        }
        if (node is BoundLambda lambdaNode)
        {
            _h.Int(45);
            Function(lambdaNode.Lambda);
            Locals(lambdaNode.Params);
            Type(lambdaNode.Type);
            _h.Int(lambdaNode.Pos);
            return;
        }
        if (node is BoundMakeClosure makeclosureNode)
        {
            _h.Int(46);
            Function(makeclosureNode.Lambda);
            Locals(makeclosureNode.Cells);
            Type(makeclosureNode.Type);
            _h.Int(makeclosureNode.Pos);
            return;
        }
        if (node is BoundMethodGroup methodgroupNode)
        {
            _h.Int(47);
            Sym(methodgroupNode.Method);
            Types(methodgroupNode.OwnerArgs);
            Types(methodgroupNode.TypeArgs);
            Type(methodgroupNode.Type);
            _h.Int(methodgroupNode.Pos);
            return;
        }
        if (node is BoundOp opNode)
        {
            _h.Int(48);
            _h.Int((int)opNode.Op);
            _h.Int(opNode.Args.Count);
            Type(opNode.Type);
            _h.Int(opNode.Pos);
            return;
        }
        if (node is BoundTuple tupleNode)
        {
            _h.Int(49);
            _h.Int(tupleNode.Items.Count);
            Type(tupleNode.Type);
            _h.Int(tupleNode.Pos);
            return;
        }
        if (node is BoundDefault defaultNode)
        {
            _h.Int(50);
            Type(defaultNode.Type);
            _h.Int(defaultNode.Pos);
            return;
        }
        if (node is BoundCopy copyNode)
        {
            _h.Int(51);
            Type(copyNode.Type);
            _h.Int(copyNode.Pos);
            return;
        }
        if (node is BoundGet getNode)
        {
            _h.Int(52);
            _h.Int(getNode.Recv != null ? 1 : 0);
            Sym(getNode.Property);
            Type(getNode.Type);
            _h.Int(getNode.Pos);
            return;
        }
        if (node is BoundSet setNode)
        {
            _h.Int(53);
            _h.Int(setNode.Recv != null ? 1 : 0);
            Sym(setNode.Property);
            Type(setNode.Type);
            _h.Int(setNode.Pos);
            return;
        }
        if (node is BoundBox boxNode)
        {
            _h.Int(54);
            Type(boxNode.Type);
            _h.Int(boxNode.Pos);
            return;
        }
        if (node is BoundUnbox unboxNode)
        {
            _h.Int(55);
            Type(unboxNode.Type);
            _h.Int(unboxNode.Pos);
            return;
        }
        if (node is BoundUpcast upcastNode)
        {
            _h.Int(56);
            Type(upcastNode.Type);
            _h.Int(upcastNode.Pos);
            return;
        }
        if (node is BoundCast castNode)
        {
            _h.Int(57);
            Type(castNode.Type);
            _h.Int(castNode.Pos);
            return;
        }
        if (node is BoundAs asNode)
        {
            _h.Int(58);
            Type(asNode.Type);
            _h.Int(asNode.Pos);
            return;
        }
        if (node is BoundNumConvert numconvertNode)
        {
            _h.Int(59);
            _h.Int((int)numconvertNode.Kind);
            Type(numconvertNode.Type);
            _h.Int(numconvertNode.Pos);
            return;
        }
        if (node is BoundNullableWrap nullablewrapNode)
        {
            _h.Int(60);
            Type(nullablewrapNode.Type);
            _h.Int(nullablewrapNode.Pos);
            return;
        }
        if (node is BoundNullableValue nullablevalueNode)
        {
            _h.Int(61);
            Type(nullablevalueNode.Type);
            _h.Int(nullablevalueNode.Pos);
            return;
        }
        if (node is BoundEquality equalityNode)
        {
            _h.Int(62);
            _h.Int(equalityNode.Equal ? 1 : 0);
            Type(equalityNode.Type);
            _h.Int(equalityNode.Pos);
            return;
        }
        if (node is BoundEqualityFunction equalityfunctionNode)
        {
            _h.Int(63);
            Type(equalityfunctionNode.Element);
            Type(equalityfunctionNode.Type);
            _h.Int(equalityfunctionNode.Pos);
            return;
        }
        if (node is BoundSequence sequenceNode)
        {
            _h.Int(65);
            _h.Int(sequenceNode.Before.Count);
            Type(sequenceNode.Type);
            _h.Int(sequenceNode.Pos);
            return;
        }
        if (node is BoundSwitchExpr switchexprNode)
        {
            _h.Int(67);
            _h.Int(switchexprNode.Arms.Count);
            Type(switchexprNode.Type);
            _h.Int(switchexprNode.Pos);
            return;
        }
        if (node is BoundSwitchArm)
        {
            _h.Int(68);
            return;
        }
        if (node is BoundRelationalPattern relationalpatternNode)
        {
            _h.Int(72);
            _h.Int((int)relationalpatternNode.Op);
            _h.Int(relationalpatternNode.Pos);
            return;
        }
        if (node is BoundPropertyPattern propertypatternNode)
        {
            _h.Int(74);
            TypeOrNone(propertypatternNode.Target);
            _h.Int(propertypatternNode.Members.Count);
            _h.Int(propertypatternNode.Pos);
            return;
        }
        if (node is BoundMemberPattern memberpatternNode)
        {
            _h.Int(75);
            Sym(memberpatternNode.Member);
            _h.Int(memberpatternNode.Accessed ? 1 : 0);
            Type(memberpatternNode.Type);
            return;
        }
        if (node is BoundNotPattern notpatternNode)
        {
            _h.Int(76);
            _h.Int(notpatternNode.Pos);
            return;
        }
        if (node is BoundAndPattern andpatternNode)
        {
            _h.Int(77);
            TypeOrNone(andpatternNode.Narrowed);
            _h.Int(andpatternNode.Pos);
            return;
        }
        if (node is BoundOrPattern orpatternNode)
        {
            _h.Int(78);
            _h.Int(orpatternNode.Pos);
            return;
        }
        if (node is BoundDiscardPattern discardpatternNode)
        {
            _h.Int(79);
            _h.Int(discardpatternNode.Pos);
            return;
        }
        if (node is BoundCellDecl celldeclNode)
        {
            _h.Int(83);
            Local(celldeclNode.Local);
            _h.Int(celldeclNode.Init != null ? 1 : 0);
            Type(celldeclNode.DeclaredType);
            _h.Int(celldeclNode.Pos);
            return;
        }
        if (node is BoundDoWhile dowhileNode)
        {
            _h.Int(86);
            _h.Int(dowhileNode.Pos);
            return;
        }
        if (node is BoundDeconstruct deconstructNode)
        {
            _h.Int(90);
            _h.Int(deconstructNode.Targets.Count);
            _h.Int(deconstructNode.Values.Count);
            _h.Int(deconstructNode.Pos);
            return;
        }
        if (node is BoundLabeled labeledNode)
        {
            _h.Int(92);
            Label(labeledNode.Label);
            _h.Int(labeledNode.Pos);
            return;
        }
        if (node is BoundLoop loopNode)
        {
            _h.Int(93);
            Label(loopNode.Label);
            _h.Int(loopNode.Pos);
            return;
        }
        if (node is BoundLeave leaveNode)
        {
            _h.Int(94);
            Label(leaveNode.Label);
            _h.Int(leaveNode.Pos);
            return;
        }
        if (node is BoundNoMatch nomatchNode)
        {
            _h.Int(95);
            _h.Int(nomatchNode.Pos);
            return;
        }
    }

    private void Type(TypeSym t) => _h.Hash(t.Id);

    private void TypeOrNone(TypeSym? t)
    {
        if (t == null)
        {
            _h.Int(0);
            return;
        }
        _h.Int(1);
        _h.Hash(t.Id);
    }

    private void Types(List<TypeSym>? ts)
    {
        if (ts == null)
        {
            _h.Int(-1);
            return;
        }
        _h.Int(ts.Count);
        foreach (var t in ts) _h.Hash(t.Id);
    }

    // A member the program declares is its entity and the row of its declaration (Signatures: what the tree depends on of it); a member of a built-in type is the row of its catalog
    private void Sym(Symbol s)
    {
        if (s.Id != null)
        {
            _h.Int(1);
            _h.Hash(s.Id.Hash);
            Hash128 sig;
            if (!_sigs.TryGetValue(s, out sig))
            {
                sig = Signatures.Of(s);
                _sigs[s] = sig;
            }
            _h.Hash(sig);
            return;
        }
        _h.Int(2);
        Str(s.BuiltinOwner);
        Str(s.Builtin);
        Str(s.Name);
    }

    private void SymOrNone(Symbol? s)
    {
        if (s == null) _h.Int(0);
        else Sym(s);
    }

    private void Syms(List<Symbol> ss)
    {
        _h.Int(ss.Count);
        foreach (var s in ss) Sym(s);
    }

    // A local is the number of its first use in the tree; that use also gives what the local is
    private void Local(LocalSym l)
    {
        int n;
        if (_locals.TryGetValue(l, out n))
        {
            _h.Int(n);
            return;
        }
        n = _locals.Count;
        _locals[l] = n;
        _h.Int(n);
        Str(l.Name);
        _h.Hash(l.Type.Id);
        _h.Int((l.IsParam ? 1 : 0) | (l.IsOut ? 2 : 0));
    }

    private void LocalOrNone(LocalSym? l)
    {
        if (l == null) _h.Int(-1);
        else Local(l);
    }

    // A function value is its number in the function around it (where it is in the tree says which function that is)
    private void Function(LambdaSym f) => _h.Int(f.Ordinal);

    private void Locals(List<LocalSym> ls)
    {
        _h.Int(ls.Count);
        foreach (var l in ls) Local(l);
    }

    private void Label(BoundLabel label)
    {
        int n;
        if (!_labels.TryGetValue(label, out n))
        {
            n = _labels.Count;
            _labels[label] = n;
        }
        _h.Int(n);
    }

    private void Const(ConstValue c)
    {
        _h.Int((int)c.Kind);
        if (c.Kind == ConstKind.Int) _h.Int(c.I);
        else if (c.Kind == ConstKind.Float) _h.Float(c.F);
        else if (c.Kind == ConstKind.Bool) _h.Int(c.B ? 1 : 0);
        else if (c.Kind == ConstKind.String) Str(c.S);
    }

    // A text is its length and its bytes
    private void Str(string s)
    {
        var b = new Utf8Bytes(s);
        _h.Int(b.Length);
        _h.Bytes(b);
    }
}

/// <summary>stage の木に、その stage に無い kind の node が無いかを確かめる。kind ごとの stage は Bound.cs の record の前の行 (`// Stages:`) にある。</summary>
public sealed class BoundVerifier
{
    private readonly BoundStage _stage;
    // The first node the stage does not have
    private object? _found;

    private BoundVerifier(BoundStage stage)
    {
        _stage = stage;
    }

    /// <summary>stage の木 root の、最初の stage に無い node の説明。全部の node がその stage にあれば ""。</summary>
    public static string Violation(BoundStage stage, BoundBlock root)
    {
        var v = new BoundVerifier(stage);
        v.Walk(root);
        return v._found != null ? BoundNodes.Name(v._found) + " is not in a tree of the stage " + StageName(stage) : "";
    }

    private void Found(object node)
    {
        if (_found == null) _found = node;
    }

    private void Walk(object node)
    {
        if (node is LocalPlace) return;
        if (node is BoundConst) return;
        if (node is FieldPlace fieldplaceNode)
        {
            Walk(fieldplaceNode.Recv);
            return;
        }
        if (node is BoundBinary binaryNode)
        {
            Walk(binaryNode.L);
            Walk(binaryNode.R);
            return;
        }
        if (node is BoundBlock blockNode)
        {
            foreach (var x in blockNode.Stats) Walk(x);
            return;
        }
        if (node is BoundCall callNode)
        {
            if (callNode.Recv != null) Walk(callNode.Recv);
            foreach (var x in callNode.Args) Walk(x);
            return;
        }
        if (node is ThisValue) return;
        if (node is BoundExprStat exprstatNode)
        {
            Walk(exprstatNode.E);
            return;
        }
        if (node is BoundReturn returnNode)
        {
            if (returnNode.Value != null) Walk(returnNode.Value);
            return;
        }
        if (node is BoundIf ifNode)
        {
            Walk(ifNode.Cond);
            Walk(ifNode.Then);
            if (ifNode.Else != null) Walk(ifNode.Else);
            return;
        }
        if (node is BoundLocalDecl localdeclNode)
        {
            if (localdeclNode.Init != null) Walk(localdeclNode.Init);
            return;
        }
        if (node is BoundAssign assignNode)
        {
            Walk(assignNode.Target);
            Walk(assignNode.Value);
            return;
        }
        if (node is BoundNonNull nonnullNode)
        {
            Walk(nonnullNode.E);
            return;
        }
        if (node is PropertyPlace propertyplaceNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core || _stage == BoundStage.Ordered)) Found(node);
            if (propertyplaceNode.Recv != null) Walk(propertyplaceNode.Recv);
            return;
        }
        if (node is BoundBuiltinCall builtincallNode)
        {
            if (builtincallNode.Recv != null) Walk(builtincallNode.Recv);
            foreach (var x in builtincallNode.Args) Walk(x);
            return;
        }
        if (node is ElementPlace elementplaceNode)
        {
            Walk(elementplaceNode.Recv);
            Walk(elementplaceNode.Index);
            return;
        }
        if (node is BoundConversion conversionNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core || _stage == BoundStage.Ordered)) Found(node);
            Walk(conversionNode.E);
            return;
        }
        if (node is BoundCase caseNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(caseNode.Pattern);
            if (caseNode.When != null) Walk(caseNode.When);
            return;
        }
        if (node is BoundTypePattern)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            return;
        }
        if (node is BoundNew newNode)
        {
            foreach (var x in newNode.Args) Walk(x);
            return;
        }
        if (node is BoundConstPattern constpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(constpatternNode.Value);
            return;
        }
        if (node is BoundIsPattern ispatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(ispatternNode.Input);
            Walk(ispatternNode.Pattern);
            return;
        }
        if (node is BoundSwitchSection switchsectionNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in switchsectionNode.Cases) Walk(x);
            Walk(switchsectionNode.Body);
            return;
        }
        if (node is BoundUnary unaryNode)
        {
            Walk(unaryNode.E);
            return;
        }
        if (node is BoundBuiltinMember builtinmemberNode)
        {
            Walk(builtinmemberNode.Recv);
            return;
        }
        if (node is BoundConditional conditionalNode)
        {
            Walk(conditionalNode.Cond);
            Walk(conditionalNode.WhenTrue);
            Walk(conditionalNode.WhenFalse);
            return;
        }
        if (node is BoundForeach foreachNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(foreachNode.Collection);
            Walk(foreachNode.Body);
            return;
        }
        if (node is BoundNewCollection) return;
        if (node is StaticPlace) return;
        if (node is BoundCompoundAssign compoundassignNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core)) Found(node);
            Walk(compoundassignNode.Target);
            Walk(compoundassignNode.Value);
            return;
        }
        if (node is BoundWhile whileNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(whileNode.Cond);
            Walk(whileNode.Body);
            if (whileNode.Step != null) Walk(whileNode.Step);
            return;
        }
        if (node is BoundBreak)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            return;
        }
        if (node is BoundScope scopeNode)
        {
            Walk(scopeNode.Body);
            return;
        }
        if (node is BoundContinue)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            return;
        }
        if (node is BoundWith withNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(withNode.Src);
            foreach (var x in withNode.Values) Walk(x);
            return;
        }
        if (node is BoundSwitch switchNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(switchNode.Input);
            foreach (var x in switchNode.Sections) Walk(x);
            return;
        }
        if (node is BoundOutCall outcallNode)
        {
            Walk(outcallNode.Call);
            foreach (var x in outcallNode.Outs) Walk(x);
            return;
        }
        if (node is BoundInvoke invokeNode)
        {
            Walk(invokeNode.Callee);
            foreach (var x in invokeNode.Args) Walk(x);
            return;
        }
        if (node is ThisPlace) return;
        if (node is IndexerPlace indexerplaceNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core || _stage == BoundStage.Ordered)) Found(node);
            Walk(indexerplaceNode.Recv);
            Walk(indexerplaceNode.Index);
            return;
        }
        if (node is CellPlace)
        {
            if (!(_stage == BoundStage.Lifted)) Found(node);
            return;
        }
        if (node is StructFieldPlace structfieldplaceNode)
        {
            Walk(structfieldplaceNode.Recv);
            return;
        }
        if (node is PlaceArg placeargNode)
        {
            Walk(placeargNode.Place);
            return;
        }
        if (node is BoundRecord recordNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in recordNode.Values) Walk(x);
            return;
        }
        if (node is BoundHostOperator hostoperatorNode)
        {
            foreach (var x in hostoperatorNode.Operands) Walk(x);
            return;
        }
        if (node is BoundObjectInit objectinitNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(objectinitNode.Source);
            foreach (var x in objectinitNode.Inits) Walk(x);
            return;
        }
        if (node is BoundClone cloneNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(cloneNode.E);
            return;
        }
        if (node is BoundItems itemsNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in itemsNode.Items) Walk(x);
            return;
        }
        if (node is BoundEntries entriesNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in entriesNode.Pairs) Walk(x);
            return;
        }
        if (node is BoundListCopy listcopyNode)
        {
            Walk(listcopyNode.Source);
            return;
        }
        if (node is BoundCount countNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(countNode.E);
            return;
        }
        if (node is BoundNewArray newarrayNode)
        {
            Walk(newarrayNode.Length);
            return;
        }
        if (node is BoundLifted liftedNode)
        {
            Walk(liftedNode.L);
            Walk(liftedNode.R);
            return;
        }
        if (node is BoundLiftedUnary liftedunaryNode)
        {
            Walk(liftedunaryNode.E);
            return;
        }
        if (node is BoundCoalesce coalesceNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(coalesceNode.L);
            Walk(coalesceNode.R);
            return;
        }
        if (node is BoundConditionalAccess conditionalaccessNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(conditionalaccessNode.Recv);
            Walk(conditionalaccessNode.WhenNotNull);
            return;
        }
        if (node is BoundFormat formatNode)
        {
            Walk(formatNode.E);
            return;
        }
        if (node is BoundPad padNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(padNode.E);
            return;
        }
        if (node is BoundInterpolation interpolationNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in interpolationNode.Parts) Walk(x);
            return;
        }
        if (node is BoundInterpHole interpholeNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(interpholeNode.Value);
            return;
        }
        if (node is BoundTypeTest typetestNode)
        {
            if (!(_stage == BoundStage.Closed || _stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(typetestNode.E);
            return;
        }
        if (node is BoundLambda lambdaNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit)) Found(node);
            Walk(lambdaNode.Body);
            return;
        }
        if (node is BoundMakeClosure)
        {
            if (!(_stage == BoundStage.Lifted)) Found(node);
            return;
        }
        if (node is BoundOp opNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            foreach (var x in opNode.Args) Walk(x);
            return;
        }
        if (node is BoundTuple tupleNode)
        {
            foreach (var x in tupleNode.Items) Walk(x);
            return;
        }
        if (node is BoundCopy copyNode)
        {
            Walk(copyNode.E);
            return;
        }
        if (node is BoundGet getNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            if (getNode.Recv != null) Walk(getNode.Recv);
            return;
        }
        if (node is BoundSet setNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            if (setNode.Recv != null) Walk(setNode.Recv);
            Walk(setNode.Value);
            return;
        }
        if (node is BoundBox boxNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(boxNode.E);
            return;
        }
        if (node is BoundUnbox unboxNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(unboxNode.E);
            return;
        }
        if (node is BoundUpcast upcastNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(upcastNode.E);
            return;
        }
        if (node is BoundCast castNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(castNode.E);
            return;
        }
        if (node is BoundAs asNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(asNode.E);
            return;
        }
        if (node is BoundNumConvert numconvertNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(numconvertNode.E);
            return;
        }
        if (node is BoundNullableWrap nullablewrapNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(nullablewrapNode.E);
            return;
        }
        if (node is BoundNullableValue nullablevalueNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(nullablevalueNode.E);
            return;
        }
        if (node is BoundEquality equalityNode)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(equalityNode.L);
            Walk(equalityNode.R);
            return;
        }
        if (node is BoundEqualityFunction)
        {
            if (!(_stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            return;
        }
        if (node is BoundSequence sequenceNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core)) Found(node);
            foreach (var x in sequenceNode.Before) Walk(x);
            Walk(sequenceNode.Value);
            return;
        }
        if (node is BoundSwitchExpr switchexprNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(switchexprNode.Input);
            foreach (var x in switchexprNode.Arms) Walk(x);
            return;
        }
        if (node is BoundSwitchArm switcharmNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(switcharmNode.Case);
            Walk(switcharmNode.Value);
            return;
        }
        if (node is BoundRelationalPattern relationalpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(relationalpatternNode.Value);
            return;
        }
        if (node is BoundPropertyPattern propertypatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            foreach (var x in propertypatternNode.Members) Walk(x);
            return;
        }
        if (node is BoundMemberPattern memberpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(memberpatternNode.Pattern);
            return;
        }
        if (node is BoundNotPattern notpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(notpatternNode.Pattern);
            return;
        }
        if (node is BoundAndPattern andpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(andpatternNode.Left);
            Walk(andpatternNode.Right);
            return;
        }
        if (node is BoundOrPattern orpatternNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(orpatternNode.Left);
            Walk(orpatternNode.Right);
            return;
        }
        if (node is BoundDiscardPattern)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            return;
        }
        if (node is BoundCellDecl celldeclNode)
        {
            if (!(_stage == BoundStage.Lifted)) Found(node);
            if (celldeclNode.Init != null) Walk(celldeclNode.Init);
            return;
        }
        if (node is BoundDoWhile dowhileNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed)) Found(node);
            Walk(dowhileNode.Body);
            Walk(dowhileNode.Cond);
            return;
        }
        if (node is BoundDeconstruct deconstructNode)
        {
            if (!(_stage == BoundStage.Bound || _stage == BoundStage.Closed || _stage == BoundStage.Core)) Found(node);
            foreach (var x in deconstructNode.Targets) Walk(x);
            Walk(deconstructNode.Before);
            foreach (var x in deconstructNode.Values) Walk(x);
            return;
        }
        if (node is BoundLabeled labeledNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(labeledNode.Body);
            return;
        }
        if (node is BoundLoop loopNode)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            Walk(loopNode.Body);
            return;
        }
        if (node is BoundLeave)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            return;
        }
        if (node is BoundNoMatch)
        {
            if (!(_stage == BoundStage.Core || _stage == BoundStage.Ordered || _stage == BoundStage.Explicit || _stage == BoundStage.Lifted)) Found(node);
            return;
        }
    }

    /// <summary>stage from の木が持ちうる kind を、stage to の木も全部持ちうるか。そうなら from の木はそのまま to の木でもある。</summary>
    public static bool Keeps(BoundStage from, BoundStage to)
    {
        if (from == BoundStage.Bound) return to == BoundStage.Bound || to == BoundStage.Closed;
        if (from == BoundStage.Closed) return to == BoundStage.Closed;
        if (from == BoundStage.Core) return to == BoundStage.Core;
        if (from == BoundStage.Ordered) return to == BoundStage.Core || to == BoundStage.Ordered;
        if (from == BoundStage.Explicit) return to == BoundStage.Explicit;
        if (from == BoundStage.Lifted) return to == BoundStage.Lifted;
        return false;
    }

    public static string StageName(BoundStage stage)
    {
        if (stage == BoundStage.Bound) return "Bound";
        if (stage == BoundStage.Closed) return "Closed";
        if (stage == BoundStage.Core) return "Core";
        if (stage == BoundStage.Ordered) return "Ordered";
        if (stage == BoundStage.Explicit) return "Explicit";
        if (stage == BoundStage.Lifted) return "Lifted";
        return "?";
    }
}
