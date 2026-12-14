// Generated from Compiler/Syntax.cs by Compiler/gen-syntaxnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

public static class SyntaxNodes
{
    /// <summary>Gives each child of a node to f, in the order of the record fields. A walk of every node uses this: it makes no list for a node.</summary>
    public static void Each(Syntax node, System.Action<Syntax> f)
    {
        if (node is NameSyntax nameNode)
        {
            if (nameNode.TypeArgs != null)
            {
                foreach (var x in nameNode.TypeArgs) f(x);
            }
        }
        else if (node is MemberAccessSyntax memberaccessNode)
        {
            f(memberaccessNode.Receiver);
            if (memberaccessNode.TypeArgs != null)
            {
                foreach (var x in memberaccessNode.TypeArgs) f(x);
            }
        }
        else if (node is ArgSyntax argNode)
        {
            f(argNode.Value);
        }
        else if (node is TypeNameSyntax typenameNode)
        {
            if (typenameNode.Qualifier != null) f(typenameNode.Qualifier);
            if (typenameNode.Args != null)
            {
                foreach (var x in typenameNode.Args) f(x);
            }
        }
        else if (node is BinarySyntax binaryNode)
        {
            f(binaryNode.Left);
            f(binaryNode.Right);
        }
        else if (node is CallSyntax callNode)
        {
            f(callNode.Callee);
            if (callNode.Args != null)
            {
                foreach (var x in callNode.Args) f(x);
            }
        }
        else if (node is ExprStmtSyntax exprstmtNode)
        {
            f(exprstmtNode.Expr);
        }
        else if (node is StringLiteralSyntax)
        {
        }
        else if (node is IfSyntax ifNode)
        {
            f(ifNode.Cond);
            f(ifNode.Then);
            if (ifNode.Else != null) f(ifNode.Else);
        }
        else if (node is VarDeclaratorSyntax vardeclaratorNode)
        {
            if (vardeclaratorNode.Init != null) f(vardeclaratorNode.Init);
        }
        else if (node is ReturnSyntax returnNode)
        {
            if (returnNode.Value != null) f(returnNode.Value);
        }
        else if (node is BlockSyntax blockNode)
        {
            if (blockNode.Stmts != null)
            {
                foreach (var x in blockNode.Stmts) f(x);
            }
        }
        else if (node is LocalDeclSyntax localdeclNode)
        {
            f(localdeclNode.Type);
            foreach (var x in localdeclNode.Vars) f(x);
        }
        else if (node is PredefTypeSyntax)
        {
        }
        else if (node is ParamSyntax paramNode)
        {
            if (paramNode.Attrs != null)
            {
                foreach (var x in paramNode.Attrs) f(x);
            }
            if (paramNode.Type != null) f(paramNode.Type);
            if (paramNode.Default != null) f(paramNode.Default);
        }
        else if (node is NullLiteralSyntax)
        {
        }
        else if (node is AssignSyntax assignNode)
        {
            f(assignNode.Target);
            f(assignNode.Value);
        }
        else if (node is IntLiteralSyntax)
        {
        }
        else if (node is NewSyntax newNode)
        {
            if (newNode.Type != null) f(newNode.Type);
            if (newNode.Args != null)
            {
                foreach (var x in newNode.Args) f(x);
            }
            if (newNode.Init != null) f(newNode.Init);
        }
        else if (node is BodySyntax bodyNode)
        {
            if (bodyNode.Block != null) f(bodyNode.Block);
            if (bodyNode.Arrow != null) f(bodyNode.Arrow);
        }
        else if (node is IndexSyntax indexNode)
        {
            f(indexNode.Receiver);
            foreach (var x in indexNode.Indices) f(x);
        }
        else if (node is MethodSyntax methodNode)
        {
            if (methodNode.Attrs != null)
            {
                foreach (var x in methodNode.Attrs) f(x);
            }
            f(methodNode.Return);
            if (methodNode.TypeParams != null)
            {
                foreach (var x in methodNode.TypeParams) f(x);
            }
            if (methodNode.Params != null)
            {
                foreach (var x in methodNode.Params) f(x);
            }
            if (methodNode.Constraints != null)
            {
                foreach (var x in methodNode.Constraints) f(x);
            }
            if (methodNode.Body != null) f(methodNode.Body);
        }
        else if (node is CaseLabelSyntax caselabelNode)
        {
            f(caselabelNode.Pattern);
            if (caselabelNode.When != null) f(caselabelNode.When);
        }
        else if (node is IsSyntax isNode)
        {
            f(isNode.Value);
            f(isNode.Pattern);
        }
        else if (node is TypePatternSyntax typepatternNode)
        {
            f(typepatternNode.Type);
        }
        else if (node is BoolLiteralSyntax)
        {
        }
        else if (node is DeclPatternSyntax declpatternNode)
        {
            f(declpatternNode.Type);
        }
        else if (node is SwitchSectionSyntax switchsectionNode)
        {
            foreach (var x in switchsectionNode.Labels) f(x);
            if (switchsectionNode.Stmts != null)
            {
                foreach (var x in switchsectionNode.Stmts) f(x);
            }
        }
        else if (node is NullableTypeSyntax nullabletypeNode)
        {
            f(nullabletypeNode.Elem);
        }
        else if (node is UnarySyntax unaryNode)
        {
            f(unaryNode.Operand);
        }
        else if (node is FieldSyntax fieldNode)
        {
            if (fieldNode.Attrs != null)
            {
                foreach (var x in fieldNode.Attrs) f(x);
            }
            f(fieldNode.Type);
            foreach (var x in fieldNode.Vars) f(x);
        }
        else if (node is ConditionalSyntax conditionalNode)
        {
            f(conditionalNode.Cond);
            f(conditionalNode.WhenTrue);
            f(conditionalNode.WhenFalse);
        }
        else if (node is ForeachSyntax foreachNode)
        {
            if (foreachNode.Type != null) f(foreachNode.Type);
            if (foreachNode.Targets != null)
            {
                foreach (var x in foreachNode.Targets) f(x);
            }
            f(foreachNode.Collection);
            f(foreachNode.Body);
        }
        else if (node is InterpTextSyntax)
        {
        }
        else if (node is InterpHoleSyntax interpholeNode)
        {
            f(interpholeNode.Expr);
            if (interpholeNode.Align != null) f(interpholeNode.Align);
        }
        else if (node is EnumMemberSyntax enummemberNode)
        {
            if (enummemberNode.Value != null) f(enummemberNode.Value);
        }
        else if (node is PostfixSyntax postfixNode)
        {
            f(postfixNode.Operand);
        }
        else if (node is ParenSyntax parenNode)
        {
            f(parenNode.Inner);
        }
        else if (node is ConstPatternSyntax constpatternNode)
        {
            f(constpatternNode.Value);
        }
        else if (node is CharLiteralSyntax)
        {
        }
        else if (node is InterpolatedSyntax interpolatedNode)
        {
            if (interpolatedNode.Parts != null)
            {
                foreach (var x in interpolatedNode.Parts) f(x);
            }
        }
        else if (node is BreakSyntax)
        {
        }
        else if (node is ForSyntax forNode)
        {
            if (forNode.Init != null)
            {
                foreach (var x in forNode.Init) f(x);
            }
            if (forNode.Cond != null) f(forNode.Cond);
            if (forNode.Updates != null)
            {
                foreach (var x in forNode.Updates) f(x);
            }
            f(forNode.Body);
        }
        else if (node is TypeDeclSyntax typedeclNode)
        {
            if (typedeclNode.Attrs != null)
            {
                foreach (var x in typedeclNode.Attrs) f(x);
            }
            if (typedeclNode.TypeParams != null)
            {
                foreach (var x in typedeclNode.TypeParams) f(x);
            }
            if (typedeclNode.Positional != null) f(typedeclNode.Positional);
            if (typedeclNode.Bases != null)
            {
                foreach (var x in typedeclNode.Bases) f(x);
            }
            if (typedeclNode.Constraints != null)
            {
                foreach (var x in typedeclNode.Constraints) f(x);
            }
            if (typedeclNode.Members != null)
            {
                foreach (var x in typedeclNode.Members) f(x);
            }
            if (typedeclNode.DelegateReturn != null) f(typedeclNode.DelegateReturn);
            if (typedeclNode.DelegateParams != null) f(typedeclNode.DelegateParams);
        }
        else if (node is MemberInitSyntax memberinitNode)
        {
            f(memberinitNode.Value);
        }
        else if (node is ContinueSyntax)
        {
        }
        else if (node is WithSyntax withNode)
        {
            f(withNode.Value);
            f(withNode.Init);
        }
        else if (node is ObjectInitSyntax objectinitNode)
        {
            if (objectinitNode.Members != null)
            {
                foreach (var x in objectinitNode.Members) f(x);
            }
        }
        else if (node is WhileSyntax whileNode)
        {
            f(whileNode.Cond);
            f(whileNode.Body);
        }
        else if (node is SwitchSyntax switchNode)
        {
            f(switchNode.Value);
            if (switchNode.Sections != null)
            {
                foreach (var x in switchNode.Sections) f(x);
            }
        }
        else if (node is CompilationUnitSyntax compilationunitNode)
        {
            if (compilationunitNode.Usings != null)
            {
                foreach (var x in compilationunitNode.Usings) f(x);
            }
            if (compilationunitNode.Members != null)
            {
                foreach (var x in compilationunitNode.Members) f(x);
            }
            if (compilationunitNode.Statements != null)
            {
                foreach (var x in compilationunitNode.Statements) f(x);
            }
        }
        else if (node is NamespaceSyntax namespaceNode)
        {
            if (namespaceNode.Usings != null)
            {
                foreach (var x in namespaceNode.Usings) f(x);
            }
            if (namespaceNode.Members != null)
            {
                foreach (var x in namespaceNode.Members) f(x);
            }
        }
        else if (node is AttributeSyntax attributeNode)
        {
            if (attributeNode.Args != null)
            {
                foreach (var x in attributeNode.Args) f(x);
            }
        }
        else if (node is ConstraintSyntax constraintNode)
        {
            if (constraintNode.Types != null)
            {
                foreach (var x in constraintNode.Types) f(x);
            }
        }
        else if (node is ParamListSyntax paramlistNode)
        {
            if (paramlistNode.Params != null)
            {
                foreach (var x in paramlistNode.Params) f(x);
            }
        }
        else if (node is PropertySyntax propertyNode)
        {
            f(propertyNode.Type);
            if (propertyNode.Get != null) f(propertyNode.Get);
            if (propertyNode.Set != null) f(propertyNode.Set);
            if (propertyNode.Init != null) f(propertyNode.Init);
        }
        else if (node is AccessorSyntax accessorNode)
        {
            if (accessorNode.Body != null) f(accessorNode.Body);
        }
        else if (node is CtorSyntax ctorNode)
        {
            if (ctorNode.Params != null)
            {
                foreach (var x in ctorNode.Params) f(x);
            }
            if (ctorNode.Init != null) f(ctorNode.Init);
            if (ctorNode.Body != null) f(ctorNode.Body);
        }
        else if (node is CtorInitSyntax ctorinitNode)
        {
            if (ctorinitNode.Args != null)
            {
                foreach (var x in ctorinitNode.Args) f(x);
            }
        }
        else if (node is OperatorSyntax operatorNode)
        {
            f(operatorNode.Return);
            if (operatorNode.Params != null)
            {
                foreach (var x in operatorNode.Params) f(x);
            }
            if (operatorNode.Body != null) f(operatorNode.Body);
        }
        else if (node is ArrayTypeSyntax arraytypeNode)
        {
            f(arraytypeNode.Elem);
        }
        else if (node is TupleTypeSyntax tupletypeNode)
        {
            foreach (var x in tupletypeNode.Elems) f(x);
        }
        else if (node is DeconstructSyntax deconstructNode)
        {
            if (deconstructNode.Targets != null)
            {
                foreach (var x in deconstructNode.Targets) f(x);
            }
            if (deconstructNode.Value != null) f(deconstructNode.Value);
        }
        else if (node is DoSyntax doNode)
        {
            f(doNode.Body);
            f(doNode.Cond);
        }
        else if (node is TargetSyntax targetNode)
        {
            if (targetNode.Type != null) f(targetNode.Type);
        }
        else if (node is UnsupportedSyntax unsupportedNode)
        {
            if (unsupportedNode.Function != null) f(unsupportedNode.Function);
        }
        else if (node is DefaultSyntax defaultNode)
        {
            if (defaultNode.Type != null) f(defaultNode.Type);
        }
        else if (node is NewArraySyntax newarrayNode)
        {
            if (newarrayNode.Elem != null) f(newarrayNode.Elem);
            if (newarrayNode.Length != null) f(newarrayNode.Length);
            if (newarrayNode.Init != null) f(newarrayNode.Init);
        }
        else if (node is ArrayInitSyntax arrayinitNode)
        {
            if (arrayinitNode.Elems != null)
            {
                foreach (var x in arrayinitNode.Elems) f(x);
            }
        }
        else if (node is IndexInitSyntax indexinitNode)
        {
            f(indexinitNode.Key);
            f(indexinitNode.Value);
        }
        else if (node is CollectionInitSyntax collectioninitNode)
        {
            if (collectioninitNode.Elems != null)
            {
                foreach (var x in collectioninitNode.Elems) f(x);
            }
        }
        else if (node is CollectionExprSyntax collectionexprNode)
        {
            if (collectionexprNode.Elems != null)
            {
                foreach (var x in collectionexprNode.Elems) f(x);
            }
        }
        else if (node is PrefixSyntax prefixNode)
        {
            f(prefixNode.Operand);
        }
        else if (node is AsSyntax asNode)
        {
            f(asNode.Value);
            f(asNode.Type);
        }
        else if (node is CastSyntax castNode)
        {
            f(castNode.Type);
            f(castNode.Value);
        }
        else if (node is LambdaSyntax lambdaNode)
        {
            if (lambdaNode.Params != null)
            {
                foreach (var x in lambdaNode.Params) f(x);
            }
            if (lambdaNode.Expr != null) f(lambdaNode.Expr);
            if (lambdaNode.Block != null) f(lambdaNode.Block);
        }
        else if (node is SwitchExprSyntax switchexprNode)
        {
            f(switchexprNode.Value);
            if (switchexprNode.Arms != null)
            {
                foreach (var x in switchexprNode.Arms) f(x);
            }
        }
        else if (node is SwitchArmSyntax switcharmNode)
        {
            f(switcharmNode.Pattern);
            if (switcharmNode.When != null) f(switcharmNode.When);
            f(switcharmNode.Value);
        }
        else if (node is TupleSyntax tupleNode)
        {
            foreach (var x in tupleNode.Elems) f(x);
        }
        else if (node is TypeofSyntax typeofNode)
        {
            f(typeofNode.Type);
        }
        else if (node is CheckedSyntax checkedNode)
        {
            f(checkedNode.Inner);
        }
        else if (node is RelPatternSyntax relpatternNode)
        {
            f(relpatternNode.Value);
        }
        else if (node is NotPatternSyntax notpatternNode)
        {
            f(notpatternNode.Inner);
        }
        else if (node is AndPatternSyntax andpatternNode)
        {
            f(andpatternNode.Left);
            f(andpatternNode.Right);
        }
        else if (node is OrPatternSyntax orpatternNode)
        {
            f(orpatternNode.Left);
            f(orpatternNode.Right);
        }
        else if (node is PropertyPatternSyntax propertypatternNode)
        {
            if (propertypatternNode.Type != null) f(propertypatternNode.Type);
            if (propertypatternNode.Subs != null)
            {
                foreach (var x in propertypatternNode.Subs) f(x);
            }
        }
        else if (node is SubpatternSyntax subpatternNode)
        {
            f(subpatternNode.Pattern);
        }
    }

