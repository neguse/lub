// Generated from Compiler/Syntax.cs by Compiler/gen-syntaxnodes.py. Do not edit by hand.
using System.Collections.Generic;

namespace Tcs;

public static class SyntaxNodes
{
    /// <summary>Gives each child of a node to f, in the order of the record fields. A walk of every node uses this: it makes no list for a node.</summary>
    public static void Each(Syntax node, System.Action<Syntax> f)
    {
        if (node is NameSyntax) EachName((NameSyntax)node, f);
        else if (node is MemberAccessSyntax) EachMemberAccess((MemberAccessSyntax)node, f);
        else if (node is ArgSyntax) EachArg((ArgSyntax)node, f);
        else if (node is TypeNameSyntax) EachTypeName((TypeNameSyntax)node, f);
        else if (node is BinarySyntax) EachBinary((BinarySyntax)node, f);
        else if (node is CallSyntax) EachCall((CallSyntax)node, f);
        else if (node is ExprStmtSyntax) EachExprStmt((ExprStmtSyntax)node, f);
        else if (node is StringLiteralSyntax) { }
        else if (node is IfSyntax) EachIf((IfSyntax)node, f);
        else if (node is VarDeclaratorSyntax) EachVarDeclarator((VarDeclaratorSyntax)node, f);
        else if (node is ReturnSyntax) EachReturn((ReturnSyntax)node, f);
        else if (node is BlockSyntax) EachBlock((BlockSyntax)node, f);
        else if (node is LocalDeclSyntax) EachLocalDecl((LocalDeclSyntax)node, f);
        else if (node is PredefTypeSyntax) { }
        else if (node is ParamSyntax) EachParam((ParamSyntax)node, f);
        else if (node is NullLiteralSyntax) { }
        else if (node is AssignSyntax) EachAssign((AssignSyntax)node, f);
        else if (node is IntLiteralSyntax) { }
        else if (node is NewSyntax) EachNew((NewSyntax)node, f);
        else if (node is BodySyntax) EachBody((BodySyntax)node, f);
        else if (node is IndexSyntax) EachIndex((IndexSyntax)node, f);
        else if (node is MethodSyntax) EachMethod((MethodSyntax)node, f);
        else if (node is CaseLabelSyntax) EachCaseLabel((CaseLabelSyntax)node, f);
        else if (node is IsSyntax) EachIs((IsSyntax)node, f);
        else if (node is TypePatternSyntax) EachTypePattern((TypePatternSyntax)node, f);
        else if (node is BoolLiteralSyntax) { }
        else if (node is DeclPatternSyntax) EachDeclPattern((DeclPatternSyntax)node, f);
        else if (node is SwitchSectionSyntax) EachSwitchSection((SwitchSectionSyntax)node, f);
        else if (node is NullableTypeSyntax) EachNullableType((NullableTypeSyntax)node, f);
        else if (node is UnarySyntax) EachUnary((UnarySyntax)node, f);
        else if (node is FieldSyntax) EachField((FieldSyntax)node, f);
        else if (node is ConditionalSyntax) EachConditional((ConditionalSyntax)node, f);
        else if (node is ForeachSyntax) EachForeach((ForeachSyntax)node, f);
        else if (node is InterpTextSyntax) { }
        else if (node is InterpHoleSyntax) EachInterpHole((InterpHoleSyntax)node, f);
        else if (node is EnumMemberSyntax) EachEnumMember((EnumMemberSyntax)node, f);
        else if (node is PostfixSyntax) EachPostfix((PostfixSyntax)node, f);
        else if (node is ParenSyntax) EachParen((ParenSyntax)node, f);
        else if (node is ConstPatternSyntax) EachConstPattern((ConstPatternSyntax)node, f);
        else if (node is CharLiteralSyntax) { }
        else if (node is InterpolatedSyntax) EachInterpolated((InterpolatedSyntax)node, f);
        else if (node is BreakSyntax) { }
        else if (node is ForSyntax) EachFor((ForSyntax)node, f);
        else if (node is TypeDeclSyntax) EachTypeDecl((TypeDeclSyntax)node, f);
        else if (node is MemberInitSyntax) EachMemberInit((MemberInitSyntax)node, f);
        else if (node is ContinueSyntax) { }
        else if (node is WithSyntax) EachWith((WithSyntax)node, f);
        else if (node is ObjectInitSyntax) EachObjectInit((ObjectInitSyntax)node, f);
        else if (node is WhileSyntax) EachWhile((WhileSyntax)node, f);
        else if (node is SwitchSyntax) EachSwitch((SwitchSyntax)node, f);
        else if (node is CompilationUnitSyntax) EachCompilationUnit((CompilationUnitSyntax)node, f);
        else if (node is UsingSyntax) EachUsing((UsingSyntax)node, f);
        else if (node is NamespaceSyntax) EachNamespace((NamespaceSyntax)node, f);
        else if (node is AttributeSyntax) EachAttribute((AttributeSyntax)node, f);
        else if (node is ConstraintSyntax) EachConstraint((ConstraintSyntax)node, f);
        else if (node is ParamListSyntax) EachParamList((ParamListSyntax)node, f);
        else if (node is PropertySyntax) EachProperty((PropertySyntax)node, f);
        else if (node is AccessorSyntax) EachAccessor((AccessorSyntax)node, f);
        else if (node is CtorSyntax) EachCtor((CtorSyntax)node, f);
        else if (node is DestructorSyntax) EachDestructor((DestructorSyntax)node, f);
        else if (node is CtorInitSyntax) EachCtorInit((CtorInitSyntax)node, f);
        else if (node is OperatorSyntax) EachOperator((OperatorSyntax)node, f);
        else if (node is EventSyntax) EachEvent((EventSyntax)node, f);
        else if (node is IndexerSyntax) EachIndexer((IndexerSyntax)node, f);
        else if (node is ArrayTypeSyntax) EachArrayType((ArrayTypeSyntax)node, f);
        else if (node is TupleTypeSyntax) EachTupleType((TupleTypeSyntax)node, f);
        else if (node is PointerTypeSyntax) EachPointerType((PointerTypeSyntax)node, f);
        else if (node is RefTypeSyntax) EachRefType((RefTypeSyntax)node, f);
        else if (node is ScopedTypeSyntax) EachScopedType((ScopedTypeSyntax)node, f);
        else if (node is DeconstructSyntax) EachDeconstruct((DeconstructSyntax)node, f);
        else if (node is DoSyntax) EachDo((DoSyntax)node, f);
        else if (node is TargetSyntax) EachTarget((TargetSyntax)node, f);
        else if (node is GotoSyntax) EachGoto((GotoSyntax)node, f);
        else if (node is LabeledSyntax) EachLabeled((LabeledSyntax)node, f);
        else if (node is TrySyntax) EachTry((TrySyntax)node, f);
        else if (node is CatchSyntax) EachCatch((CatchSyntax)node, f);
        else if (node is ThrowSyntax) EachThrow((ThrowSyntax)node, f);
        else if (node is LockSyntax) EachLock((LockSyntax)node, f);
        else if (node is UsingStmtSyntax) EachUsingStmt((UsingStmtSyntax)node, f);
        else if (node is FixedSyntax) EachFixed((FixedSyntax)node, f);
        else if (node is UnsafeSyntax) EachUnsafe((UnsafeSyntax)node, f);
        else if (node is CheckedBlockSyntax) EachCheckedBlock((CheckedBlockSyntax)node, f);
        else if (node is YieldSyntax) EachYield((YieldSyntax)node, f);
        else if (node is LocalFunctionSyntax) EachLocalFunction((LocalFunctionSyntax)node, f);
        else if (node is DefaultSyntax) EachDefault((DefaultSyntax)node, f);
        else if (node is AnonymousObjectSyntax) EachAnonymousObject((AnonymousObjectSyntax)node, f);
        else if (node is StackallocSyntax) EachStackalloc((StackallocSyntax)node, f);
        else if (node is NewArraySyntax) EachNewArray((NewArraySyntax)node, f);
        else if (node is ArrayInitSyntax) EachArrayInit((ArrayInitSyntax)node, f);
        else if (node is IndexInitSyntax) EachIndexInit((IndexInitSyntax)node, f);
        else if (node is CollectionInitSyntax) EachCollectionInit((CollectionInitSyntax)node, f);
        else if (node is CollectionExprSyntax) EachCollectionExpr((CollectionExprSyntax)node, f);
        else if (node is SpreadSyntax) EachSpread((SpreadSyntax)node, f);
        else if (node is RangeSyntax) EachRange((RangeSyntax)node, f);
        else if (node is PrefixSyntax) EachPrefix((PrefixSyntax)node, f);
        else if (node is AsSyntax) EachAs((AsSyntax)node, f);
        else if (node is CastSyntax) EachCast((CastSyntax)node, f);
        else if (node is LambdaSyntax) EachLambda((LambdaSyntax)node, f);
        else if (node is SwitchExprSyntax) EachSwitchExpr((SwitchExprSyntax)node, f);
        else if (node is SwitchArmSyntax) EachSwitchArm((SwitchArmSyntax)node, f);
        else if (node is TupleSyntax) EachTuple((TupleSyntax)node, f);
        else if (node is TypeofSyntax) EachTypeof((TypeofSyntax)node, f);
        else if (node is SizeofSyntax) EachSizeof((SizeofSyntax)node, f);
        else if (node is AnonymousMethodSyntax) EachAnonymousMethod((AnonymousMethodSyntax)node, f);
        else if (node is ThrowExprSyntax) EachThrowExpr((ThrowExprSyntax)node, f);
        else if (node is RefExprSyntax) EachRefExpr((RefExprSyntax)node, f);
        else if (node is QuerySyntax) EachQuery((QuerySyntax)node, f);
        else if (node is QueryClauseSyntax) EachQueryClause((QueryClauseSyntax)node, f);
        else if (node is AwaitSyntax) EachAwait((AwaitSyntax)node, f);
        else if (node is CheckedSyntax) EachChecked((CheckedSyntax)node, f);
        else if (node is ElementsPatternSyntax) EachElementsPattern((ElementsPatternSyntax)node, f);
        else if (node is RelPatternSyntax) EachRelPattern((RelPatternSyntax)node, f);
        else if (node is NotPatternSyntax) EachNotPattern((NotPatternSyntax)node, f);
        else if (node is AndPatternSyntax) EachAndPattern((AndPatternSyntax)node, f);
        else if (node is OrPatternSyntax) EachOrPattern((OrPatternSyntax)node, f);
        else if (node is PropertyPatternSyntax) EachPropertyPattern((PropertyPatternSyntax)node, f);
        else if (node is SubpatternSyntax) EachSubpattern((SubpatternSyntax)node, f);
    }

