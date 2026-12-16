using System.Collections.Generic;
using TinySystem.Text;
using static Tcs.BoundTypes;

namespace Tcs;

// The arms of a conditional expression of null and a value type, before they were converted: the expression has no natural type,
// so a conversion of it to a `T?` converts the arms again (Conversions.Coerce). Syntax is the conditional, written in File
public sealed class ConditionalArms
{
    public ConditionalSyntax Syntax;
    public SyntaxFile File;
    public BoundExpr Cond;
    public Operand B;
    public Operand C;

    public ConditionalArms(ConditionalSyntax syntax, SyntaxFile file, BoundExpr cond, Operand b, Operand c)
    {
        Syntax = syntax;
        File = file;
        Cond = cond;
        B = b;
        C = c;
    }
}

// Expressions. An expression is bound in one of two directions: Synthesize gives the type the expression has on its own, and Check binds it for a place of a type
// (the expression is converted to it, and what has no type of its own, a lambda, null, `default`, `new()`, takes it).
// Every kind of expression is bound by the part that knows it (names and members, calls, operators, creation, patterns); the ones written here are the rest.
public sealed class ExprBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;
    private readonly TypeNames _names;

    public ExprBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _names = b.TypeNames;
    }

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    // ---- The two directions ----
    // These are the only ways into binding an expression. Synthesize gives the type the expression has on its own. Check binds it for a place of a type, and converts it
    // to that type: Check(e, T) is Synthesize(e, T) and then the implicit conversion to T (Conversions). A part that converts the value another way (a cast, an operator,
    // the constant of a pattern) synthesizes it toward the type it converts to.

    /// <summary>式 e を bind し、式が自分で持つ型を得る。e が終える `?.` の鎖は閉じる。</summary>
    public Operand Synthesize(ExprSyntax e) => Bind(e, null);

    /// <summary>
    /// 式 e を、型 target の場所へ行く値として bind する。自分の型を持たない形 (lambda、`default`、`new()`、collection expression) は target を受け取り、
    /// ?:、switch 式、tuple は部分にそれを渡す。値は target へ変換しない (変換は呼んだ側がする)。
    /// </summary>
    public Operand Synthesize(ExprSyntax e, TypeSym target) => Bind(e, target);

    /// <summary>
    /// 式 e を bind し、式が自分で持つ型を得る。continued: e は member の参照、index、呼び出しの receiver で、それが e の `?.` の鎖を続ける (鎖を閉じない)。
    /// </summary>
    public Operand Synthesize(ExprSyntax e, bool continued) => continued ? BindAt(e, null, BoundPos.None) : Bind(e, null);

    /// <summary>式 e を、型 target の場所の値として bind し、target へ暗黙に変換する。</summary>
    public Operand Check(ExprSyntax e, TypeSym target) => _b.Conv.Coerce(Bind(e, target), target, e);

    // Binds an expression. expected is the type of the place the value goes to (null: none): a form without a type of its own takes it, and ?:, a switch expression
    // and a tuple give it to their parts. The result is not converted to it. A `?.` chain ends here
    private Operand Bind(ExprSyntax e, TypeSym? expected)
    {
        var op = BindTop(e, expected);
        if (op.E is BoundChain chain) return Close(chain, op.Type);
        return op;
    }

    // Binds an expression that is not the receiver of another: it is the outermost expression of the `?.` chain it has, which the caller closes.
    // `e with { ... }` starts a chain as a call does
    private Operand BindTop(ExprSyntax e, TypeSym? expected)
    {
        if (!(e is MemberAccessSyntax || e is CallSyntax || e is IndexSyntax || e is WithSyntax)) return BindAt(e, expected, BoundPos.None);
        var origin = _b.Pos(e);
        var outer = _b.ChainPos;
        _b.ChainPos = origin;
        var op = BindAt(e, expected, origin);
        _b.ChainPos = outer;
        return op;
    }

    private Operand BindAt(ExprSyntax e, TypeSym? expected, int origin)
    {
        var outer = _b.At;
        int start = _b.NodeStart;
        _b.At = e;
        _b.NodeStart = _b.Failed;
        _b.ExprDepth++;
        var op = BindKind(e, expected, origin);
        _b.ExprDepth--;
        _b.NodeStart = start;
        _b.At = outer;
        return op;
    }

    // What the subset leaves out of an expression is looked for once it is bound: by the part that binds it when that needs what binding found, and else here
    private Operand Bound(ExprSyntax e, Operand op)
    {
        if (_b.Refusable) _b.RefuseDouble(e, op.Type, e is NameSyntax && op.E is LocalPlace l ? l.Local : null, null);
        return op;
    }

    // at is the position of e when the caller has it already (the outermost expression of a chain).
    // The forms are tested one after another, the most frequent in tcs itself first (as SyntaxNodes does)
    private Operand BindKind(ExprSyntax e, TypeSym? expected, int at)
    {
        if (e is NameSyntax name) return Bound(e, _b.Access.Name(name, _b.Pos(e)));
        if (e is MemberAccessSyntax member) return Bound(e, _b.Access.Member(member, at != BoundPos.None ? at : _b.Pos(e)));
        if (e is CallSyntax call) return _b.Calls.Call(call, at != BoundPos.None ? at : _b.Pos(e));
        if (e is BinarySyntax binary) return _b.Ops.Binary(binary, expected);
        if (e is StringLiteralSyntax text) return Literal(e, ConstValue.OfString(text.Value), TypeSym.StringType);
        if (e is IntLiteralSyntax integer) return IntLit(integer);
        if (e is AssignSyntax assign) return _b.Ops.Assign(assign);
        if (e is UnarySyntax unary) return _b.Ops.Unary(unary);
        if (e is ThisSyntax self) return Bound(e, This(self));
        if (e is BoolLiteralSyntax boolean) return Literal(e, ConstValue.OfBool(boolean.Value), TypeSym.BoolType);
        if (e is NullLiteralSyntax) return Literal(e, new ConstValue(ConstKind.Null), TypeSym.NullType);
        if (e is IndexSyntax index) return Bound(e, _b.Access.Index(index, at != BoundPos.None ? at : _b.Pos(e)));
        if (e is ParenSyntax paren) return Bound(e, Paren(paren, expected));
        if (e is NewSyntax creation) return _b.News.New(creation, expected);
        if (e is PostfixSyntax postfix) return _b.Ops.Step(postfix, postfix.Op, postfix.Operand, true);
        if (e is ConditionalSyntax conditional) return Bound(e, BindConditional(conditional, expected));
        if (e is IsSyntax isTest) return _b.Pats.Is(isTest);
        if (e is CastSyntax cast) return Cast(cast);
        if (e is LambdaSyntax lambda)
        {
            // A lambda is looked at where it gets its function type (BindLambda)
            if (expected != null && expected.Kind == TypeKind.Delegate) return BindLambda(lambda, expected);
            return new Operand(new BoundUnboundLambda(lambda, TypeSym.LambdaType, BoundPos.None), TypeSym.LambdaType, null);
        }
        if (e is InterpolatedSyntax interpolated) return Bound(e, Interpolation(interpolated));
        if (e is CharLiteralSyntax character) return Literal(e, ConstValue.OfInt(character.Value), TypeSym.CharType);
        if (e is DefaultSyntax value) return Bound(e, Default(value, expected));
        if (e is PrefixSyntax prefix) return _b.Ops.Step(prefix, prefix.Op, prefix.Operand, false);
        if (e is FloatLiteralSyntax number) return Literal(e, Constants.FloatLiteral(_b, number), TypeSym.FloatType);
        if (e is NewArraySyntax array) return _b.News.NewArray(array, expected);
        if (e is TupleSyntax tuple) return Bound(e, Tuple(tuple, expected));
        if (e is SwitchExprSyntax choice) return _b.Pats.SwitchValue(choice, expected);
        if (e is WithSyntax copy) return _b.Calls.With(copy, at != BoundPos.None ? at : _b.Pos(e));
        if (e is AsSyntax asTest) return As(asTest);
        if (e is CheckedSyntax context) return Bound(e, Checked(context, expected));
        if (e is CollectionExprSyntax collection) return Bound(e, _b.News.CollectionExpression(collection, expected));
        if (e is ArrayInitSyntax elements)
        {
            Error("CS0622", "Can only use array initializer expressions to assign to array types", elements);
            return Bound(e, _b.Bad(TypeSym.ErrorType, _b.Pos(e)));
        }
        if (e is TypeofSyntax || e is SizeofSyntax || e is AwaitSyntax || e is ThrowExprSyntax || e is RangeSyntax || e is BaseSyntax || e is RefExprSyntax
            || e is SpreadSyntax || e is AnonymousObjectSyntax || e is StackallocSyntax || e is AnonymousMethodSyntax || e is QuerySyntax) return RefusedExpression(e);
        // What the parser could not read, or read and refused: it reported it
        if (e is MissingSyntax missing)
        {
            // The parser reported the error of what it kept nothing of
            _b.Errors++;
            return Bound(e, _b.Bad(TypeSym.ErrorType, _b.Pos(missing)));
        }
        Error("CS1525", "Invalid expression term", e);
        return Bound(e, _b.Bad(TypeSym.ErrorType, _b.Pos(e)));
    }

    // ---- The expressions the table has no row for ----

    // An expression the table has no row for is refused where it is written, and is an error that nothing reports more of. What is inside it binds for what
    // it reports, as C# binds it, except what has a meaning only in the refused form: the type typeof and sizeof name (void, an unbound generic),
    // the range variables of a query and what refers to them
    private Operand RefusedExpression(ExprSyntax e)
    {
        switch (e)
        {
            case TypeofSyntax:
                // Runtime: no reflection, no Type objects
                return RefusedForm(e, "TypeOfExpression", Reason.Runtime, null);
            case SizeofSyntax:
                // Runtime: no pointers, no layout in bytes
                return RefusedForm(e, "expression: SizeOfExpression", Reason.Runtime, null);
            case AwaitSyntax waited:
                // Runtime: one thread and no tasks
                return RefusedForm(e, "AwaitExpression", Reason.Runtime, waited.Operand);
            case ThrowExprSyntax thrown:
                // Runtime: no exceptions (where .NET throws, the program faults)
                return RefusedForm(e, "expression: ThrowExpression", Reason.Runtime, thrown.Value);
            case RangeSyntax range:
                {
                    // Semantic: no Range
                    var op = RefusedForm(e, "RangeExpression", Reason.Semantic, range.Left);
                    if (range.Right != null) Synthesize(range.Right);
                    return op;
                }
            case BaseSyntax:
                // Semantic: user types have no base types
                return RefusedForm(e, "BaseMemberAccess", Reason.Semantic, null);
            case RefExprSyntax reference:
                // A ref expression comes with a ref type (a ref local, a ref return), which the type table refuses, or a ref assignment, which Assign refuses
                _b.Fail("ref expression");
                Synthesize(reference.Value);
                return new Operand(new BoundBad(TypeSym.ErrorType, _b.Pos(e)), TypeSym.ErrorType, null);
            case SpreadSyntax spread:
                // Semantic: no spread element
                return RefusedForm(e, "SpreadElement", Reason.Semantic, spread.Value);
            case AnonymousObjectSyntax anonymous:
                {
                    // Semantic: no anonymous types
                    var op = RefusedForm(e, "AnonymousObjectCreationExpression", Reason.Semantic, null);
                    if (anonymous.Members != null)
                    {
                        foreach (var m in anonymous.Members) Synthesize(m is MemberInitSyntax named ? named.Value : (ExprSyntax)m);
                    }
                    return op;
                }
            case StackallocSyntax alloc:
                {
                    // Runtime: no stack memory and no spans
                    var op = RefusedForm(e, "expression: StackAllocArrayCreationExpression", Reason.Runtime, alloc.Length);
                    if (alloc.Elem != null) _b.TypeNames.ResolveType(alloc.Elem, _b.Scope!);
                    if (alloc.Init != null && alloc.Init.Elems != null)
                    {
                        foreach (var x in alloc.Init.Elems) Synthesize(x);
                    }
                    return op;
                }
            case AnonymousMethodSyntax method:
                {
                    // Semantic: no anonymous methods (lambdas are)
                    var op = RefusedForm(e, "expression: AnonymousMethodExpression", Reason.Semantic, null);
                    _b.Stmts.RefusedFunction(null, method.Params != null ? method.Params.Params : null, null, method.Block, null);
                    return op;
                }
        }
        // Semantic: LINQ is eager method chains only
        return RefusedForm(e, "QueryExpression", Reason.Semantic, null);
    }

    // Refuses e with the row what and binds inner (null: none) for what it reports: e is an error
    private Operand RefusedForm(ExprSyntax e, string what, Reason reason, ExprSyntax? inner)
    {
        if (inner != null) Synthesize(inner);
        return _b.RefusedValue(e, what, reason);
    }

    // A literal: its value is its constant
    private Operand Literal(ExprSyntax e, ConstValue c, TypeSym type) => Bound(e, new Operand(new BoundConst(c, type, _b.Pos(e)), type, c));

    private Operand This(ThisSyntax e)
    {
        var origin = _b.Pos(e);
        if (_b.Static || _b.Type == null)
        {
            Error("CS0026", "Keyword 'this' is not valid in a static property, static method, or static field initializer", e);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        if (_b.InstanceFieldInit) Error("CS0027", "Keyword 'this' is not available in the current context", e);
        _b.Lookup.CheckThisInLambda(e);
        var type = _b.Type.SelfType();
        if (!IsObject(type) && !IsStruct(type)) return _b.Refused1("this of type " + type.Name, type, origin);
        return new Operand(_b.Lvalues.This(type, origin), type, null);
    }

    private Operand Paren(ParenSyntax e, TypeSym? expected)
    {
        var inner = Bind(e.Inner, expected);
        // The parentheses keep a name from being read as what it names
        if (inner.E is BoundNonValue) inner = new Operand(new BoundInert(inner.Type, inner.E.Pos), inner.Type, inner.Const);
        return inner;
    }

    // Constant expressions inside unchecked(...) do not treat overflow as an error (checked(...) restores it).
    // checked sets the context of the + - * and the negations of ints written inside it
    private Operand Checked(CheckedSyntax e, TypeSym? expected)
    {
        bool saveUnchecked = _b.Unchecked;
        bool saveChecked = _b.CheckedOps;
        _b.Unchecked = !e.Checked;
        _b.CheckedOps = e.Checked;
        var inner = Bind(e.Inner, expected);
        _b.Unchecked = saveUnchecked;
        _b.CheckedOps = saveChecked;
        return inner;
    }

    // The name a refusal gives the form of an expression, or of an item of an object initializer (`x with { }` counts as a call)
    public static string FormName(Syntax e)
    {
        if (e is NameSyntax) return "Name";
        if (e is MemberAccessSyntax) return "Member";
        if (e is CallSyntax) return "Call";
        if (e is WithSyntax) return "Call";
        if (e is BinarySyntax) return "Binary";
        if (e is StringLiteralSyntax) return "StringLit";
        if (e is IntLiteralSyntax) return "IntLit";
        if (e is AssignSyntax) return "Assign";
        if (e is UnarySyntax) return "Unary";
        if (e is ThisSyntax) return "This";
        if (e is BoolLiteralSyntax) return "BoolLit";
        if (e is NullLiteralSyntax) return "NullLit";
        if (e is IndexSyntax) return "Index";
        if (e is ParenSyntax) return "Paren";
        if (e is NewSyntax) return "New";
        if (e is PostfixSyntax) return "PostIncDec";
        if (e is PrefixSyntax) return "PreIncDec";
        if (e is ConditionalSyntax) return "Conditional";
        if (e is IsSyntax) return "Is";
        if (e is AsSyntax) return "As";
        if (e is CastSyntax) return "Cast";
        if (e is LambdaSyntax) return "Lambda";
        if (e is InterpolatedSyntax) return "InterpString";
        if (e is CharLiteralSyntax) return "CharLit";
        if (e is FloatLiteralSyntax) return "FloatLit";
        if (e is DefaultSyntax) return "DefaultLit";
        if (e is NewArraySyntax) return "NewArray";
        if (e is ArrayInitSyntax) return "ArrayInit";
        if (e is ObjectInitSyntax) return "ObjectInit";
        if (e is CollectionInitSyntax) return "CollectionInit";
        if (e is CollectionExprSyntax) return "CollectionExpr";
        if (e is MemberInitSyntax) return "MemberInit";
        if (e is IndexInitSyntax) return "IndexInit";
        if (e is TupleSyntax) return "Tuple";
        if (e is SwitchExprSyntax) return "SwitchExpr";
        if (e is CheckedSyntax) return "Checked";
        if (e is TypeofSyntax) return "Typeof";
        if (e is AwaitSyntax) return "Await";
        if (e is MissingSyntax) return "Missing";
        return SyntaxNodes.Name(e);
    }

    // ---- `?.` chains ----

    // The type of an expression inside a `?.` chain as the chain gives it: a value type becomes `T?`
    public static TypeSym Lift(TypeTable types, TypeSym t)
    {
        if (t.IsValueType && t.Kind != TypeKind.Nullable && t.Kind != TypeKind.Void) return types.NullableOf(t);
        return t;
    }

    // A chain in the position of a value: each `?.` from the last one out is its receiver held once, and when that is not null what follows, and else null.
    // whole is the type the binder gave the chain
    private Operand Close(BoundChain chain, TypeSym whole)
    {
        var origin = chain.At;
        BoundExpr value = chain.Inner;
        bool ok = true;
        for (int i = chain.Holes.Count - 1; i >= 0 && ok; i--)
        {
            // A value of a value type is the `T?` that has it
            if (value.Type.IsValueType && !IsNullable(value.Type))
            {
                if (!IsPlain(_c.Interner.NullableOf(value.Type)))
                {
                    _b.Refuse("conditional access of " + value.Type.Name);
                    ok = false;
                    break;
                }
                value = Conversions.ToNullable(value, _c.Interner.NullableOf(value.Type), origin);
            }
            if (!IsReference(value.Type) && !IsNullable(value.Type))
            {
                _b.Refuse("conditional access of " + value.Type.Name);
                ok = false;
                break;
            }
            value = new BoundConditionalAccess(chain.Recvs[i], chain.Holes[i], value, value.Type, origin);
        }
        if (ok && value.Type.Canon != whole.Canon)
        {
            _b.Refuse("conditional access of " + value.Type.Name + " for " + whole.Name);
            ok = false;
        }
        return new Operand(ok ? value : new BoundBad(whole, origin), whole, null);
    }

    // A chain as a statement (`a?.M();`): the call runs when a is not null, and what it gives is dropped (each `?.` is a BoundConditionalAccess of the type void)
    private void CloseStatement(BoundChain chain, int origin, List<BoundStat> acc)
    {
        var built = chain.Inner;
        if (!(built is BoundCall || built is BoundBuiltinCall || built is BoundInvoke || built is BoundOutCall))
        {
            _b.Refuse("conditional access as a statement");
            return;
        }
        for (int i = chain.Holes.Count - 1; i >= 0; i--) built = new BoundConditionalAccess(chain.Recvs[i], chain.Holes[i], built, TypeSym.VoidType, chain.At);
        acc.Add(new BoundExprStat(built, origin));
    }

    // ---- Expression statements ----

    // An expression as a statement: only assignments, calls, ++ / --, and new are allowed. origin is the position of the statement
    public void ExprStatement(ExprSyntax e, int origin, List<BoundStat> acc)
    {
        CheckStatementExpression(e);
        var op = BindTop(e, null);
        // `a?.M();`: the call runs when a is not null, and what it gives is dropped
        if ((e is CallSyntax || e is WithSyntax) && op.E is BoundChain chain)
        {
            CloseStatement(chain, origin, acc);
            return;
        }
        if (op.E is BoundChain open) op = Close(open, op.Type);
        BoundExpr built;
        if (e is AssignSyntax)
        {
            built = _b.Val(op, e);
            // The value of `x ??= y` on a `T?` is the T it has afterwards: a statement drops it
            if (built is BoundConversion taken && taken.Kind == BoundConversionKind.FromNullable && taken.E is BoundCompoundAssign) built = taken.E;
        }
        else if (IsStatementExpression(e)) built = _b.Val(op, e);
        else if (e is MissingSyntax) return;
        else
        {
            _b.Refuse("expression statement " + FormName(e), e);
            return;
        }
        acc.Add(new BoundExprStat(built, origin));
    }

    /// <summary>文として書いた式 e が、文にできる式 (代入、呼び出し、++ / --、new) でなければ診断を出す。</summary>
    public void CheckStatementExpression(ExprSyntax e)
    {
        // Expressions outside the subset (throw expressions, await, etc.) are reported by syntax already
        if (!IsStatementExpression(e) && !(e is MissingSyntax)) Error("CS0201", "Only assignment, call, increment, decrement, and new object expressions can be used as a statement", e);
    }

    // ---- Literals ----

    // Whether the integer literal bound last is 2147483648: under a unary minus it is int.MinValue
    public bool ExactMin;
    // The literal being bound is the operand of a cast to int or to an enum, which reads a uint constant as its bits
    private bool UIntBits;

    private Operand IntLit(IntLiteralSyntax e)
    {
        TypeSym type;
        bool exactMin;
        var c = Constants.IntLiteral(_b, e, out type, out exactMin);
        ExactMin = exactMin;
        var origin = _b.Pos(e);
        if (_b.Refusable)
        {
            // A uint constant of 2^31 or more does not fit in i32. The operand of a cast to int or to an enum is read as two's-complement bits (UIntBits),
            // and so are the values of the members of an enum
            if (Subset.IsUInt(type) && c.I < 0 && !exactMin && !UIntBits && !(_b.Type != null && _b.Type.IsEnum)) _b.RefuseRow(Refusal.Syntax("UIntRange", Reason.Runtime), e);
            _b.RefuseDouble(e, type, null, null);
        }
        if (!IsInteger(type)) return new Operand(_b.Refused1("literal", type, origin).E, type, c);
        return new Operand(new BoundConst(c, type, origin), type, c);
    }

    private Operand Default(DefaultSyntax e, TypeSym? expected)
    {
        TypeSym t;
        if (e.Type != null) t = _names.ResolveType(e.Type, _b.Scope!);
        else if (expected != null) t = expected;
        else
        {
            Error("CS8716", "There is no target type for the default literal", e);
            t = TypeSym.ErrorType;
        }
        var origin = _b.Pos(e);
        var value = DefaultFor(t, origin);
        if (value == null)
        {
            _b.Refuse("default of " + t.Name, t);
            value = new BoundBad(t, origin);
        }
        return new Operand(value, t, Constants.DefaultConst(t));
    }

    // (a, b): a tuple of the element types. If there is a target tuple type, convert the elements to its types
    private Operand Tuple(TupleSyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        var elements = new List<Operand>();
        var type = TupleElements(e, expected, elements, null);
        var items = new List<BoundExpr>();
        for (int i = 0; i < elements.Count; i++) items.Add(_b.Val(elements[i], e.Elems[i]));
        if (!IsStruct(type)) return new Operand(_b.Refused1("tuple of type " + type.Name, type, origin).E, type, null);
        // A tuple is a value of the library's ValueTuple struct: without the library among the sources it has no declaration to be a value of
        if (_c.Interner.TupleDecl(items.Count) == null) return new Operand(_b.Refused1("tuple without System.ValueTuple", type, origin).E, type, null);
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Type.Canon != type.Args![i].Canon) return new Operand(_b.Refused1("tuple element of " + items[i].Type.Name + " for " + type.Args[i].Name, type, origin).E, type, null);
        }
        return new Operand(new BoundTuple(items, type, origin), type, null);
    }

    /// <summary>tuple の式 e の要素を bind して elements に入れ、tuple の型を返す。temps には、要素ごとに、それが作った temporary の範囲 (最初と終わり) を入れる。</summary>
    public TypeSym TupleElements(TupleSyntax e, TypeSym? expected, List<Operand> elements, List<int>? temps)
    {
        var types = new List<TypeSym>();
        var names = new List<string>();
        int count = e.Elems.Count;
        _b.Out.UseTuple(_b.File!, count);
        // The library has System.ValueTuple of up to 7 elements
        if (count > 7 && _b.Refusable) _b.RefuseRow(Refusal.Syntax("TupleArity", Reason.Semantic), e);
        bool target = expected != null && expected.Kind == TypeKind.Tuple && expected.Args!.Count == count;
        for (int i = 0; i < count; i++)
        {
            int first = _b.Temps.Count;
            var item = target ? Check(e.Elems[i], expected!.Args![i]) : Synthesize(e.Elems[i]);
            if (temps != null)
            {
                temps.Add(first);
                temps.Add(_b.Temps.Count);
            }
            elements.Add(item);
            var et = item.Type;
            if (et.Kind == TypeKind.Null || et.Kind == TypeKind.Lambda || et.Kind == TypeKind.MethodGroup)
            {
                Error("CS8135", "Tuple with " + count + " elements cannot be converted to type 'object'", e.Elems[i]);
                et = TypeSym.ErrorType;
            }
            types.Add(et);
            string name = e.Names[i];
            if (name == "" && !target)
            {
                // Inferred element names (a / b in var t = (a, b))
                var el = e.Elems[i];
                if (el is NameSyntax n) name = n.Name;
                else if (el is MemberAccessSyntax m) name = m.Name;
                // ItemN and Rest are not inferred as element names (C# rule)
                if (Lookup.IsReservedTupleName(name)) name = "";
            }
            names.Add(name);
        }
        return target ? expected! : _c.Interner.Tuple(types, names);
    }

    // ---- Interpolation ----

    // `$"a{x}b"`: its parts in order, each literal text a string constant and each hole a BoundInterpHole (desugar makes the text of each and concatenates them).
    // As in C# 10, the interpolated string is a constant when every hole is a non-null string constant with no alignment or format
    private Operand Interpolation(InterpolatedSyntax e)
    {
        var origin = _b.Pos(e);
        // The value while every part so far is a constant: the concatenation of the parts
        ConstValue? folded = ConstValue.OfString("");
        var parts = new List<BoundExpr>();
        if (e.Parts != null)
        {
            foreach (var written in e.Parts)
            {
                if (written is InterpTextSyntax literal)
                {
                    var text = ConstValue.OfString(literal.Value);
                    folded = Constants.Fold("+", folded, TypeSym.StringType, text, TypeSym.StringType, TypeSym.StringType, _b, e);
                    parts.Add(new BoundConst(text, TypeSym.StringType, origin));
                    continue;
                }
                var part = (InterpHoleSyntax)written;
                var hole = Synthesize(part.Expr);
                CheckStringifiable(hole.Type, part.Expr);
                // Alignment must be a literal (or a negative literal) (expressions cannot be embedded in the format string)
                if (part.Align != null && !(part.Align is IntLiteralSyntax || part.Align is UnarySyntax negated && negated.Op == "-" && negated.Operand is IntLiteralSyntax))
                    _b.RefuseRow(Refusal.Syntax("NonConstantAlignment", Reason.Semantic), part);
                // Format precision must be digits only
                if (Constants.IsMalformedFormatSpecifier(part.Format)) _b.RefuseRow(Refusal.Syntax("MalformedFormatSpecifier", Reason.Semantic), part);
                // Formats that cannot be mapped (custom formats such as "0.00", C, P, etc.) are rejected rather than silently producing a different string
                else if (part.Format != "" && !IsSupportedHoleFormat(hole.Type, part.Format))
                    _b.RefuseRow(Refusal.Syntax("UnsupportedFormatSpecifier(" + part.Format + ")", Reason.Runtime), part);
                ConstValue? width = null;
                if (part.Align != null)
                {
                    var aligned = Check(part.Align, TypeSym.IntType);
                    width = aligned.Const;
                    if (width == null) Error("CS0150", "A constant value is expected", part.Align);
                }
                if (part.Align == null && part.Format == "" && hole.Type.Kind == TypeKind.String) folded = Constants.Fold("+", folded, TypeSym.StringType, hole.Const, hole.Type, TypeSym.StringType, _b, e);
                else folded = null;
                var ht = TypeFacts.UnwrapNullable(hole.Type);
                // A bool, a string, a char, a Rune and a type that declares ToString() have one text: a format changes nothing
                bool formatted = part.Format != "" && !(ht.Kind == TypeKind.Rune || ht.Kind == TypeKind.Bool || ht.Kind == TypeKind.String || ht.Kind == TypeKind.Char || TypeFacts.HasToStringOverride(ht));
                var value = formatted ? _b.Conv.Formattable(hole, part.Expr, part.Format, origin, "interpolation format") : _b.Conv.Textual(hole, part.Expr, origin, "interpolation of ");
                int w = 0;
                if (part.Align != null)
                {
                    if (width == null || width.Kind != ConstKind.Int) _b.Refuse("interpolation alignment");
                    else w = width.I;
                }
                parts.Add(new BoundInterpHole(value != null ? value : new BoundBad(TypeSym.StringType, origin), formatted ? part.Format : "", part.Align != null, w, TypeSym.StringType, origin));
            }
        }
        BoundExpr result = parts.Count > 0 ? new BoundInterpolation(parts, TypeSym.StringType, origin) : new BoundConst(ConstValue.OfString(""), TypeSym.StringType, origin);
        return new Operand(result, TypeSym.StringType, folded);
    }

    // Whether an interpolation hole's format can be mapped to the same string as .NET. bool / string / char / Rune and types with ToString do not use the format (.NET also ignores it unless the type is IFormattable)
    private static bool IsSupportedHoleFormat(TypeSym type, string format)
    {
        var t = TypeFacts.UnwrapNullable(type);
        if (t.Kind == TypeKind.Bool || t.Kind == TypeKind.String || t.Kind == TypeKind.Char || TypeFacts.IsRune(t)) return true;
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface || t.Kind == TypeKind.Utf8Bytes) return true;
        if (t.Kind == TypeKind.Enum) return format == "G" || format == "g" || format == "F" || format == "f" || format == "D" || format == "d";
        if (TypeFacts.IsFloating(t)) return Constants.IsSupportedNumberFormat(format, true);
        if (TypeFacts.IsIntegral(t)) return Constants.IsSupportedNumberFormat(format, false);
        return false;
    }

    // A value written as text has a text: void, a method group and a type without ToString() have none
    public void CheckStringifiable(TypeSym t, ExprSyntax e)
    {
        if (t.Kind == TypeKind.Void) Error("CS0029", "Cannot implicitly convert type 'void' to 'object'", e);
        if (t.Kind == TypeKind.Lambda || t.Kind == TypeKind.MethodGroup) Error("CS0428", "Cannot convert method group to non-delegate type 'object'", e);
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface)
        {
            if (!HasToString(t)) _b.RefuseRow(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), e);
        }
        if (t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.Array || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue || t.Kind == TypeKind.Delegate || t.Kind == TypeKind.Tuple)
            _b.RefuseRow(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), e);
    }

    private static bool HasToString(TypeSym t)
    {
        if (t.Decl == null) return false;
        var list = t.Decl.Lookup("ToString");
        if (list == null) return false;
        foreach (var m in list)
        {
            if (m.Kind == SymKind.Method && m.ParamCount == 0 && m.IsDeclared && (m.Modifiers & Mods.Override) != 0) return true;
        }
        return false;
    }

    // ---- Conditional ----

    private readonly List<ConditionalArms> _targetTyped = new List<ConditionalArms>();

    /// <summary>body を bind し始める所で、前の body の覚えを捨てる。</summary>
    public void Reset()
    {
        _targetTyped.Clear();
    }

    /// <summary>bind している file の conditional at が target-typed (null と値型の腕) なら、変換する前の腕。</summary>
    public ConditionalArms? TargetTypedArms(ConditionalSyntax at)
    {
        for (int i = _targetTyped.Count - 1; i >= 0; i--)
        {
            // A conditional is told from the others by its file and its first token
            if (_targetTyped[i].Syntax.First == at.First && _targetTyped[i].File == _b.File) return _targetTyped[i];
        }
        return null;
    }

    // Whether e is the default literal without a type; parentheses around it leave it the same literal, as in C#
    public static bool IsDefaultLiteral(ExprSyntax e)
    {
        while (e is ParenSyntax p) e = p.Inner;
        return e is DefaultSyntax d && d.Type == null;
    }

    // The type to bind a conditional arm that has no type of its own to, where other is the type of the other arm.
    // The default literal converts to any type, so the type of the other arm is the natural type of the conditional and the literal takes it, as in C#; the target type applies only to the result.
    // The other target-typed arms, and the default literal beside an arm that has no type either, take the target type.
    private static TypeSym? UntypedArmType(ExprSyntax arm, TypeSym other, TypeSym? expected)
    {
        bool otherHasType = other.Kind != TypeKind.Null && other.Kind != TypeKind.Lambda && other.Kind != TypeKind.MethodGroup && !other.IsError;
        if (IsDefaultLiteral(arm) && otherHasType) return other;
        return expected ?? other;
    }

    private Operand BindConditional(ConditionalSyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        var cond = Check(e.Cond, TypeSym.BoolType);
        bool bTarget = Overloads.IsTargetTyped(e.WhenTrue);
        bool cTarget = Overloads.IsTargetTyped(e.WhenFalse);
        Operand b;
        Operand c;
        if (bTarget && !cTarget)
        {
            int first = _b.Temps.Count;
            c = Bind(e.WhenFalse, expected);
            int middle = _b.Temps.Count;
            b = Bind(e.WhenTrue, UntypedArmType(e.WhenTrue, c.Type, expected));
            // The arms are evaluated as they are written
            _b.SwapTemps(first, middle, _b.Temps.Count);
        }
        else if (cTarget && !bTarget)
        {
            b = Bind(e.WhenTrue, expected);
            c = Bind(e.WhenFalse, UntypedArmType(e.WhenFalse, b.Type, expected));
        }
        else
        {
            b = Bind(e.WhenTrue, expected);
            c = Bind(e.WhenFalse, expected);
        }
        var bt = b.Type;
        var ct = c.Type;
        TypeSym? result = null;
        bool targetTyped = false;
        if (bt.Canon == ct.Canon) result = bt;
        else if (bt.Kind == TypeKind.Null && ct.IsNullable) result = ct;
        else if (ct.Kind == TypeKind.Null && bt.IsNullable) result = bt;
        // A pair of null and a value type has no natural type, so use the target type if there is one (target-typed; each arm is converted to the target)
        else if (bt.Kind == TypeKind.Null && ct.IsValueType)
        {
            result = expected != null && expected.IsNullable && _b.Conv.IsImplicitlyConvertible(ct, expected) ? expected : _c.Interner.NullableOf(ct);
            targetTyped = true;
        }
        else if (ct.Kind == TypeKind.Null && bt.IsValueType)
        {
            result = expected != null && expected.IsNullable && _b.Conv.IsImplicitlyConvertible(bt, expected) ? expected : _c.Interner.NullableOf(bt);
            targetTyped = true;
        }
        else if (Overloads.IsTargetTyped(e.WhenTrue) || Overloads.IsTargetTyped(e.WhenFalse) || bt.Kind == TypeKind.Lambda || ct.Kind == TypeKind.Lambda) result = expected;
        else if (_b.Conv.IsImplicitlyConvertible(bt, ct) && !_b.Conv.IsImplicitlyConvertible(ct, bt)) result = ct;
        else if (_b.Conv.IsImplicitlyConvertible(ct, bt) && !_b.Conv.IsImplicitlyConvertible(bt, ct)) result = bt;
        else if (expected != null && _b.Conv.IsImplicitlyConvertible(bt, expected) && _b.Conv.IsImplicitlyConvertible(ct, expected)) result = expected;
        if (result == null)
        {
            if (!bt.IsError && !ct.IsError) Error("CS0173", "Type of conditional expression cannot be determined because there is no implicit conversion between '" + bt.Display() + "' and '" + ct.Display() + "'", e);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        var condE = _b.Val(cond, e.Cond);
        if (targetTyped) _targetTyped.Add(new ConditionalArms(e, _b.File!, condE, b, c));
        var whenTrue = _b.Conv.Coerce(b, result, e.WhenTrue);
        var whenFalse = _b.Conv.Coerce(c, result, e.WhenFalse);
        ConstValue? value = null;
        if (cond.Const != null && whenTrue.Const != null && whenFalse.Const != null && cond.Const.Kind == ConstKind.Bool) value = cond.Const.B ? whenTrue.Const : whenFalse.Const;
        return Conditional(e, condE, whenTrue, whenFalse, result, origin, value);
    }

    /// <summary>`cond ? whenTrue : whenFalse` の node。腕は型 type に変換してある。</summary>
    public Operand Conditional(ConditionalSyntax e, BoundExpr cond, Operand whenTrue, Operand whenFalse, TypeSym type, int origin, ConstValue? value)
    {
        if (!IsPlain(type)) return new Operand(_b.Refused1("conditional of type " + type.Name, type, origin).E, type, value);
        var t = _b.Val(whenTrue, e.WhenTrue);
        var f = _b.Val(whenFalse, e.WhenFalse);
        if (t.Type.Canon != type.Canon || f.Type.Canon != type.Canon) return new Operand(_b.Refused1("conditional arms", type, origin).E, type, value);
        return new Operand(new BoundConditional(cond, t, f, type, origin), type, value);
    }

    // ---- Casts ----

    private Operand Cast(CastSyntax e)
    {
        var origin = _b.Pos(e);
        var to = _names.ResolveType(e.Type, _b.Scope!);
        // A literal that is the operand of a cast to int or to an enum is read as its bits
        var literal = e.Value;
        while (literal is ParenSyntax paren) literal = paren.Inner;
        bool bits = UIntBits;
        UIntBits = (to.Kind == TypeKind.Int || to.Kind == TypeKind.Enum) && literal is IntLiteralSyntax;
        var operand = Bind(e.Value, to);
        UIntBits = bits;
        var result = _b.Conv.Cast(e, operand, e.Value, to, origin);
        if (_b.Refusable)
        {
            _b.Conv.RefuseCast(e, operand.Type, to, _b.Conv.ImplicitKind(operand.Const, operand.Type, to) >= 0 && operand.Type.Canon != to.Canon);
            _b.RefuseDouble(e, to, null, null);
        }
        return result;
    }

    private Operand As(AsSyntax e)
    {
        var origin = _b.Pos(e);
        var operand = Synthesize(e.Value);
        var to = _names.ResolveType(e.Type, _b.Scope!);
        if (!(to.IsError || operand.Type.IsError))
        {
            if (!to.IsNullable || to.Kind == TypeKind.Nullable) Error("CS0077", "The as operator must be used with a reference type or nullable type", e);
            else if (to.Kind != TypeKind.Class && to.Kind != TypeKind.Interface) _b.RefuseRow(Refusal.Syntax("UnverifiableTypeTest(" + to.FullDisplay() + ")", Reason.Runtime), e);
        }
        if (_b.Refusable) _b.Conv.RefuseAs(e, operand.Type, to);
        // `as` to a class is not in the language (support-matrix): only an interface is tried here
        if (!IsObject(to) || to.Kind != TypeKind.Interface) return new Operand(_b.Refused1("as " + to.Name, to, origin).E, to, null);
        return new Operand(Conversions.As(_b.Val(operand, e.Value), to, origin), to, null);
    }

    // ---- lambda ----

    // What BindLambdaInfer gave last: the parameters and the statements of the body, and for an expression body bound to infer its type the constant it is
    private List<LocalSym>? _lambdaParams;
    private List<BoundStat>? _lambdaStats;
    private ConstValue? _trialConst;

    /// <summary>lambda e を、関数の型 del の値として bind する。</summary>
    public Operand BindLambda(LambdaSyntax e, TypeSym del)
    {
        var origin = _b.Pos(e);
        // `out` is written only on the parameters of a method or an operator
        if (e.Params != null && _b.Refusable)
        {
            foreach (var p in e.Params)
            {
                if ((p.Mods & Mods.Out) != 0) _b.RefuseRow(Refusal.Syntax("OutParameter", Reason.Semantic), p);
            }
        }
        BindLambdaInfer(e, del, false, origin);
        var parameters = _lambdaParams;
        var stats = _lambdaStats;
        if (_b.Refusable) _b.RefuseDouble(e, del, null, null);
        // `x => body` and `(x, y) => { ... }`: the parameters and the result are those of the type of function value
        if (!IsFunction(del)) return new Operand(_b.Refused1("lambda of type " + del.Name, del, origin).E, del, null);
        if (parameters == null || parameters.Count != del.Args!.Count) return new Operand(_b.Refused1("lambda parameters", del, origin).E, del, null);
        for (int i = 0; i < parameters.Count; i++)
        {
            if (parameters[i].Type.Canon != del.Args[i].Canon) return new Operand(_b.Refused1("lambda parameters", del, origin).E, del, null);
        }
        if (stats == null) return new Operand(_b.Refused1("lambda body", del, origin).E, del, null);
        return new Operand(new BoundLambda(new LambdaSym(origin), parameters, new BoundBlock(stats), del, origin), del, null);
    }

    // If del's Ret is ErrorType and infer is set, infer and return the return type.
    // VoidType means the body returns no value, so it fits only a delegate that returns nothing; null means no type is known, and the body may fit any delegate.
    private TypeSym? BindLambdaInfer(LambdaSyntax e, TypeSym del, bool infer, int origin)
    {
        _lambdaParams = null;
        _lambdaStats = null;
        _trialConst = null;
        var ps = del.Args!;
        int count = ParamCount(e);
        if (count != ps.Count)
        {
            Error("CS1593", "Delegate '" + del.Display() + "' does not take " + count + " arguments", e);
            return null;
        }
        var saveLambda = _b.Lambda;
        var saveDepth = _b.Depth;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        // The body of a lambda is an operand of the lambda: what has no node in its statements is no node of the lambda either
        var saveExcluded = _b.Excluded;
        var frame = new LambdaFrame();
        frame.Ret = infer ? null : del.Ret;
        frame.Infer = infer;
        frame.Static = e.Static || (saveLambda != null && saveLambda.Static);
        _b.Lambda = frame;
        _b.Depth = 0;
        _b.BreakTarget = AcrossLambda(_b.BreakTarget);
        _b.ContinueTarget = AcrossLambda(_b.ContinueTarget);
        _b.PushScope();
        _b.Locals!.IsLambda = true;
        _b.Locals.IsStatic = e.Static;
        var parameters = new List<LocalSym>();
        for (int i = 0; i < count; i++)
        {
            var p = e.Params![i];
            var pt = ps[i];
            if (p.Type != null)
            {
                var declared = _names.ResolveParamType(p.Type, _b.Scope!);
                if (declared.Canon != pt.Canon && !declared.IsError && !pt.IsError && !infer) Error("CS1678", "Parameter " + (i + 1) + " is declared as type '" + declared.Display() + "' but should be '" + pt.Display() + "'", p);
                pt = declared;
            }
            var l = new LocalSym(p.Name, pt);
            l.IsParam = true;
            _b.Declare(p, l, true);
            parameters.Add(l);
        }
        TypeSym? result = null;
        var stats = new List<BoundStat>();
        ConstValue? trialConst = null;
        if (e.Expr != null)
        {
            // The variables an expression body declares are in a scope nested in that of the parameters, as the locals of a block body are.
            // The locals the expression declares (`out var`, the variable of a pattern) are locals of the body
            _b.PushScope();
            var outerDeclared = _b.Declared;
            _b.Declared = null;
            int at = stats.Count;
            if (infer)
            {
                var value = Synthesize(e.Expr);
                result = value.Type;
                trialConst = value.Const;
            }
            else if (del.Ret!.Kind == TypeKind.Void) ExprStatement(e.Expr, origin, stats);
            else
            {
                var value = Check(e.Expr, del.Ret);
                var given = _b.Val(value, e.Expr);
                if (given.Type.Canon != del.Ret.Canon) _b.Refuse("value of " + given.Type.Name + " for " + del.Ret.Name, e.Expr);
                stats.Add(new BoundReturn(given, origin));
            }
            if (_b.Declared != null)
            {
                for (int i = 0; i < _b.Declared.Count; i++) stats.Insert(at + i, _b.Declared[i]);
            }
            _b.Declared = outerDeclared;
            _b.PopScope();
        }
        else if (e.Block != null)
        {
            int refusals = _b.Refusals;
            var block = _b.Stmts.Block(e.Block);
            stats = block.Stats;
            if (infer)
            {
                bool returnsValue = false;
                foreach (var r in frame.Returns)
                {
                    if (r == null) continue;
                    returnsValue = true;
                    if (r.Kind != TypeKind.Null)
                    {
                        result = r;
                        break;
                    }
                }
                // A body with no return statement and an unreachable end never hands back control, so it fits every return type and stays null
                if (!returnsValue && (frame.Returns.Count > 0 || EndReachable(block, _b.Refusals > refusals))) result = TypeSym.VoidType;
            }
        }
        _b.PopScope();
        _b.Lambda = saveLambda;
        _b.Depth = saveDepth;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        _b.Excluded = saveExcluded;
        _lambdaParams = parameters;
        _lambdaStats = e.Expr != null || e.Block != null ? stats : null;
        _trialConst = trialConst;
        return result;
    }

    // Whether control reaches the end of the block body of a lambda. A body with no bound tree (refused: something in it has no node) counts as one whose end is reached
    private bool EndReachable(BoundBlock block, bool refused) => refused || Reach.EndReachable(block);

    // A jump target seen from a lambda body: control cannot leave the body
    private static JumpTarget AcrossLambda(JumpTarget t) => t == JumpTarget.None ? JumpTarget.None : JumpTarget.OutsideLambda;

    // Return type when the lambda is bound with the delegate's parameter types (VoidType for void, null if unknown or if the body fits every return type),
    // and how many errors of C# its body has when it is bound so
    public TypeSym? LambdaReturnFor(LambdaSyntax lambda, TypeSym del, out int errors)
    {
        errors = 0;
        if (del.Args == null || del.Args.Count != ParamCount(lambda)) return null;
        foreach (var a in del.Args)
        {
            if (a.ContainsTypeParam()) return null;
        }
        var t = InferLambdaReturn(lambda, del.Args, out int found);
        errors = found;
        return t;
    }

    // Whether the lambda can be converted to this delegate: what it returns converts to what the delegate returns, and, when valid is set, its body is valid
    // with the delegate's parameter types (it binds without an error of C#), as C# has it
    public bool LambdaFits(LambdaSyntax lambda, TypeSym del, bool valid)
    {
        if (del.Ret == null || del.Ret.ContainsTypeParam()) return true;
        var x = LambdaReturnFor(lambda, del, out int errors);
        if (valid && errors > 0) return false;
        if (x == null || x.IsError) return true;
        if (del.Ret.Kind == TypeKind.Void)
        {
            // An expression body must be an expression that can be an expression statement (a call etc.). A block must have no value in its returns
            if (lambda.Expr != null) return IsStatementExpression(lambda.Expr);
            return x.Kind == TypeKind.Void;
        }
        if (x.Kind == TypeKind.Void) return false;
        if (x.Kind == TypeKind.Null) return del.Ret.IsNullable;
        return _b.Conv.ImplicitKind(_trialConst, x, del.Ret) >= 0;
    }

    // Whether e is an expression that can be a statement: an assignment, a call, ++ / --, new, await (`x with { }` counts as a call),
    // and a throw, which is one only as the expression body of a member or a lambda (a statement that starts with throw is a ThrowSyntax)
    private static bool IsStatementExpression(ExprSyntax e) => e is AssignSyntax || e is CallSyntax || e is WithSyntax || e is PostfixSyntax || e is PrefixSyntax || e is NewSyntax
        || e is AwaitSyntax || e is ThrowExprSyntax;

    /// <summary>lambda の parameter の数。</summary>
    public static int ParamCount(LambdaSyntax lambda) => lambda.Params != null ? lambda.Params.Count : 0;

    // Trial-bind the lambda body to find its return type, and how many errors of C# the body has. What the trial binds is dropped, with its diagnostics, its temporaries
    // and what was refused in it: the binding that converts the lambda to its delegate type binds every expression of the body
    public TypeSym? InferLambdaReturn(LambdaSyntax lambda, List<TypeSym> ps, out int errors)
    {
        var outer = _b.BeginTrial();
        int temps = _b.Temps.Count;
        int refusals = _b.Refusals;
        int excluded = _b.Excluded;
        var del = _c.Interner.Delegate(ps, TypeSym.ErrorType);
        bool trial = _b.Trial;
        _b.Trial = true;
        _b.Quiet++;
        int before = _b.Errors;
        var t = BindLambdaInfer(lambda, del, true, BoundPos.None);
        errors = _b.Errors - before;
        _b.Quiet--;
        _b.Trial = trial;
        _b.EndTrial(outer, false);
        _b.DropTemps(temps);
        _b.Refusals = refusals;
        _b.Excluded = excluded;
        return t;
    }
}