    /// <summary>The index of the token a node is reported at.</summary>
    public static int At(Syntax node)
    {
        if (node is NameSyntax nameNode) return nameNode.First;
        if (node is MemberAccessSyntax memberaccessNode) return memberaccessNode.First;
        if (node is ArgSyntax argNode) return argNode.First;
        if (node is TypeNameSyntax typenameNode) return typenameNode.NameToken;
        if (node is BinarySyntax binaryNode) return binaryNode.First;
        if (node is CallSyntax callNode) return callNode.First;
        if (node is ExprStmtSyntax exprstmtNode) return exprstmtNode.First;
        if (node is StringLiteralSyntax stringliteralNode) return stringliteralNode.First;
        if (node is IfSyntax ifNode) return ifNode.First;
        if (node is VarDeclaratorSyntax vardeclaratorNode) return vardeclaratorNode.First;
        if (node is ReturnSyntax returnNode) return returnNode.First;
        if (node is BlockSyntax blockNode) return blockNode.First;
        if (node is LocalDeclSyntax localdeclNode) return localdeclNode.First;
        if (node is PredefTypeSyntax predeftypeNode) return predeftypeNode.First;
        if (node is ParamSyntax paramNode) return paramNode.Head;
        if (node is NullLiteralSyntax nullliteralNode) return nullliteralNode.First;
        if (node is UnsupportedSyntax unsupportedNode) return unsupportedNode.AtToken;
        if (node is ExprSyntax) return node.First;
        if (node is StmtSyntax) return node.First;
        if (node is MethodSyntax methodNode) return methodNode.Head;
        if (node is TypePatternSyntax typepatternNode) return At(typepatternNode.Type);
        if (node is DeclPatternSyntax declpatternNode) return declpatternNode.AtToken;
        if (node is NullableTypeSyntax nullabletypeNode) return At(nullabletypeNode.Elem);
        if (node is FieldSyntax fieldNode) return fieldNode.Head;
        if (node is TypeDeclSyntax typedeclNode) return typedeclNode.Head;
        if (node is PropertySyntax propertyNode) return propertyNode.Head;
        if (node is CtorSyntax ctorNode) return ctorNode.Head;
        if (node is OperatorSyntax operatorNode) return operatorNode.Head;
        if (node is ArrayTypeSyntax arraytypeNode) return arraytypeNode.AtToken;
        if (node is AndPatternSyntax andpatternNode) return At(andpatternNode.Left);
        if (node is OrPatternSyntax orpatternNode) return At(orpatternNode.Left);
        if (node is PropertyPatternSyntax propertypatternNode) return propertypatternNode.Type != null ? At(propertypatternNode.Type) : propertypatternNode.First;
        return node.First;
    }

