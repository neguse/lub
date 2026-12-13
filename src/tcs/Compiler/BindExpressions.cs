using System.Collections.Generic;
using TinySystem.Text;
using static Tcs.BoundTypes;

namespace Tcs;

// The arms of a conditional expression of null and a value type, before they were converted: the expression has no natural type,
// so a conversion of it to a `T?` converts the arms again (Conversions.Coerce)
public sealed class ConditionalArms
{
    public Node Syntax;
    public BoundExpr Cond;
    public Operand B;
    public Operand C;

    public ConditionalArms(Node syntax, BoundExpr cond, Operand b, Operand c)
    {
        Syntax = syntax;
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
    private readonly Declarer _d;

    public ExprBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
        _d = b.D;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    // ---- The two directions ----

    /// <summary>式 e を bind し、式が自分で持つ型を得る。</summary>
    public Operand Synthesize(Node e) => Bind(e, null);

    /// <summary>式 e を、型 target の場所の値として bind する (その型へ暗黙に変換する)。</summary>
    public Operand Check(Node e, TypeSym target)
    {
        return _b.Conv.Coerce(Bind(e, target), target, e);
    }

    public Operand BindCondition(Node e) => Check(e, TypeSym.BoolType);

    // Binds an expression. expected is the type a target-typed expression takes (a lambda, null, `default`, `new()`), or null; the result is not converted to it.
    // A `?.` chain ends here
    public Operand Bind(Node e, TypeSym? expected)
    {
        var op = BindTop(e, expected);
        if (op.E is BoundChain chain) return Close(chain, op.Type);
        return op;
    }

    // Binds an expression that is not the receiver of another: it is the outermost expression of the `?.` chain it has, which the caller closes
    private Operand BindTop(Node e, TypeSym? expected)
    {
        if (e.Kind != NodeKind.Member && e.Kind != NodeKind.Call && e.Kind != NodeKind.Index) return BindAt(e, expected, null);
        var origin = BinderState.Origin(e);
        var outer = _b.ChainOrigin;
        _b.ChainOrigin = origin;
        var op = BindAt(e, expected, origin);
        _b.ChainOrigin = outer;
        return op;
    }

    // Binds an expression that the caller goes on from inside a `?.` chain (the receiver of a member, of an index, of a call)
    public Operand BindOpen(Node e, TypeSym? expected) => BindAt(e, expected, null);

    private Operand BindAt(Node e, TypeSym? expected, IlPos? origin)
    {
        int mark = _b.Checks.Mark();
        var outer = _b.At;
        _b.At = e;
        _b.ExprDepth++;
        var op = BindKind(e, expected, mark, origin);
        _b.ExprDepth--;
        _b.At = outer;
        return op;
    }

    // What the subset leaves out of an expression is looked for once it is bound: by the part that binds it when that needs what binding found, and else here
    private Operand Bound(Node e, int mark, Operand op)
    {
        if (_b.Checks.Checking(e)) _b.Checks.Bound(e, mark, op.Type, e.Kind == NodeKind.Name && op.E is BoundLocal l ? l.Local : null);
        return op;
    }

    // at is the position of e when the caller has it already (the outermost expression of a chain)
    private Operand BindKind(Node e, TypeSym? expected, int mark, IlPos? at)
    {
        switch (e.Kind)
        {
            case NodeKind.Name: return Bound(e, mark, _b.Access.Name(e, BinderState.Origin(e)));
            case NodeKind.Member: return Bound(e, mark, _b.Access.Member(e, at != null ? at : BinderState.Origin(e)));
            case NodeKind.Call: return _b.Calls.Call(e, at != null ? at : BinderState.Origin(e), mark);
            case NodeKind.Index: return Bound(e, mark, _b.Access.Index(e, at != null ? at : BinderState.Origin(e)));
            case NodeKind.IntLit: return IntLit(e, mark);
            case NodeKind.FloatLit:
                {
                    var c = Constants.FloatLiteral(_b, e);
                    return Bound(e, mark, new Operand(new BoundLiteral(c, TypeSym.FloatType, BinderState.Origin(e)), TypeSym.FloatType, c));
                }
            case NodeKind.StringLit:
                {
                    var c = ConstValue.OfString(e.Text);
                    return Bound(e, mark, new Operand(new BoundLiteral(c, TypeSym.StringType, BinderState.Origin(e)), TypeSym.StringType, c));
                }
            case NodeKind.CharLit:
                {
                    var c = ConstValue.OfInt(e.Value);
                    return Bound(e, mark, new Operand(new BoundLiteral(c, TypeSym.CharType, BinderState.Origin(e)), TypeSym.CharType, c));
                }
            case NodeKind.BoolLit:
                {
                    var c = ConstValue.OfBool(e.Value != 0);
                    return Bound(e, mark, new Operand(new BoundLiteral(c, TypeSym.BoolType, BinderState.Origin(e)), TypeSym.BoolType, c));
                }
            case NodeKind.NullLit:
                {
                    var c = new ConstValue(ConstKind.Null);
                    return Bound(e, mark, new Operand(new BoundLiteral(c, TypeSym.NullType, BinderState.Origin(e)), TypeSym.NullType, c));
                }
            case NodeKind.DefaultLit: return Bound(e, mark, Default(e, expected));
            case NodeKind.InterpString: return Bound(e, mark, Interpolation(e));
            case NodeKind.New: return _b.News.New(e, expected, mark);
            case NodeKind.NewArray: return _b.News.NewArray(e, expected, mark);
            case NodeKind.CollectionExpr: return Bound(e, mark, _b.News.CollectionExpression(e, expected));
            case NodeKind.Unary: return _b.Ops.Unary(e, mark);
            case NodeKind.PreIncDec:
            case NodeKind.PostIncDec:
                return _b.Ops.Step(e, mark);
            case NodeKind.Binary: return _b.Ops.Binary(e, expected, mark);
            case NodeKind.Assign: return _b.Ops.Assign(e, mark);
            case NodeKind.Conditional: return Bound(e, mark, BindConditional(e, expected));
            case NodeKind.Is: return _b.Pats.Is(e, mark);
            case NodeKind.As: return As(e, mark);
            case NodeKind.Cast: return Cast(e, mark);
            case NodeKind.Lambda:
                // A lambda is looked at where it gets its function type (BindLambda)
                if (expected != null && expected.Kind == TypeKind.Delegate) return BindLambda(e, expected);
                return new Operand(new BoundUnboundLambda(e, TypeSym.LambdaType, null), TypeSym.LambdaType, null);
            case NodeKind.This:
                {
                    var origin = BinderState.Origin(e);
                    if (_b.Static || _b.Type == null)
                    {
                        Error("CS0026", "Keyword 'this' is not valid in a static property, static method, or static field initializer", e);
                        return Bound(e, mark, _b.Bad(TypeSym.ErrorType, origin));
                    }
                    if (_b.InstanceFieldInit) Error("CS0027", "Keyword 'this' is not available in the current context", e);
                    _b.Lookup.CheckThisInLambda(e);
                    var type = _b.Type.SelfType();
                    if (!IsObject(type) && !IsStruct(type)) return Bound(e, mark, _b.Refused1("this of type " + type.Name, type, origin));
                    return Bound(e, mark, new Operand(new BoundThis(type, origin), type, null));
                }
            case NodeKind.SwitchExpr: return _b.Pats.SwitchValue(e, expected, mark);
            case NodeKind.Paren:
                {
                    var inner = Bind(e.A!, expected);
                    // The parentheses keep a name from being read as what it names
                    if (inner.E is BoundNonValue) inner = new Operand(new BoundInert(inner.Type, inner.E.Origin), inner.Type, inner.Const);
                    return Bound(e, mark, inner);
                }
            case NodeKind.Tuple: return Bound(e, mark, Tuple(e, expected));
            case NodeKind.Checked:
                {
                    // Constant expressions inside unchecked(...) do not treat overflow as an error (checked(...) restores it).
                    // checked sets the context of the + - * and the negations of ints written inside it
                    bool saveUnchecked = _b.Unchecked;
                    bool saveChecked = _b.CheckedOps;
                    _b.Unchecked = e.Value == 0;
                    _b.CheckedOps = e.Value == 1;
                    var inner = Bind(e.A!, expected);
                    _b.Unchecked = saveUnchecked;
                    _b.CheckedOps = saveChecked;
                    return Bound(e, mark, inner);
                }
            case NodeKind.Typeof:
                return Bound(e, mark, _b.Bad(TypeSym.ErrorType, BinderState.Origin(e)));
            case NodeKind.ArrayInit:
                Error("CS0622", "Can only use array initializer expressions to assign to array types", e);
                return Bound(e, mark, _b.Bad(TypeSym.ErrorType, BinderState.Origin(e)));
        }
        Error("CS1525", "Invalid expression term", e);
        return Bound(e, mark, _b.Bad(TypeSym.ErrorType, BinderState.Origin(e)));
    }

    // ---- `?.` chains ----

    // The type of an expression inside a `?.` chain as the chain gives it: a value type becomes `T?`
    public static TypeSym Lift(TypeSym t)
    {
        if (t.IsValueType && t.Kind != TypeKind.Nullable && t.Kind != TypeKind.Void) return TypeSym.NullableOf(t);
        return t;
    }

    // A chain in the position of a value: each `?.` from the last one out is its receiver held once, and when that is not null what follows, and else null.
    // whole is the type the binder gave the chain
    private Operand Close(BoundChain chain, TypeSym whole)
    {
        var origin = chain.At;
        BoundExpr value = chain.Inner;
        bool ok = true;
        for (int i = chain.Tests.Count - 1; i >= 0 && ok; i--)
        {
            // A value of a value type is the `T?` that has it
            if (value.Type.IsValueType && !IsNullable(value.Type))
            {
                if (!IsPlain(TypeSym.NullableOf(value.Type)))
                {
                    _b.Refuse("conditional access of " + value.Type.Name);
                    ok = false;
                    break;
                }
                value = new BoundConversion(BoundConversionKind.ToNullable, value, TypeSym.NullableOf(value.Type), origin);
            }
            if (!IsReference(value.Type) && !IsNullable(value.Type))
            {
                _b.Refuse("conditional access of " + value.Type.Name);
                ok = false;
                break;
            }
            BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), value.Type, origin);
            value = new BoundSequence(chain.Befores[i], new BoundConditional(chain.Tests[i], value, none, value.Type, origin), value.Type, origin);
        }
        if (ok && !SameType(value.Type, whole))
        {
            _b.Refuse("conditional access of " + value.Type.Name + " for " + whole.Name);
            ok = false;
        }
        return new Operand(ok ? value : new BoundBad(whole, origin), whole, null);
    }

    // A chain as a statement (`a?.M();`): the call runs when a is not null, and what it gives is dropped
    private void CloseStatement(BoundChain chain, List<BoundStat> acc)
    {
        var origin = chain.At;
        var built = chain.Inner;
        if (!(built is BoundCall || built is BoundBuiltinCall || built is BoundInvoke || built is BoundOutCall))
        {
            _b.Refuse("conditional access as a statement");
            return;
        }
        var stats = new List<BoundStat>();
        stats.Add(new BoundExprStat(built, origin));
        for (int i = chain.Tests.Count - 1; i >= 0; i--)
        {
            var outer = new List<BoundStat>();
            foreach (var b in chain.Befores[i]) outer.Add(b);
            outer.Add(new BoundIf(chain.Tests[i], new BoundBlock(stats), null, origin));
            stats = outer;
        }
        foreach (var s in stats) acc.Add(s);
    }

    // ---- Expression statements ----

    // An expression as a statement: only assignments, calls, ++ / --, and new are allowed. origin is the position of the statement
    public void ExprStatement(Node e, IlPos? origin, List<BoundStat> acc)
    {
        CheckStatementExpression(e);
        var op = BindTop(e, null);
        // `a?.M();`: the call runs when a is not null, and what it gives is dropped
        if (e.Kind == NodeKind.Call && op.E is BoundChain chain)
        {
            CloseStatement(chain, acc);
            return;
        }
        if (op.E is BoundChain open) op = Close(open, op.Type);
        BoundExpr built;
        if (e.Kind == NodeKind.Assign)
        {
            built = _b.Val(op, e);
            // The value of `x ??= y` on a `T?` is the T it has afterwards: a statement drops it
            if (built is BoundConversion taken && taken.Kind == BoundConversionKind.FromNullable && taken.E is BoundCompoundAssign) built = taken.E;
        }
        else if (e.Kind == NodeKind.PostIncDec || e.Kind == NodeKind.PreIncDec || e.Kind == NodeKind.Call || e.Kind == NodeKind.New) built = _b.Val(op, e);
        else
        {
            _b.Refuse("expression statement " + e.Kind, e);
            return;
        }
        acc.Add(new BoundExprStat(built, origin));
    }

    /// <summary>文として書いた式 e が、文にできる式 (代入、呼び出し、++ / --、new) でなければ診断を出す。</summary>
    public void CheckStatementExpression(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.Assign:
            case NodeKind.Call:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
            case NodeKind.New:
            // Expressions outside the subset (throw expressions, await, etc.; already reported by syntax)
            case NodeKind.Unsupported:
                break;
            default:
                if (ReportedAt(e)) break;
                Error("CS0201", "Only assignment, call, increment, decrement, and new object expressions can be used as a statement", e);
                break;
        }
    }

    // Whether out-of-subset syntax (TCS1001) has already been reported at e's position (a skipped expression remains as a null literal)
    public bool ReportedAt(Node e)
    {
        foreach (var d in _c.Diags.Items)
        {
            if (d.File == e.File && d.Pos == e.Pos && d.Code == "TCS1001") return true;
        }
        return false;
    }

    // Whether what has already been reported as out-of-subset syntax (TCS1001) in file
    public bool Reported(SourceFile file, string what)
    {
        foreach (var d in _c.Diags.Items)
        {
            if (d.File == file && d.Code == "TCS1001" && d.Message.Contains(what)) return true;
        }
        return false;
    }

    // ---- Literals ----

    // Whether the integer literal bound last is 2147483648: under a unary minus it is int.MinValue
    public bool ExactMin;

    private Operand IntLit(Node e, int mark)
    {
        TypeSym type;
        bool exactMin;
        var c = Constants.IntLiteral(_b, e, out type, out exactMin);
        ExactMin = exactMin;
        var origin = BinderState.Origin(e);
        if (_b.Checks.Checking(e))
        {
            _b.Checks.IntLiteral(e, type, c, exactMin);
            _b.Checks.Bound(e, mark, type, null);
        }
        if (!IsInteger(type)) return new Operand(_b.Refused1("literal", type, origin).E, type, c);
        return new Operand(new BoundLiteral(c, type, origin), type, c);
    }

    private Operand Default(Node e, TypeSym? expected)
    {
        TypeSym t;
        if (e.A != null) t = _d.ResolveType(e.A, _b.Scope!);
        else if (expected != null) t = expected;
        else
        {
            Error("CS8716", "There is no target type for the default literal", e);
            t = TypeSym.ErrorType;
        }
        var origin = BinderState.Origin(e);
        var value = DefaultFor(t, origin);
        if (value == null)
        {
            _b.Refuse("default of " + t.Name);
            value = new BoundBad(t, origin);
        }
        return new Operand(value, t, Constants.DefaultConst(t));
    }

    // (a, b): a tuple of the element types. If there is a target tuple type, convert the elements to its types
    public Operand Tuple(Node e, TypeSym? expected)
    {
        var origin = BinderState.Origin(e);
        var elements = new List<Operand>();
        var type = TupleElements(e, expected, elements, null);
        var items = new List<BoundExpr>();
        for (int i = 0; i < elements.Count; i++) items.Add(_b.Val(elements[i], e.Item(i)));
        if (!IsStruct(type)) return new Operand(_b.Refused1("tuple of type " + type.Name, type, origin).E, type, null);
        // A tuple is a value of the library's ValueTuple struct: without the library among the sources it has no declaration to be a value of
        if (!_b.C.TypesByFullName.ContainsKey("System.ValueTuple" + items.Count)) return new Operand(_b.Refused1("tuple without System.ValueTuple", type, origin).E, type, null);
        for (int i = 0; i < items.Count; i++)
        {
            if (!SameType(items[i].Type, type.Args![i])) return new Operand(_b.Refused1("tuple element of " + items[i].Type.Name + " for " + type.Args[i].Name, type, origin).E, type, null);
        }
        return new Operand(new BoundTuple(items, type, origin), type, null);
    }

    /// <summary>tuple の式 e の要素を bind して elements に入れ、tuple の型を返す。temps には、要素ごとに、それが作った temporary の範囲 (最初と終わり) を入れる。</summary>
    public TypeSym TupleElements(Node e, TypeSym? expected, List<Operand> elements, List<int>? temps)
    {
        var t = new TypeSym(TypeKind.Tuple, "tuple");
        t.Args = new List<TypeSym>();
        t.Names = new List<string>();
        bool target = expected != null && expected.Kind == TypeKind.Tuple && expected.Args!.Count == e.Count;
        for (int i = 0; i < e.Count; i++)
        {
            int first = _b.Temps.Count;
            var item = target ? Check(e.Item(i), expected!.Args![i]) : Synthesize(e.Item(i));
            if (temps != null)
            {
                temps.Add(first);
                temps.Add(_b.Temps.Count);
            }
            elements.Add(item);
            var et = item.Type;
            if (et.Kind == TypeKind.Null || et.Kind == TypeKind.Lambda || et.Kind == TypeKind.MethodGroup)
            {
                Error("CS8135", "Tuple with " + e.Count + " elements cannot be converted to type 'object'", e.Item(i));
                et = TypeSym.ErrorType;
            }
            t.Args.Add(et);
            string name = e.List2 != null && i < e.List2.Count ? e.List2[i].Text : "";
            if (name == "" && !target)
            {
                // Inferred element names (a / b in var t = (a, b))
                var el = e.Item(i);
                if (el.Kind == NodeKind.Name) name = el.Text;
                else if (el.Kind == NodeKind.Member) name = el.Text;
                // ItemN and Rest are not inferred as element names (C# rule)
                if (Lookup.IsReservedTupleName(name)) name = "";
            }
            t.Names.Add(name);
        }
        // 8 or more elements is TupleArity (Compliance stops it at the syntax level)
        return target ? expected! : t;
    }

    // ---- Interpolation ----

    // `$"a{x}b"`: the concatenation of its parts, each hole as text. An interpolation of one hole alone is still text: a null string is the empty text.
    // As in C# 10, the interpolated string is a constant when every hole is a non-null string constant with no alignment or format
    private Operand Interpolation(Node e)
    {
        var origin = BinderState.Origin(e);
        bool constant = true;
        string folded = "";
        BoundExpr? result = null;
        int parts = 0;
        bool text = false;
        if (e.List != null)
        {
            foreach (var part in e.List)
            {
                BoundExpr piece;
                if (part.Kind != NodeKind.InterpHole)
                {
                    folded += part.Text;
                    piece = new BoundLiteral(ConstValue.OfString(part.Text), TypeSym.StringType, origin);
                    text = true;
                }
                else
                {
                    var hole = Synthesize(part.A!);
                    CheckStringifiable(hole.Type, part.A!);
                    // Alignment must be a literal (or a negative literal) (expressions cannot be embedded in the format string)
                    if (part.B != null && !(part.B.Kind == NodeKind.IntLit || part.B.Kind == NodeKind.Unary && part.B.Text == "-" && part.B.A != null && part.B.A.Kind == NodeKind.IntLit))
                        _c.Refuse(Refusal.Syntax("NonConstantAlignment", Reason.Semantic), part);
                    // Format precision must be digits only
                    if (Constants.IsMalformedFormatSpecifier(part.Text)) _c.Refuse(Refusal.Syntax("MalformedFormatSpecifier", Reason.Semantic), part);
                    // Formats that cannot be mapped (custom formats such as "0.00", C, P, etc.) are rejected rather than silently producing a different string
                    else if (part.Text != "" && !IsSupportedHoleFormat(hole.Type, part.Text))
                        _c.Refuse(Refusal.Syntax("UnsupportedFormatSpecifier(" + part.Text + ")", Reason.Runtime), part);
                    ConstValue? width = null;
                    if (part.B != null)
                    {
                        var aligned = Check(part.B, TypeSym.IntType);
                        width = aligned.Const;
                        if (width == null) Error("CS0150", "A constant value is expected", part.B);
                    }
                    if (part.B == null && part.Text == "" && hole.Const != null && hole.Const.Kind == ConstKind.String) folded += hole.Const.S;
                    else constant = false;
                    var ht = IlTypes.UnwrapNullable(hole.Type);
                    // A bool, a string, a char, a Rune and a type that declares ToString() have one text: a format changes nothing
                    bool formatted = part.Text != "" && !(ht.Kind == TypeKind.Rune || ht.Kind == TypeKind.Bool || ht.Kind == TypeKind.String || ht.Kind == TypeKind.Char || IlTypes.HasToStringOverride(ht));
                    piece = formatted ? _b.Conv.Formatted(hole, part.A!, part.Text, origin, "interpolation format") : _b.Conv.Text(hole, part.A!, origin, "interpolation of ");
                    if (formatted || hole.Type.Kind != TypeKind.String) text = true;
                    if (part.B != null)
                    {
                        if (width == null || width.Kind != ConstKind.Int) _b.Refuse("interpolation alignment");
                        else piece = new BoundPad(piece, width.I, TypeSym.StringType, origin);
                        text = true;
                    }
                }
                parts++;
                result = result == null ? piece : new BoundBinary(BoundBinaryOp.StringConcat, result, piece, TypeSym.StringType, origin);
            }
        }
        if (result == null) result = new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, origin);
        // One hole that is a string: the concatenation with the empty text makes a null string the empty text
        else if (parts == 1 && !text) result = new BoundBinary(BoundBinaryOp.StringConcat, new BoundLiteral(ConstValue.OfString(""), TypeSym.StringType, origin), result, TypeSym.StringType, origin);
        return new Operand(result, TypeSym.StringType, constant ? ConstValue.OfString(folded) : null);
    }

    // Whether an interpolation hole's format can be mapped to the same string as .NET. bool / string / char / Rune and types with ToString do not use the format (.NET also ignores it unless the type is IFormattable)
    private static bool IsSupportedHoleFormat(TypeSym type, string format)
    {
        var t = IlTypes.UnwrapNullable(type);
        if (t.Kind == TypeKind.Bool || t.Kind == TypeKind.String || t.Kind == TypeKind.Char || IlTypes.IsRune(t)) return true;
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface) return true;
        if (t.Kind == TypeKind.Enum) return format == "G" || format == "g" || format == "F" || format == "f" || format == "D" || format == "d";
        if (IlTypes.IsFloating(t)) return Constants.IsSupportedNumberFormat(format, true);
        if (IlTypes.IsIntegral(t)) return Constants.IsSupportedNumberFormat(format, false);
        return false;
    }

    // A value written as text has a text: void, a method group and a type without ToString() have none
    public void CheckStringifiable(TypeSym t, Node e)
    {
        if (t.Kind == TypeKind.Void) Error("CS0029", "Cannot implicitly convert type 'void' to 'object'", e);
        if (t.Kind == TypeKind.Lambda || t.Kind == TypeKind.MethodGroup) Error("CS0428", "Cannot convert method group to non-delegate type 'object'", e);
        if (t.Kind == TypeKind.Class || t.Kind == TypeKind.Struct || t.Kind == TypeKind.Interface)
        {
            if (!HasToString(t)) _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), e);
        }
        if (t.Kind == TypeKind.List || t.Kind == TypeKind.Dict || t.Kind == TypeKind.Array || t.Kind == TypeKind.HashSet || t.Kind == TypeKind.Queue || t.Kind == TypeKind.Delegate || t.Kind == TypeKind.Tuple)
            _c.Refuse(Refusal.Syntax("UnsupportedToString(" + t.FullDisplay() + ")", Reason.Semantic), e);
        if (t.Kind == TypeKind.Utf8Bytes) _c.Refuse(Refusal.Syntax("Utf8Bytes in string conversion (call ToString())", Reason.Semantic), e);
    }

    private static bool HasToString(TypeSym t)
    {
        if (t.Decl == null) return false;
        var list = t.Decl.Lookup("ToString");
        if (list == null) return false;
        foreach (var m in list)
        {
            if (m.Kind == SymKind.Method && m.ParamCount == 0 && m.Decl != null && m.Decl.Has(Mods.Override)) return true;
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

    /// <summary>構文 at が target-typed な conditional (null と値型の腕) なら、変換する前の腕。</summary>
    public ConditionalArms? TargetTypedArms(Node at, BoundExpr e)
    {
        for (int i = _targetTyped.Count - 1; i >= 0; i--)
        {
            if (_targetTyped[i].Syntax == at) return _targetTyped[i];
        }
        return null;
    }

    // Whether e is the default literal without a type; parentheses around it leave it the same literal, as in C#
    public static bool IsDefaultLiteral(Node e)
    {
        while (e.Kind == NodeKind.Paren) e = e.A!;
        return e.Kind == NodeKind.DefaultLit && e.A == null;
    }

    // The type to bind a conditional arm that has no type of its own to, where other is the type of the other arm.
    // The default literal converts to any type, so the type of the other arm is the natural type of the conditional and the literal takes it, as in C#; the target type applies only to the result.
    // The other target-typed arms, and the default literal beside an arm that has no type either, take the target type.
    private static TypeSym? UntypedArmType(Node arm, TypeSym other, TypeSym? expected)
    {
        bool otherHasType = other.Kind != TypeKind.Null && other.Kind != TypeKind.Lambda && other.Kind != TypeKind.MethodGroup && !other.IsError;
        if (IsDefaultLiteral(arm) && otherHasType) return other;
        return expected ?? other;
    }

    private Operand BindConditional(Node e, TypeSym? expected)
    {
        var origin = BinderState.Origin(e);
        var cond = BindCondition(e.A!);
        bool bTarget = Overloads.IsTargetTyped(e.B!);
        bool cTarget = Overloads.IsTargetTyped(e.C!);
        Operand b;
        Operand c;
        if (bTarget && !cTarget)
        {
            int first = _b.Temps.Count;
            c = Bind(e.C!, expected);
            int middle = _b.Temps.Count;
            b = Bind(e.B!, UntypedArmType(e.B!, c.Type, expected));
            // The arms are evaluated as they are written
            _b.SwapTemps(first, middle, _b.Temps.Count);
        }
        else if (cTarget && !bTarget)
        {
            b = Bind(e.B!, expected);
            c = Bind(e.C!, UntypedArmType(e.C!, b.Type, expected));
        }
        else
        {
            b = Bind(e.B!, expected);
            c = Bind(e.C!, expected);
        }
        var bt = b.Type;
        var ct = c.Type;
        TypeSym? result = null;
        bool targetTyped = false;
        if (TypeSym.Same(bt, ct)) result = bt;
        else if (bt.Kind == TypeKind.Null && ct.IsNullable) result = ct;
        else if (ct.Kind == TypeKind.Null && bt.IsNullable) result = bt;
        // A pair of null and a value type has no natural type, so use the target type if there is one (target-typed; each arm is converted to the target)
        else if (bt.Kind == TypeKind.Null && ct.IsValueType)
        {
            result = expected != null && expected.IsNullable && _b.Conv.IsImplicitlyConvertible(ct, expected) ? expected : TypeSym.NullableOf(ct);
            targetTyped = true;
        }
        else if (ct.Kind == TypeKind.Null && bt.IsValueType)
        {
            result = expected != null && expected.IsNullable && _b.Conv.IsImplicitlyConvertible(bt, expected) ? expected : TypeSym.NullableOf(bt);
            targetTyped = true;
        }
        else if (Overloads.IsTargetTyped(e.B!) || Overloads.IsTargetTyped(e.C!) || bt.Kind == TypeKind.Lambda || ct.Kind == TypeKind.Lambda) result = expected;
        else if (_b.Conv.IsImplicitlyConvertible(bt, ct) && !_b.Conv.IsImplicitlyConvertible(ct, bt)) result = ct;
        else if (_b.Conv.IsImplicitlyConvertible(ct, bt) && !_b.Conv.IsImplicitlyConvertible(bt, ct)) result = bt;
        else if (expected != null && _b.Conv.IsImplicitlyConvertible(bt, expected) && _b.Conv.IsImplicitlyConvertible(ct, expected)) result = expected;
        if (result == null)
        {
            if (!bt.IsError && !ct.IsError) Error("CS0173", "Type of conditional expression cannot be determined because there is no implicit conversion between '" + bt.Display() + "' and '" + ct.Display() + "'", e);
            return _b.Bad(TypeSym.ErrorType, origin);
        }
        var condE = _b.Val(cond, e.A!);
        if (targetTyped) _targetTyped.Add(new ConditionalArms(e, condE, b, c));
        var whenTrue = _b.Conv.Coerce(b, result, e.B!);
        var whenFalse = _b.Conv.Coerce(c, result, e.C!);
        ConstValue? value = null;
        if (cond.Const != null && whenTrue.Const != null && whenFalse.Const != null && cond.Const.Kind == ConstKind.Bool) value = cond.Const.B ? whenTrue.Const : whenFalse.Const;
        return Conditional(e, condE, whenTrue, whenFalse, result, origin, value);
    }

    /// <summary>`cond ? whenTrue : whenFalse` の node。腕は型 type に変換してある。</summary>
    public Operand Conditional(Node e, BoundExpr cond, Operand whenTrue, Operand whenFalse, TypeSym type, IlPos? origin, ConstValue? value)
    {
        if (!IsPlain(type)) return new Operand(_b.Refused1("conditional of type " + type.Name, type, origin).E, type, value);
        var t = _b.Val(whenTrue, e.B!);
        var f = _b.Val(whenFalse, e.C!);
        if (!SameType(t.Type, type) || !SameType(f.Type, type)) return new Operand(_b.Refused1("conditional arms", type, origin).E, type, value);
        return new Operand(new BoundConditional(cond, t, f, type, origin), type, value);
    }

    // ---- Casts ----

    private Operand Cast(Node e, int mark)
    {
        var origin = BinderState.Origin(e);
        var to = _d.ResolveType(e.A!, _b.Scope!);
        int found = _b.Checks.Mark();
        var operand = Bind(e.B!, to);
        // A uint operand of a cast to int or to an enum is read as its bits
        if ((to.Kind == TypeKind.Int || to.Kind == TypeKind.Enum) && Subset.IsUInt(operand.Type)) _b.Checks.WithdrawUIntRange(found);
        var result = _b.Conv.Cast(e, operand, e.B!, to, origin);
        if (_b.Checks.Checking(e)) _b.Checks.Cast(e, mark, operand.Type, to, _b.Conv.ImplicitKind(operand.Const, operand.Type, to) >= 0 && !TypeSym.Same(operand.Type, to));
        return result;
    }

    private Operand As(Node e, int mark)
    {
        var origin = BinderState.Origin(e);
        var operand = Synthesize(e.A!);
        var to = _d.ResolveType(e.B!, _b.Scope!);
        if (!(to.IsError || operand.Type.IsError))
        {
            if (!to.IsNullable || to.Kind == TypeKind.Nullable) Error("CS0077", "The as operator must be used with a reference type or nullable type", e);
            else if (to.Kind != TypeKind.Class && to.Kind != TypeKind.Interface) _c.Refuse(Refusal.Syntax("UnverifiableTypeTest(" + to.FullDisplay() + ")", Reason.Runtime), e);
        }
        if (_b.Checks.Checking(e)) _b.Checks.As(e, mark, operand.Type, to);
        // `as` to a class is not in the language (support-matrix): only an interface is tried here
        if (!IsObject(to) || to.Kind != TypeKind.Interface) return new Operand(_b.Refused1("as " + to.Name, to, origin).E, to, null);
        return new Operand(new BoundConversion(BoundConversionKind.As, _b.Val(operand, e.A!), to, origin), to, null);
    }

    // ---- lambda ----

    // What BindLambdaInfer gave last: the parameters and the statements of the body, and for an expression body bound to infer its type the constant it is
    private List<LocalSym>? _lambdaParams;
    private List<BoundStat>? _lambdaStats;
    private ConstValue? _trialConst;

    /// <summary>lambda e を、関数の型 del の値として bind する。</summary>
    public Operand BindLambda(Node e, TypeSym del)
    {
        var origin = BinderState.Origin(e);
        BindLambdaInfer(e, del, false, origin);
        var parameters = _lambdaParams;
        var stats = _lambdaStats;
        if (_b.Checks.Checking(e)) _b.Checks.Bound(e, _b.Checks.Mark(), del, null);
        // `x => body` and `(x, y) => { ... }`: the parameters and the result are those of the type of function value
        if (!IsFunction(del)) return new Operand(_b.Refused1("lambda of type " + del.Name, del, origin).E, del, null);
        if (parameters == null || parameters.Count != del.Args!.Count) return new Operand(_b.Refused1("lambda parameters", del, origin).E, del, null);
        for (int i = 0; i < parameters.Count; i++)
        {
            if (!SameType(parameters[i].Type, del.Args[i])) return new Operand(_b.Refused1("lambda parameters", del, origin).E, del, null);
        }
        if (stats == null) return new Operand(_b.Refused1("lambda body", del, origin).E, del, null);
        return new Operand(new BoundLambda(parameters, new BoundBlock(stats), del, origin), del, null);
    }

    // If del's Ret is ErrorType and infer is set, infer and return the return type.
    // VoidType means the body returns no value, so it fits only a delegate that returns nothing; null means no type is known, and the body may fit any delegate.
    private TypeSym? BindLambdaInfer(Node e, TypeSym del, bool infer, IlPos? origin)
    {
        _lambdaParams = null;
        _lambdaStats = null;
        _trialConst = null;
        var ps = del.Args!;
        if (e.Count != ps.Count)
        {
            Error("CS1593", "Delegate '" + del.Display() + "' does not take " + e.Count + " arguments", e);
            return null;
        }
        var saveLambda = _b.Lambda;
        var saveDepth = _b.Depth;
        var saveBreak = _b.BreakTarget;
        var saveContinue = _b.ContinueTarget;
        var frame = new LambdaFrame();
        frame.Ret = infer ? null : del.Ret;
        frame.Infer = infer;
        frame.Static = e.Has(Mods.Static) || (saveLambda != null && saveLambda.Static);
        _b.Lambda = frame;
        _b.Depth = 0;
        _b.BreakTarget = AcrossLambda(_b.BreakTarget);
        _b.ContinueTarget = AcrossLambda(_b.ContinueTarget);
        _b.PushScope();
        _b.Locals!.IsLambda = true;
        _b.Locals.IsStatic = e.Has(Mods.Static);
        var parameters = new List<LocalSym>();
        for (int i = 0; i < e.Count; i++)
        {
            var p = e.Item(i);
            var pt = ps[i];
            if (p.A != null)
            {
                var declared = _d.ResolveParamType(p.A, _b.Scope!);
                if (!TypeSym.Same(declared, pt) && !declared.IsError && !pt.IsError && !infer) Error("CS1678", "Parameter " + (i + 1) + " is declared as type '" + declared.Display() + "' but should be '" + pt.Display() + "'", p);
                pt = declared;
            }
            var l = new LocalSym(p.Text, pt);
            l.IsParam = true;
            _b.Declare(p, l);
            parameters.Add(l);
        }
        TypeSym? result = null;
        var stats = new List<BoundStat>();
        ConstValue? trialConst = null;
        if (e.A != null)
        {
            // The variables an expression body declares are in a scope nested in that of the parameters, as the locals of a block body are.
            // The locals the expression declares (`out var`, the variable of a pattern) are locals of the body
            _b.PushScope();
            var outerDeclared = _b.Declared;
            _b.Declared = null;
            int at = stats.Count;
            if (infer)
            {
                var value = Synthesize(e.A);
                result = value.Type;
                trialConst = value.Const;
            }
            else if (del.Ret!.Kind == TypeKind.Void) ExprStatement(e.A, origin, stats);
            else
            {
                var value = Check(e.A, del.Ret);
                var given = _b.Val(value, e.A);
                if (!SameType(given.Type, del.Ret)) _b.Refuse("value of " + given.Type.Name + " for " + del.Ret.Name, e.A);
                stats.Add(new BoundReturn(given, origin));
            }
            if (_b.Declared != null)
            {
                for (int i = 0; i < _b.Declared.Count; i++) stats.Insert(at + i, _b.Declared[i]);
            }
            _b.Declared = outerDeclared;
            _b.PopScope();
        }
        else if (e.B != null)
        {
            int mark = _c.Diags.Items.Count;
            int refusals = _b.Refusals;
            var block = _b.Stmts.Block(e.B);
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
                if (!returnsValue && (frame.Returns.Count > 0 || EndReachable(block, mark, _b.Refusals > refusals))) result = TypeSym.VoidType;
            }
        }
        _b.PopScope();
        _b.Lambda = saveLambda;
        _b.Depth = saveDepth;
        _b.BreakTarget = saveBreak;
        _b.ContinueTarget = saveContinue;
        _lambdaParams = parameters;
        _lambdaStats = e.A != null || e.B != null ? stats : null;
        _trialConst = trialConst;
        return result;
    }

    // Whether control reaches the end of the block body of a lambda (mark: the number of diagnostics before it was bound).
    // A body with no bound tree counts as one whose end is reached
    private bool EndReachable(BoundBlock block, int mark, bool refused)
    {
        if (!_b.Decls.BoundAsCSharp(mark) || refused) return true;
        // What the flow reports is dropped here: the body is checked as part of the body it is in
        var flow = new Flow(new Diagnostics());
        flow.Body(block, null);
        return flow.EndReachable;
    }

    // A jump target seen from a lambda body: control cannot leave the body
    private static JumpTarget AcrossLambda(JumpTarget t) => t == JumpTarget.None ? JumpTarget.None : JumpTarget.OutsideLambda;

    // Return type when the lambda is bound with the delegate's parameter types (VoidType for void, null if unknown or if the body fits every return type)
    public TypeSym? LambdaReturnFor(Node lambda, TypeSym del)
    {
        if (del.Args == null || del.Args.Count != lambda.Count) return null;
        foreach (var a in del.Args)
        {
            if (a.ContainsTypeParam()) return null;
        }
        return InferLambdaReturn(lambda, del.Args);
    }

    // Whether the lambda can be converted to this delegate (whether the return type matches)
    public bool LambdaFits(Node lambda, TypeSym del)
    {
        if (del.Ret == null || del.Ret.ContainsTypeParam()) return true;
        var x = LambdaReturnFor(lambda, del);
        if (x == null || x.IsError) return true;
        if (del.Ret.Kind == TypeKind.Void)
        {
            // An expression body must be an expression that can be an expression statement (a call etc.). A block must have no value in its returns
            if (lambda.A != null) return IsStatementExpression(lambda.A);
            return x.Kind == TypeKind.Void;
        }
        if (x.Kind == TypeKind.Void) return false;
        if (x.Kind == TypeKind.Null) return del.Ret.IsNullable;
        return _b.Conv.ImplicitKind(_trialConst, x, del.Ret) >= 0;
    }

    private static bool IsStatementExpression(Node e)
    {
        switch (e.Kind)
        {
            case NodeKind.Assign:
            case NodeKind.Call:
            case NodeKind.PostIncDec:
            case NodeKind.PreIncDec:
            case NodeKind.New:
                return true;
        }
        return false;
    }

    // Trial-bind the lambda body to find its return type. What the trial binds is dropped, with its diagnostics, its temporaries and what was refused in it:
    // the binding that converts the lambda to its delegate type binds every expression of the body
    public TypeSym? InferLambdaReturn(Node lambda, List<TypeSym> ps)
    {
        int save = _c.Diags.Items.Count;
        int temps = _b.Temps.Count;
        int refused = _b.Refused != null ? _b.Refused.Count : 0;
        bool refusedHere = _b.RefusedHere;
        int refusals = _b.Refusals;
        var del = TypeSym.Delegate(ps, TypeSym.ErrorType);
        bool trial = _b.Trial;
        _b.Trial = true;
        _b.Quiet++;
        var t = BindLambdaInfer(lambda, del, true, null);
        _b.Quiet--;
        _b.Trial = trial;
        _c.Diags.Truncate(save);
        _b.DropTemps(temps);
        if (_b.Refused != null)
        {
            while (_b.Refused.Count > refused) _b.Refused.RemoveAt(_b.Refused.Count - 1);
        }
        _b.RefusedHere = refusedHere;
        _b.Refusals = refusals;
        return t;
    }
}