    private static void EachName(NameSyntax node, System.Action<Syntax> f)
    {
        if (node.TypeArgs != null)
        {
            foreach (var x in node.TypeArgs) f(x);
        }
    }

    private static void EachMemberAccess(MemberAccessSyntax node, System.Action<Syntax> f)
    {
        f(node.Receiver);
        if (node.TypeArgs != null)
        {
            foreach (var x in node.TypeArgs) f(x);
        }
    }

    private static void EachArg(ArgSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachTypeName(TypeNameSyntax node, System.Action<Syntax> f)
    {
        if (node.Qualifier != null) f(node.Qualifier);
        if (node.Args != null)
        {
            foreach (var x in node.Args) f(x);
        }
    }

    private static void EachBinary(BinarySyntax node, System.Action<Syntax> f)
    {
        f(node.Left);
        f(node.Right);
    }

    private static void EachCall(CallSyntax node, System.Action<Syntax> f)
    {
        f(node.Callee);
        if (node.Args != null)
        {
            foreach (var x in node.Args) f(x);
        }
    }

    private static void EachExprStmt(ExprStmtSyntax node, System.Action<Syntax> f)
    {
        f(node.Expr);
    }

    private static void EachIf(IfSyntax node, System.Action<Syntax> f)
    {
        f(node.Cond);
        f(node.Then);
        if (node.Else != null) f(node.Else);
    }

    private static void EachVarDeclarator(VarDeclaratorSyntax node, System.Action<Syntax> f)
    {
        if (node.Init != null) f(node.Init);
    }

    private static void EachReturn(ReturnSyntax node, System.Action<Syntax> f)
    {
        if (node.Value != null) f(node.Value);
    }

    private static void EachBlock(BlockSyntax node, System.Action<Syntax> f)
    {
        if (node.Stmts != null)
        {
            foreach (var x in node.Stmts) f(x);
        }
    }

    private static void EachLocalDecl(LocalDeclSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        foreach (var x in node.Vars) f(x);
    }

    private static void EachParam(ParamSyntax node, System.Action<Syntax> f)
    {
        if (node.Attrs != null)
        {
            foreach (var x in node.Attrs) f(x);
        }
        if (node.Type != null) f(node.Type);
        if (node.Default != null) f(node.Default);
    }

    private static void EachAssign(AssignSyntax node, System.Action<Syntax> f)
    {
        f(node.Target);
        f(node.Value);
    }

    private static void EachNew(NewSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
        if (node.Args != null)
        {
            foreach (var x in node.Args) f(x);
        }
        if (node.Init != null) f(node.Init);
    }

    private static void EachBody(BodySyntax node, System.Action<Syntax> f)
    {
        if (node.Block != null) f(node.Block);
        if (node.Arrow != null) f(node.Arrow);
    }

    private static void EachIndex(IndexSyntax node, System.Action<Syntax> f)
    {
        f(node.Receiver);
        foreach (var x in node.Indices) f(x);
    }

    private static void EachMethod(MethodSyntax node, System.Action<Syntax> f)
    {
        if (node.Attrs != null)
        {
            foreach (var x in node.Attrs) f(x);
        }
        f(node.Return);
        if (node.Interface != null) f(node.Interface);
        if (node.TypeParams != null)
        {
            foreach (var x in node.TypeParams) f(x);
        }
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Constraints != null)
        {
            foreach (var x in node.Constraints) f(x);
        }
        if (node.Body != null) f(node.Body);
    }