    /// <summary>The record name of a node.</summary>
    public static string Name(Syntax node)
    {
        if (node is NameSyntax) return "NameSyntax";
        if (node is MemberAccessSyntax) return "MemberAccessSyntax";
        if (node is ArgSyntax) return "ArgSyntax";
        if (node is TypeNameSyntax) return "TypeNameSyntax";
        if (node is BinarySyntax) return "BinarySyntax";
        if (node is CallSyntax) return "CallSyntax";
        if (node is ExprStmtSyntax) return "ExprStmtSyntax";
        if (node is StringLiteralSyntax) return "StringLiteralSyntax";
        if (node is IfSyntax) return "IfSyntax";
        if (node is VarDeclaratorSyntax) return "VarDeclaratorSyntax";
        if (node is ReturnSyntax) return "ReturnSyntax";
        if (node is BlockSyntax) return "BlockSyntax";
        if (node is LocalDeclSyntax) return "LocalDeclSyntax";
        if (node is PredefTypeSyntax) return "PredefTypeSyntax";
        if (node is ParamSyntax) return "ParamSyntax";
        if (node is NullLiteralSyntax) return "NullLiteralSyntax";
        if (node is AssignSyntax) return "AssignSyntax";
        if (node is IntLiteralSyntax) return "IntLiteralSyntax";
        if (node is NewSyntax) return "NewSyntax";
        if (node is BodySyntax) return "BodySyntax";
        if (node is IndexSyntax) return "IndexSyntax";
        if (node is MethodSyntax) return "MethodSyntax";
        if (node is CaseLabelSyntax) return "CaseLabelSyntax";
        if (node is IsSyntax) return "IsSyntax";
        if (node is TypePatternSyntax) return "TypePatternSyntax";
        if (node is BoolLiteralSyntax) return "BoolLiteralSyntax";
        if (node is DeclPatternSyntax) return "DeclPatternSyntax";
        if (node is SwitchSectionSyntax) return "SwitchSectionSyntax";
        if (node is NullableTypeSyntax) return "NullableTypeSyntax";
        if (node is UnarySyntax) return "UnarySyntax";
        if (node is FieldSyntax) return "FieldSyntax";
        if (node is ConditionalSyntax) return "ConditionalSyntax";
        if (node is ForeachSyntax) return "ForeachSyntax";
        if (node is InterpTextSyntax) return "InterpTextSyntax";
        if (node is InterpHoleSyntax) return "InterpHoleSyntax";
        if (node is EnumMemberSyntax) return "EnumMemberSyntax";
        if (node is PostfixSyntax) return "PostfixSyntax";
        if (node is ParenSyntax) return "ParenSyntax";
        if (node is ConstPatternSyntax) return "ConstPatternSyntax";
        if (node is CharLiteralSyntax) return "CharLiteralSyntax";
        if (node is InterpolatedSyntax) return "InterpolatedSyntax";
        if (node is BreakSyntax) return "BreakSyntax";
        if (node is ForSyntax) return "ForSyntax";
        if (node is TypeDeclSyntax) return "TypeDeclSyntax";
        if (node is MemberInitSyntax) return "MemberInitSyntax";
        if (node is ContinueSyntax) return "ContinueSyntax";
        if (node is WithSyntax) return "WithSyntax";
        if (node is ObjectInitSyntax) return "ObjectInitSyntax";
        if (node is WhileSyntax) return "WhileSyntax";
        if (node is SwitchSyntax) return "SwitchSyntax";
        if (node is CompilationUnitSyntax) return "CompilationUnitSyntax";
        if (node is UsingSyntax) return "UsingSyntax";
        if (node is NamespaceSyntax) return "NamespaceSyntax";
        if (node is AttributeSyntax) return "AttributeSyntax";
        if (node is TypeParamSyntax) return "TypeParamSyntax";
        if (node is ConstraintSyntax) return "ConstraintSyntax";
        if (node is ParamListSyntax) return "ParamListSyntax";
        if (node is PropertySyntax) return "PropertySyntax";
        if (node is AccessorSyntax) return "AccessorSyntax";
        if (node is CtorSyntax) return "CtorSyntax";
        if (node is CtorInitSyntax) return "CtorInitSyntax";
        if (node is OperatorSyntax) return "OperatorSyntax";
        if (node is ArrayTypeSyntax) return "ArrayTypeSyntax";
        if (node is TupleTypeSyntax) return "TupleTypeSyntax";
        if (node is DeconstructSyntax) return "DeconstructSyntax";
        if (node is DoSyntax) return "DoSyntax";
        if (node is TargetSyntax) return "TargetSyntax";
        if (node is DefaultLabelSyntax) return "DefaultLabelSyntax";
        if (node is EmptySyntax) return "EmptySyntax";
        if (node is UnsupportedSyntax) return "UnsupportedSyntax";
        if (node is FloatLiteralSyntax) return "FloatLiteralSyntax";
        if (node is DefaultSyntax) return "DefaultSyntax";
        if (node is NewArraySyntax) return "NewArraySyntax";
        if (node is ArrayInitSyntax) return "ArrayInitSyntax";
        if (node is IndexInitSyntax) return "IndexInitSyntax";
        if (node is CollectionInitSyntax) return "CollectionInitSyntax";
        if (node is CollectionExprSyntax) return "CollectionExprSyntax";
        if (node is PrefixSyntax) return "PrefixSyntax";
        if (node is AsSyntax) return "AsSyntax";
        if (node is CastSyntax) return "CastSyntax";
        if (node is LambdaSyntax) return "LambdaSyntax";
        if (node is ThisSyntax) return "ThisSyntax";
        if (node is SwitchExprSyntax) return "SwitchExprSyntax";
        if (node is SwitchArmSyntax) return "SwitchArmSyntax";
        if (node is TupleSyntax) return "TupleSyntax";
        if (node is TypeofSyntax) return "TypeofSyntax";
        if (node is CheckedSyntax) return "CheckedSyntax";
        if (node is VarPatternSyntax) return "VarPatternSyntax";
        if (node is DiscardPatternSyntax) return "DiscardPatternSyntax";
        if (node is RelPatternSyntax) return "RelPatternSyntax";
        if (node is NotPatternSyntax) return "NotPatternSyntax";
        if (node is AndPatternSyntax) return "AndPatternSyntax";
        if (node is OrPatternSyntax) return "OrPatternSyntax";
        if (node is PropertyPatternSyntax) return "PropertyPatternSyntax";
        if (node is SubpatternSyntax) return "SubpatternSyntax";
        return "?";
    }
}

/// <summary>The check that a tree has the shape the parser gives: the tokens of each child are inside those of its parent.
/// A child without tokens (Last = First - 1) is at a place inside its parent.</summary>
public static class SyntaxVerifier
{
    /// <summary>The first node of the tree whose child is outside it, as text, or "" when there is none.</summary>
    public static string Violation(Syntax root)
    {
        var found = new List<string>();
        Check(root, found);
        return found.Count > 0 ? found[0] : "";
    }

    private static void Check(Syntax node, List<string> found)
    {
        SyntaxNodes.Each(node, c =>
        {
            bool inside = c.Last >= c.First ? node.First <= c.First && c.Last <= node.Last : node.First <= c.First && c.First <= node.Last + 1;
            if (!inside) found.Add(SyntaxNodes.Name(c) + " " + c.First + ".." + c.Last + " is outside " + SyntaxNodes.Name(node) + " " + node.First + ".." + node.Last);
            Check(c, found);
        });
    }
}