    private static void EachCaseLabel(CaseLabelSyntax node, System.Action<Syntax> f)
    {
        f(node.Pattern);
        if (node.When != null) f(node.When);
    }

    private static void EachIs(IsSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        f(node.Pattern);
    }

    private static void EachTypePattern(TypePatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        if (node.Value != null) f(node.Value);
    }

    private static void EachDeclPattern(DeclPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
    }

    private static void EachSwitchSection(SwitchSectionSyntax node, System.Action<Syntax> f)
    {
        foreach (var x in node.Labels) f(x);
        if (node.Stmts != null)
        {
            foreach (var x in node.Stmts) f(x);
        }
    }

    private static void EachNullableType(NullableTypeSyntax node, System.Action<Syntax> f)
    {
        f(node.Elem);
    }

    private static void EachUnary(UnarySyntax node, System.Action<Syntax> f)
    {
        f(node.Operand);
    }

    private static void EachField(FieldSyntax node, System.Action<Syntax> f)
    {
        if (node.Attrs != null)
        {
            foreach (var x in node.Attrs) f(x);
        }
        f(node.Type);
        foreach (var x in node.Vars) f(x);
    }

    private static void EachConditional(ConditionalSyntax node, System.Action<Syntax> f)
    {
        f(node.Cond);
        f(node.WhenTrue);
        f(node.WhenFalse);
    }

    private static void EachForeach(ForeachSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
        if (node.Targets != null)
        {
            foreach (var x in node.Targets) f(x);
        }
        f(node.Collection);
        f(node.Body);
    }

    private static void EachInterpHole(InterpHoleSyntax node, System.Action<Syntax> f)
    {
        f(node.Expr);
        if (node.Align != null) f(node.Align);
    }

    private static void EachEnumMember(EnumMemberSyntax node, System.Action<Syntax> f)
    {
        if (node.Value != null) f(node.Value);
    }

    private static void EachPostfix(PostfixSyntax node, System.Action<Syntax> f)
    {
        f(node.Operand);
    }

    private static void EachParen(ParenSyntax node, System.Action<Syntax> f)
    {
        f(node.Inner);
    }

    private static void EachConstPattern(ConstPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachInterpolated(InterpolatedSyntax node, System.Action<Syntax> f)
    {
        if (node.Parts != null)
        {
            foreach (var x in node.Parts) f(x);
        }
    }

    private static void EachFor(ForSyntax node, System.Action<Syntax> f)
    {
        if (node.Init != null)
        {
            foreach (var x in node.Init) f(x);
        }
        if (node.Cond != null) f(node.Cond);
        if (node.Updates != null)
        {
            foreach (var x in node.Updates) f(x);
        }
        f(node.Body);
    }

    private static void EachTypeDecl(TypeDeclSyntax node, System.Action<Syntax> f)
    {
        if (node.Attrs != null)
        {
            foreach (var x in node.Attrs) f(x);
        }
        if (node.TypeParams != null)
        {
            foreach (var x in node.TypeParams) f(x);
        }
        if (node.Positional != null) f(node.Positional);
        if (node.Bases != null)
        {
            foreach (var x in node.Bases) f(x);
        }
        if (node.Constraints != null)
        {
            foreach (var x in node.Constraints) f(x);
        }
        if (node.Members != null)
        {
            foreach (var x in node.Members) f(x);
        }
        if (node.DelegateReturn != null) f(node.DelegateReturn);
        if (node.DelegateParams != null) f(node.DelegateParams);
    }

    private static void EachMemberInit(MemberInitSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachWith(WithSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        f(node.Init);
    }

    private static void EachObjectInit(ObjectInitSyntax node, System.Action<Syntax> f)
    {
        if (node.Members != null)
        {
            foreach (var x in node.Members) f(x);
        }
    }

    private static void EachWhile(WhileSyntax node, System.Action<Syntax> f)
    {
        f(node.Cond);
        f(node.Body);
    }

    private static void EachSwitch(SwitchSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        if (node.Sections != null)
        {
            foreach (var x in node.Sections) f(x);
        }
    }

    private static void EachCompilationUnit(CompilationUnitSyntax node, System.Action<Syntax> f)
    {
        if (node.Usings != null)
        {
            foreach (var x in node.Usings) f(x);
        }
        if (node.Members != null)
        {
            foreach (var x in node.Members) f(x);
        }
        if (node.Statements != null)
        {
            foreach (var x in node.Statements) f(x);
        }
    }

    private static void EachUsing(UsingSyntax node, System.Action<Syntax> f)
    {
        if (node.TypeArgs != null)
        {
            foreach (var x in node.TypeArgs) f(x);
        }
    }

    private static void EachNamespace(NamespaceSyntax node, System.Action<Syntax> f)
    {
        if (node.Usings != null)
        {
            foreach (var x in node.Usings) f(x);
        }
        if (node.Members != null)
        {
            foreach (var x in node.Members) f(x);
        }
    }

    private static void EachAttribute(AttributeSyntax node, System.Action<Syntax> f)
    {
        if (node.Args != null)
        {
            foreach (var x in node.Args) f(x);
        }
    }

    private static void EachConstraint(ConstraintSyntax node, System.Action<Syntax> f)
    {
        if (node.Types != null)
        {
            foreach (var x in node.Types) f(x);
        }
    }

    private static void EachParamList(ParamListSyntax node, System.Action<Syntax> f)
    {
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
    }

    private static void EachProperty(PropertySyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        if (node.Interface != null) f(node.Interface);
        if (node.Get != null) f(node.Get);
        if (node.Set != null) f(node.Set);
        if (node.Init != null) f(node.Init);
    }

    private static void EachAccessor(AccessorSyntax node, System.Action<Syntax> f)
    {
        if (node.Body != null) f(node.Body);
    }

    private static void EachCtor(CtorSyntax node, System.Action<Syntax> f)
    {
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Init != null) f(node.Init);
        if (node.Body != null) f(node.Body);
    }

    private static void EachDestructor(DestructorSyntax node, System.Action<Syntax> f)
    {
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Body != null) f(node.Body);
    }

    private static void EachCtorInit(CtorInitSyntax node, System.Action<Syntax> f)
    {
        if (node.Args != null)
        {
            foreach (var x in node.Args) f(x);
        }
    }

    private static void EachOperator(OperatorSyntax node, System.Action<Syntax> f)
    {
        f(node.Return);
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Body != null) f(node.Body);
    }

    private static void EachEvent(EventSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        if (node.Interface != null) f(node.Interface);
        foreach (var x in node.Vars) f(x);
        if (node.Add != null) f(node.Add);
        if (node.Remove != null) f(node.Remove);
    }

    private static void EachIndexer(IndexerSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        if (node.Interface != null) f(node.Interface);
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Get != null) f(node.Get);
        if (node.Set != null) f(node.Set);
    }

    private static void EachArrayType(ArrayTypeSyntax node, System.Action<Syntax> f)
    {
        f(node.Elem);
    }

    private static void EachTupleType(TupleTypeSyntax node, System.Action<Syntax> f)
    {
        foreach (var x in node.Elems) f(x);
    }

    private static void EachPointerType(PointerTypeSyntax node, System.Action<Syntax> f)
    {
        f(node.Elem);
    }

    private static void EachRefType(RefTypeSyntax node, System.Action<Syntax> f)
    {
        f(node.Elem);
    }

    private static void EachScopedType(ScopedTypeSyntax node, System.Action<Syntax> f)
    {
        f(node.Elem);
    }

    private static void EachDeconstruct(DeconstructSyntax node, System.Action<Syntax> f)
    {
        if (node.Targets != null)
        {
            foreach (var x in node.Targets) f(x);
        }
        if (node.Value != null) f(node.Value);
    }

    private static void EachDo(DoSyntax node, System.Action<Syntax> f)
    {
        f(node.Body);
        f(node.Cond);
    }

    private static void EachTarget(TargetSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
    }

    private static void EachGoto(GotoSyntax node, System.Action<Syntax> f)
    {
        if (node.Case != null) f(node.Case);
    }

    private static void EachLabeled(LabeledSyntax node, System.Action<Syntax> f)
    {
        f(node.Stmt);
    }

    private static void EachTry(TrySyntax node, System.Action<Syntax> f)
    {
        f(node.Block);
        if (node.Catches != null)
        {
            foreach (var x in node.Catches) f(x);
        }
        if (node.Finally != null) f(node.Finally);
    }

    private static void EachCatch(CatchSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
        if (node.Filter != null) f(node.Filter);
        f(node.Block);
    }

    private static void EachThrow(ThrowSyntax node, System.Action<Syntax> f)
    {
        if (node.Value != null) f(node.Value);
    }

    private static void EachLock(LockSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        f(node.Body);
    }

    private static void EachUsingStmt(UsingStmtSyntax node, System.Action<Syntax> f)
    {
        if (node.Decl != null) f(node.Decl);
        if (node.Value != null) f(node.Value);
        if (node.Body != null) f(node.Body);
    }

    private static void EachFixed(FixedSyntax node, System.Action<Syntax> f)
    {
        f(node.Decl);
        f(node.Body);
    }

    private static void EachUnsafe(UnsafeSyntax node, System.Action<Syntax> f)
    {
        f(node.Block);
    }

    private static void EachCheckedBlock(CheckedBlockSyntax node, System.Action<Syntax> f)
    {
        f(node.Block);
    }

    private static void EachYield(YieldSyntax node, System.Action<Syntax> f)
    {
        if (node.Value != null) f(node.Value);
    }

    private static void EachLocalFunction(LocalFunctionSyntax node, System.Action<Syntax> f)
    {
        f(node.Function);
    }

    private static void EachDefault(DefaultSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
    }

    private static void EachAnonymousObject(AnonymousObjectSyntax node, System.Action<Syntax> f)
    {
        if (node.Members != null)
        {
            foreach (var x in node.Members) f(x);
        }
    }

    private static void EachStackalloc(StackallocSyntax node, System.Action<Syntax> f)
    {
        if (node.Elem != null) f(node.Elem);
        if (node.Length != null) f(node.Length);
        if (node.Init != null) f(node.Init);
    }

    private static void EachNewArray(NewArraySyntax node, System.Action<Syntax> f)
    {
        if (node.Elem != null) f(node.Elem);
        if (node.Length != null) f(node.Length);
        if (node.Init != null) f(node.Init);
    }

    private static void EachArrayInit(ArrayInitSyntax node, System.Action<Syntax> f)
    {
        if (node.Elems != null)
        {
            foreach (var x in node.Elems) f(x);
        }
    }

    private static void EachIndexInit(IndexInitSyntax node, System.Action<Syntax> f)
    {
        f(node.Key);
        f(node.Value);
    }

    private static void EachCollectionInit(CollectionInitSyntax node, System.Action<Syntax> f)
    {
        if (node.Elems != null)
        {
            foreach (var x in node.Elems) f(x);
        }
    }

    private static void EachCollectionExpr(CollectionExprSyntax node, System.Action<Syntax> f)
    {
        if (node.Elems != null)
        {
            foreach (var x in node.Elems) f(x);
        }
    }

    private static void EachSpread(SpreadSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachRange(RangeSyntax node, System.Action<Syntax> f)
    {
        if (node.Left != null) f(node.Left);
        if (node.Right != null) f(node.Right);
    }

    private static void EachPrefix(PrefixSyntax node, System.Action<Syntax> f)
    {
        f(node.Operand);
    }

    private static void EachAs(AsSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        f(node.Type);
    }

    private static void EachCast(CastSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
        f(node.Value);
    }

    private static void EachLambda(LambdaSyntax node, System.Action<Syntax> f)
    {
        if (node.Params != null)
        {
            foreach (var x in node.Params) f(x);
        }
        if (node.Expr != null) f(node.Expr);
        if (node.Block != null) f(node.Block);
    }

    private static void EachSwitchExpr(SwitchExprSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
        if (node.Arms != null)
        {
            foreach (var x in node.Arms) f(x);
        }
    }

    private static void EachSwitchArm(SwitchArmSyntax node, System.Action<Syntax> f)
    {
        f(node.Pattern);
        if (node.When != null) f(node.When);
        f(node.Value);
    }

    private static void EachTuple(TupleSyntax node, System.Action<Syntax> f)
    {
        foreach (var x in node.Elems) f(x);
    }

    private static void EachTypeof(TypeofSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
    }

    private static void EachSizeof(SizeofSyntax node, System.Action<Syntax> f)
    {
        f(node.Type);
    }

    private static void EachAnonymousMethod(AnonymousMethodSyntax node, System.Action<Syntax> f)
    {
        if (node.Params != null) f(node.Params);
        f(node.Block);
    }

    private static void EachThrowExpr(ThrowExprSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachRefExpr(RefExprSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachQuery(QuerySyntax node, System.Action<Syntax> f)
    {
        foreach (var x in node.Clauses) f(x);
    }

    private static void EachQueryClause(QueryClauseSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
        if (node.Exprs != null)
        {
            foreach (var x in node.Exprs) f(x);
        }
    }

    private static void EachAwait(AwaitSyntax node, System.Action<Syntax> f)
    {
        f(node.Operand);
    }

    private static void EachChecked(CheckedSyntax node, System.Action<Syntax> f)
    {
        f(node.Inner);
    }

    private static void EachElementsPattern(ElementsPatternSyntax node, System.Action<Syntax> f)
    {
        if (node.Elems != null)
        {
            foreach (var x in node.Elems) f(x);
        }
    }

    private static void EachRelPattern(RelPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Value);
    }

    private static void EachNotPattern(NotPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Inner);
    }

    private static void EachAndPattern(AndPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Left);
        f(node.Right);
    }

    private static void EachOrPattern(OrPatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Left);
        f(node.Right);
    }

    private static void EachPropertyPattern(PropertyPatternSyntax node, System.Action<Syntax> f)
    {
        if (node.Type != null) f(node.Type);
        if (node.Subs != null)
        {
            foreach (var x in node.Subs) f(x);
        }
    }

    private static void EachSubpattern(SubpatternSyntax node, System.Action<Syntax> f)
    {
        f(node.Pattern);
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
        if (node is AnonymousObjectSyntax anonymousobjectNode) return anonymousobjectNode.Brace;
        if (node is RangeSyntax rangeNode) return rangeNode.OpToken;
        if (node is ExprSyntax) return node.First;
        if (node is LocalFunctionSyntax localfunctionNode) return localfunctionNode.NameToken;
        if (node is StmtSyntax) return node.First;
        if (node is MethodSyntax methodNode) return methodNode.Head;
        if (node is TypePatternSyntax typepatternNode) return At(typepatternNode.Type);
        if (node is DeclPatternSyntax declpatternNode) return declpatternNode.AtToken;
        if (node is NullableTypeSyntax nullabletypeNode) return At(nullabletypeNode.Elem);
        if (node is FieldSyntax fieldNode) return fieldNode.Head;
        if (node is TypeDeclSyntax typedeclNode) return typedeclNode.Head;
        if (node is PropertySyntax propertyNode) return propertyNode.Head;
        if (node is CtorSyntax ctorNode) return ctorNode.Head;
        if (node is DestructorSyntax destructorNode) return destructorNode.Tilde;
        if (node is OperatorSyntax operatorNode) return operatorNode.Head;
        if (node is EventSyntax eventNode) return eventNode.Head;
        if (node is IndexerSyntax indexerNode) return indexerNode.ThisToken;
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
        if (node is DestructorSyntax) return "DestructorSyntax";
        if (node is CtorInitSyntax) return "CtorInitSyntax";
        if (node is OperatorSyntax) return "OperatorSyntax";
        if (node is EventSyntax) return "EventSyntax";
        if (node is IndexerSyntax) return "IndexerSyntax";
        if (node is ArrayTypeSyntax) return "ArrayTypeSyntax";
        if (node is TupleTypeSyntax) return "TupleTypeSyntax";
        if (node is PointerTypeSyntax) return "PointerTypeSyntax";
        if (node is RefTypeSyntax) return "RefTypeSyntax";
        if (node is ScopedTypeSyntax) return "ScopedTypeSyntax";
        if (node is DeconstructSyntax) return "DeconstructSyntax";
        if (node is DoSyntax) return "DoSyntax";
        if (node is TargetSyntax) return "TargetSyntax";
        if (node is DefaultLabelSyntax) return "DefaultLabelSyntax";
        if (node is EmptySyntax) return "EmptySyntax";
        if (node is GotoSyntax) return "GotoSyntax";
        if (node is LabeledSyntax) return "LabeledSyntax";
        if (node is TrySyntax) return "TrySyntax";
        if (node is CatchSyntax) return "CatchSyntax";
        if (node is ThrowSyntax) return "ThrowSyntax";
        if (node is LockSyntax) return "LockSyntax";
        if (node is UsingStmtSyntax) return "UsingStmtSyntax";
        if (node is FixedSyntax) return "FixedSyntax";
        if (node is UnsafeSyntax) return "UnsafeSyntax";
        if (node is CheckedBlockSyntax) return "CheckedBlockSyntax";
        if (node is YieldSyntax) return "YieldSyntax";
        if (node is LocalFunctionSyntax) return "LocalFunctionSyntax";
        if (node is MissingSyntax) return "MissingSyntax";
        if (node is FloatLiteralSyntax) return "FloatLiteralSyntax";
        if (node is DefaultSyntax) return "DefaultSyntax";
        if (node is AnonymousObjectSyntax) return "AnonymousObjectSyntax";
        if (node is StackallocSyntax) return "StackallocSyntax";
        if (node is NewArraySyntax) return "NewArraySyntax";
        if (node is ArrayInitSyntax) return "ArrayInitSyntax";
        if (node is IndexInitSyntax) return "IndexInitSyntax";
        if (node is CollectionInitSyntax) return "CollectionInitSyntax";
        if (node is CollectionExprSyntax) return "CollectionExprSyntax";
        if (node is SpreadSyntax) return "SpreadSyntax";
        if (node is RangeSyntax) return "RangeSyntax";
        if (node is PrefixSyntax) return "PrefixSyntax";
        if (node is AsSyntax) return "AsSyntax";
        if (node is CastSyntax) return "CastSyntax";
        if (node is LambdaSyntax) return "LambdaSyntax";
        if (node is ThisSyntax) return "ThisSyntax";
        if (node is BaseSyntax) return "BaseSyntax";
        if (node is SwitchExprSyntax) return "SwitchExprSyntax";
        if (node is SwitchArmSyntax) return "SwitchArmSyntax";
        if (node is TupleSyntax) return "TupleSyntax";
        if (node is TypeofSyntax) return "TypeofSyntax";
        if (node is SizeofSyntax) return "SizeofSyntax";
        if (node is AnonymousMethodSyntax) return "AnonymousMethodSyntax";
        if (node is ThrowExprSyntax) return "ThrowExprSyntax";
        if (node is RefExprSyntax) return "RefExprSyntax";
        if (node is QuerySyntax) return "QuerySyntax";
        if (node is QueryClauseSyntax) return "QueryClauseSyntax";
        if (node is AwaitSyntax) return "AwaitSyntax";
        if (node is CheckedSyntax) return "CheckedSyntax";
        if (node is VarPatternSyntax) return "VarPatternSyntax";
        if (node is DiscardPatternSyntax) return "DiscardPatternSyntax";
        if (node is ElementsPatternSyntax) return "ElementsPatternSyntax";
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
