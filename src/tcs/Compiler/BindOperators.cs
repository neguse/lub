using System.Collections.Generic;
using static Tcs.BoundTypes;

namespace Tcs;

// Operators: unary, binary, `??`, assignment, compound assignment, `++` and `--`. The operand types choose the operator as C# does (numeric promotion, lifting over `T?`,
// an operator the program declares), the operands are converted to what it takes, and a constant operation has its value.
// The built-in operators are the table OperatorOf: an operator that is not in it for the types of its operands has no bound node.
public sealed class OperatorBinder
{
    private readonly BinderState _b;
    private readonly Compilation _c;

    public OperatorBinder(BinderState b)
    {
        _b = b;
        _c = b.C;
    }

    private void Error(string code, string message, Node at) => _c.Error(code, message, at);

    private BoundExpr No(string what, TypeSym type, IlPos origin)
    {
        _b.Refuse(what);
        return new BoundBad(type, origin);
    }

    // ---- Unary ----

    public Operand Unary(Node e, int mark)
    {
        var origin = BinderState.Origin(e);
        string op = e.Text;
        Operand a;
        if (op == "-" && e.A!.Kind == NodeKind.IntLit)
        {
            a = _b.Exprs.Bind(e.A, null);
            if (_b.Exprs.ExactMin)
            {
                // -2147483648
                var min = ConstValue.OfInt(-2147483647 - 1);
                return UnaryDone(e, mark, a, TypeSym.IntType, null, min, origin);
            }
        }
        else a = _b.Exprs.Bind(e.A!, null);
        var t = a.Type;
        if (t.IsError) return UnaryDone(e, mark, a, t, null, null, origin);
        if (t.Kind == TypeKind.Nullable && (op == "-" || op == "!" || op == "~" || op == "+"))
        {
            // Lifted unary operators
            var inner = op == "!" ? TypeSym.BoolType : Promote(t.Elem);
            if (inner != null && (op != "!" || t.Elem.Kind == TypeKind.Bool))
            {
                a = _b.Conv.Coerce(a, TypeSym.NullableOf(inner), e.A!);
                return UnaryDone(e, mark, a, TypeSym.NullableOf(inner), null, null, origin);
            }
        }
        switch (op)
        {
            case "!":
                {
                    a = _b.Conv.Coerce(a, TypeSym.BoolType, e.A!);
                    ConstValue? c = null;
                    if (a.Const != null && a.Const.Kind == ConstKind.Bool) c = ConstValue.OfBool(!a.Const.B);
                    return UnaryDone(e, mark, a, TypeSym.BoolType, null, c, origin);
                }
            case "-":
            case "+":
                {
                    if (t.Decl != null)
                    {
                        var op1 = Overloads.FindUserOperator(t, op == "-" ? "op_UnaryNegation" : "op_UnaryPlus", 1);
                        if (op1 != null) return UnaryDone(e, mark, a, op1.Type, op1, null, origin);
                    }
                    var pt = Promote(t);
                    if (pt == null)
                    {
                        Error("CS0023", "Operator '" + op + "' cannot be applied to operand of type '" + t.Display() + "'", e);
                        return UnaryDone(e, mark, a, TypeSym.ErrorType, null, null, origin);
                    }
                    a = _b.Conv.Coerce(a, pt, e.A!);
                    ConstValue? c = null;
                    if (a.Const != null)
                    {
                        if (pt.Kind == TypeKind.Float) c = ConstValue.OfFloat(op == "-" ? -a.Const.F : a.Const.F);
                        else
                        {
                            int v = a.Const.I;
                            if (op == "-" && v == -2147483647 - 1 && pt.Kind == TypeKind.Int && !_b.Unchecked)
                                Error("CS0220", "The operation overflows at compile time in checked mode", e);
                            c = ConstValue.OfInt(op == "-" ? unchecked(-v) : v);
                        }
                    }
                    return UnaryDone(e, mark, a, pt, null, c, origin);
                }
            case "~":
                {
                    if (t.Kind == TypeKind.Enum) return UnaryDone(e, mark, a, t, null, null, origin);
                    var pt = Promote(t);
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0023", "Operator '~' cannot be applied to operand of type '" + t.Display() + "'", e);
                        return UnaryDone(e, mark, a, TypeSym.ErrorType, null, null, origin);
                    }
                    a = _b.Conv.Coerce(a, pt, e.A!);
                    ConstValue? c = null;
                    if (a.Const != null) c = ConstValue.OfInt(~a.Const.I);
                    return UnaryDone(e, mark, a, pt, null, c, origin);
                }
        }
        Error("CS0023", "Operator '" + op + "' cannot be applied", e);
        return UnaryDone(e, mark, a, TypeSym.ErrorType, null, null, origin);
    }

    private Operand UnaryDone(Node u, int mark, Operand a, TypeSym type, Symbol? sym, ConstValue? c, IlPos origin)
    {
        if (_b.Checks.Checking(u)) _b.Checks.Unary(u, mark, type, sym);
        return new Operand(UnaryNode(u, a, type, sym, c, origin), type, c);
    }

    private BoundExpr UnaryNode(Node u, Operand a, TypeSym type, Symbol? sym, ConstValue? c, IlPos origin)
    {
        if (sym != null && sym.Builtin == "")
        {
            var operands = new List<Operand>();
            operands.Add(a);
            var nodes = new List<Node>();
            nodes.Add(u.A!);
            return UserOperator(sym, nodes, operands, type, origin);
        }
        // A bool the binder folded is its value: what is reachable is decided from it
        if (c != null && c.Kind == ConstKind.Bool && type.Kind == TypeKind.Bool) return new BoundLiteral(c, type, origin);
        // int.MinValue is written as the negation of a literal that is not an int
        if (u.Text == "-" && c != null && c.Kind == ConstKind.Int && c.I == -2147483647 - 1 && type.Kind == TypeKind.Int) return new BoundLiteral(c, type, origin);
        var t = a.Type;
        if (!IsPlain(t) || !IsPlain(type)) return No("unary operand", type, origin);
        if (u.Text == "+") return _b.Val(a, u.A!);
        var held = IlTypes.UnwrapNullable(t);
        BoundUnaryOp op;
        if (u.Text == "-" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt)) op = _b.CheckedOps && t.Kind == TypeKind.Int ? BoundUnaryOp.IntNegChecked : BoundUnaryOp.IntNeg;
        else if (u.Text == "-" && IsFloat(held)) op = BoundUnaryOp.FloatNeg;
        else if (u.Text == "~" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt || held.Kind == TypeKind.Enum)) op = BoundUnaryOp.IntNot;
        else if (u.Text == "!" && held.Kind == TypeKind.Bool) op = BoundUnaryOp.BoolNot;
        else return No("operator " + u.Text + " on " + t.Name, type, origin);
        var e = _b.Val(a, u.A!);
        if (!SameType(e.Type, t)) return No("operator " + u.Text + " on " + e.Type.Name, type, origin);
        if (IsNullable(t)) return new BoundLiftedUnary(op, e, type, origin);
        return new BoundUnary(op, e, type, origin);
    }

    // Type of unary / binary numeric promotion
    private static TypeSym? Promote(TypeSym t)
    {
        switch (t.Kind)
        {
            case TypeKind.Int:
            case TypeKind.Char:
            case TypeKind.Byte:
            case TypeKind.Short:
                return TypeSym.IntType;
            case TypeKind.UInt:
                return TypeSym.UIntType;
            case TypeKind.Float:
                return TypeSym.FloatType;
            case TypeKind.Long:
                return TypeSym.LongType;
            case TypeKind.Double:
                return TypeSym.DoubleType;
        }
        return null;
    }

    // ---- `++` and `--` ----

    // `x++` and `--x`: x = x + 1. The value of the postfix form is x before the write
    public Operand Step(Node e, int mark)
    {
        var origin = BinderState.Origin(e);
        var target = _b.Lvalues.Target(e.A!);
        var t = target.Type;
        if (!t.IsError && !(t.IsNumeric || t.Kind == TypeKind.Enum) && !(t.Kind == TypeKind.Nullable && t.Elem.IsNumeric))
            Error("CS0023", "Operator '" + e.Text + "' cannot be applied to operand of type '" + t.Display() + "'", e);
        if (_b.Checks.Checking(e)) _b.Checks.Step(e, mark, t);
        var place = _b.Lvalues.Place(target, e.A!);
        var pt = place.Type;
        bool up = e.Text == "++";
        bool old = e.Kind == NodeKind.PostIncDec;
        var held = IlTypes.UnwrapNullable(pt);
        BoundExpr one;
        BoundBinaryOp op;
        if (IsInteger(held) || held.Kind == TypeKind.Enum)
        {
            one = new BoundLiteral(ConstValue.OfInt(1), TypeSym.IntType, origin);
            op = up ? BoundBinaryOp.IntAdd : BoundBinaryOp.IntSub;
        }
        else if (IsFloat(held))
        {
            one = new BoundLiteral(ConstValue.OfFloat(1f), TypeSym.FloatType, origin);
            op = up ? BoundBinaryOp.FloatAdd : BoundBinaryOp.FloatSub;
        }
        else return new Operand(No("step on " + pt.Name, t, origin), t, null);
        if (IsNullable(pt)) one = new BoundConversion(BoundConversionKind.ToNullable, one, TypeSym.NullableOf(one.Type), origin);
        return new Operand(new BoundCompoundAssign(op, place, one, null, old, pt, origin), t, null);
    }

    // ---- Binary ----

    // Whether e is the default literal without a type; parentheses around it leave it the same literal, as in C#
    private static bool IsDefaultLiteral(Node e) => ExprBinder.IsDefaultLiteral(e);

    public Operand Binary(Node e, TypeSym? expected, int mark)
    {
        var origin = BinderState.Origin(e);
        string op = e.Text;
        if (op == "??") return Coalesce(e, expected, mark, origin);
        Operand a;
        Operand b;
        if (op == "&&" || op == "||")
        {
            a = _b.Exprs.Check(e.A!, TypeSym.BoolType);
            b = _b.Exprs.Check(e.B!, TypeSym.BoolType);
            ConstValue? folded = null;
            if (a.Const != null && b.Const != null && a.Const.Kind == ConstKind.Bool && b.Const.Kind == ConstKind.Bool)
                folded = ConstValue.OfBool(op == "&&" ? a.Const.B && b.Const.B : a.Const.B || b.Const.B);
            return Done(e, mark, a, b, a, b, TypeSym.BoolType, null, folded, origin, 0, 0);
        }
        int afterA;
        // == default / != default: the type of default comes from the other operand
        if ((op == "==" || op == "!=") && IsDefaultLiteral(e.A!))
        {
            b = _b.Exprs.Bind(e.B!, null);
            a = _b.Exprs.Bind(e.A!, b.Type);
            afterA = _b.Temps.Count;
        }
        else if ((op == "==" || op == "!=") && IsDefaultLiteral(e.B!))
        {
            a = _b.Exprs.Bind(e.A!, null);
            afterA = _b.Temps.Count;
            b = _b.Exprs.Bind(e.B!, a.Type);
        }
        else
        {
            a = _b.Exprs.Bind(e.A!, null);
            afterA = _b.Temps.Count;
            b = _b.Exprs.Bind(e.B!, null);
        }
        int afterB = _b.Temps.Count;
        var x = a;
        var y = b;
        var lt = a.Type;
        var rt = b.Type;
        if (lt.IsError || rt.IsError)
            return Done(e, mark, x, y, a, b, op == "==" || op == "!=" || op == "<" || op == ">" || op == "<=" || op == ">=" ? TypeSym.BoolType : TypeSym.ErrorType, null, null, origin, afterA, afterB);
        // Delegate combination (multicast) is not mapped
        if ((op == "+" || op == "-") && lt.Kind == TypeKind.Delegate && (rt.Kind == TypeKind.Delegate || rt.Kind == TypeKind.MethodGroup || rt.Kind == TypeKind.Lambda))
        {
            _b.Unsupported("DelegateCombine", e);
            return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
        }
        // User-defined operators (choose the one that matches the arguments from the operators of both operand types)
        if (lt.Decl != null && lt.Kind != TypeKind.Interface && lt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Interface && rt.Kind != TypeKind.Enum)
        {
            var cand = _b.Overloads.UserOperator("op_" + Declarer.OperatorName(op, 2), e.A!, a, e.B!, b, lt, rt);
            if (cand != null)
            {
                var oa = _b.Overloads.OperatorOwnerArgs;
                a = _b.Conv.Coerce(a, cand.Params![0].Type.Subst(oa, null), e.A!);
                b = _b.Conv.Coerce(b, cand.Params[1].Type.Subst(oa, null), e.B!);
                return Done(e, mark, x, y, a, b, cand.Type.Subst(oa, null), cand, null, origin, afterA, afterB);
            }
        }
        switch (op)
        {
            case "+":
                if (lt.Kind == TypeKind.String || rt.Kind == TypeKind.String)
                {
                    _b.Exprs.CheckStringifiable(a.Type, e.A!);
                    _b.Exprs.CheckStringifiable(b.Type, e.B!);
                    ConstValue? joined = null;
                    if (a.Const != null && b.Const != null && a.Const.Kind == ConstKind.String && b.Const.Kind == ConstKind.String) joined = ConstValue.OfString(a.Const.S + b.Const.S);
                    return Done(e, mark, x, y, a, b, TypeSym.StringType, null, joined, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(b, rt, lt))
                {
                    b = _b.Conv.Coerce(b, lt.Decl!.EnumBase!, e.B!);
                    return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
                }
                if (rt.Kind == TypeKind.Enum && ConvertsToEnumBase(a, lt, rt))
                {
                    a = _b.Conv.Coerce(a, rt.Decl!.EnumBase!, e.A!);
                    return Done(e, mark, x, y, a, b, rt, null, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Delegate && rt.Kind == TypeKind.Delegate)
                {
                    _b.Unsupported("DelegateCombine", e);
                    return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
                }
                return Arithmetic(e, mark, x, y, origin, afterA, afterB);
            case "-":
                if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum)
                {
                    // E - E is the difference in the base type; two different enum types have no subtraction
                    if (!TypeSym.Same(lt, rt)) Error("CS0019", "Operator '-' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                    return Done(e, mark, x, y, a, b, lt.Decl!.EnumBase!, null, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(b, rt, lt))
                {
                    b = _b.Conv.Coerce(b, lt.Decl!.EnumBase!, e.B!);
                    return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
                }
                return Arithmetic(e, mark, x, y, origin, afterA, afterB);
            case "*":
            case "/":
            case "%":
                return Arithmetic(e, mark, x, y, origin, afterA, afterB);
            case "<<":
            case ">>":
                {
                    var pl = Promote(lt);
                    if ((lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) && TryLifted(e, a, b, false)) return Done(e, mark, x, y, _x, _y, _liftedType, null, null, origin, afterA, afterB);
                    if (pl == null || pl.Kind == TypeKind.Float || Promote(rt) == null || Promote(rt)!.Kind != TypeKind.Int)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, mark, x, y, a, b, TypeSym.ErrorType, null, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pl, e.A!);
                    b = _b.Conv.Coerce(b, TypeSym.IntType, e.B!);
                    return Done(e, mark, x, y, a, b, pl, null, Constants.FoldInt(_b, e, a.Const, b.Const, pl), origin, afterA, afterB);
                }
            case "&":
            case "|":
            case "^":
                if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool)
                {
                    // Non-short-circuit bool & | ^ are not mapped to the VM / C (and / or short-circuit)
                    Error("TCS1001", "unsupported syntax: expression: " + (op == "&" ? "BitwiseAndExpression" : op == "|" ? "BitwiseOrExpression" : "ExclusiveOrExpression"), e);
                    return Done(e, mark, x, y, a, b, TypeSym.BoolType, null, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt)) return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
                if (lt.Kind == TypeKind.Enum && b.Const != null && rt.IsIntegral) return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
                {
                    var pt = BinaryPromoteOperands(a, b, lt, rt);
                    if (pt == null && TryLifted(e, a, b, false)) return Done(e, mark, x, y, _x, _y, _liftedType, null, null, origin, afterA, afterB);
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, mark, x, y, a, b, TypeSym.ErrorType, null, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pt, e.A!);
                    b = _b.Conv.Coerce(b, pt, e.B!);
                    return Done(e, mark, x, y, a, b, pt, null, Constants.FoldInt(_b, e, a.Const, b.Const, pt), origin, afterA, afterB);
                }
            case "==":
            case "!=":
                return Equality(e, mark, x, y, origin, afterA, afterB);
            case "<":
            case ">":
            case "<=":
            case ">=":
                {
                    if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt)) return Done(e, mark, x, y, a, b, TypeSym.BoolType, null, null, origin, afterA, afterB);
                    var pt = BinaryPromoteOperands(a, b, lt, rt);
                    if (pt == null)
                    {
                        if (TryLifted(e, a, b, true)) return Done(e, mark, x, y, _x, _y, _liftedType, null, null, origin, afterA, afterB);
                        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) _b.Unsupported("lifted comparison", e);
                        else Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, mark, x, y, a, b, TypeSym.BoolType, null, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pt, e.A!);
                    b = _b.Conv.Coerce(b, pt, e.B!);
                    return Done(e, mark, x, y, a, b, TypeSym.BoolType, null, Constants.FoldCompare(op, a.Const, b.Const), origin, afterA, afterB);
                }
        }
        Error("CS0019", "Operator '" + op + "' cannot be applied", e);
        return Done(e, mark, x, y, a, b, TypeSym.ErrorType, null, null, origin, afterA, afterB);
    }

    // The operator is decided: x and y are the operands as written, and a and b the operands converted to what the operator takes.
    // afterA and afterB are how many temporaries the body had when each operand was bound
    private Operand Done(Node e, int mark, Operand x, Operand y, Operand a, Operand b, TypeSym type, Symbol? sym, ConstValue? c, IlPos origin, int afterA, int afterB)
    {
        if (_b.Checks.Checking(e)) _b.Checks.Binary(e, mark, x, y, a, b, type, sym);
        return new Operand(BinaryNode(e, a, b, type, sym, c, origin, afterA, afterB), type, c);
    }

    // Enum + and - take the underlying type U (E + U, U + E, E - U), so the integer operand must convert implicitly to U (a constant must fit in U).
    // The tcs relaxation that converts between enums and integers is for assignment, so an enum operand never matches U here (E + E and E + F are CS0019 as in C#).
    private bool ConvertsToEnumBase(Operand operand, TypeSym operandType, TypeSym enumType)
    {
        return operandType.IsIntegral && _b.Conv.ImplicitKind(operand.Const, operandType, enumType.Decl!.EnumBase!) >= 0;
    }

    // A constant int converts to uint if the value fits (C# implicit constant conversion; `h * 16777619` is a uint operation)
    private static TypeSym? BinaryPromoteOperands(Operand a, Operand b, TypeSym ta, TypeSym tb)
    {
        if (ta.Kind == TypeKind.UInt && IsNonNegativeIntConst(b, tb)) return TypeSym.UIntType;
        if (tb.Kind == TypeKind.UInt && IsNonNegativeIntConst(a, ta)) return TypeSym.UIntType;
        return BinaryPromote(ta, tb);
    }

    private static bool IsNonNegativeIntConst(Operand e, TypeSym t)
    {
        return t.Kind == TypeKind.Int && e.Const != null && e.Const.Kind == ConstKind.Int && e.Const.I >= 0;
    }

    private static TypeSym? BinaryPromote(TypeSym a, TypeSym b)
    {
        var pa = Promote(a);
        var pb = Promote(b);
        if (pa == null || pb == null) return null;
        if (pa.Kind == TypeKind.Double || pb.Kind == TypeKind.Double) return TypeSym.DoubleType;
        if (pa.Kind == TypeKind.Float || pb.Kind == TypeKind.Float) return TypeSym.FloatType;
        if (pa.Kind == TypeKind.Long || pb.Kind == TypeKind.Long) return TypeSym.LongType;
        if (pa.Kind == TypeKind.UInt && pb.Kind == TypeKind.UInt) return TypeSym.UIntType;
        if (pa.Kind == TypeKind.UInt || pb.Kind == TypeKind.UInt) return TypeSym.LongType;
        return TypeSym.IntType;
    }

    // What TryLifted gave: the operands converted, and the type of the operation
    private Operand _x;
    private Operand _y;
    private TypeSym _liftedType = TypeSym.ErrorType;

    // Operators with T? operands (lifted operators; null if either side is null)
    private bool TryLifted(Node e, Operand a, Operand b, bool comparison)
    {
        var lt = a.Type;
        var rt = b.Type;
        if (lt.Kind != TypeKind.Nullable && rt.Kind != TypeKind.Nullable) return false;
        var li = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        var ri = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null) return false;
        TypeSym? pt;
        if (li.Kind == TypeKind.Bool && ri.Kind == TypeKind.Bool && (e.Text == "&" || e.Text == "|" || e.Text == "^")) pt = TypeSym.BoolType;
        else if ((e.Text == "<<" || e.Text == ">>") && Promote(li) != null) pt = Promote(li);
        else pt = BinaryPromote(li, ri);
        if (pt == null) return false;
        var npt = TypeSym.NullableOf(pt);
        _x = _b.Conv.Coerce(a, npt, e.A!);
        _y = _b.Conv.Coerce(b, e.Text == ">>" || e.Text == "<<" ? TypeSym.NullableOf(TypeSym.IntType) : npt, e.B!);
        _liftedType = comparison ? TypeSym.BoolType : npt;
        return true;
    }

    private Operand Arithmetic(Node e, int mark, Operand a, Operand b, IlPos origin, int afterA, int afterB)
    {
        var x = a;
        var y = b;
        var lt = a.Type;
        var rt = b.Type;
        var pt = BinaryPromoteOperands(a, b, lt, rt);
        if (pt == null)
        {
            if (TryLifted(e, a, b, false)) return Done(e, mark, x, y, _x, _y, _liftedType, null, null, origin, afterA, afterB);
            if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) _b.Unsupported("lifted arithmetic", e);
            else Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
            return Done(e, mark, x, y, a, b, TypeSym.ErrorType, null, null, origin, afterA, afterB);
        }
        a = _b.Conv.Coerce(a, pt, e.A!);
        b = _b.Conv.Coerce(b, pt, e.B!);
        var c = pt.Kind == TypeKind.Float ? Constants.FoldFloat(e.Text, a.Const, b.Const) : Constants.FoldInt(_b, e, a.Const, b.Const, pt);
        return Done(e, mark, x, y, a, b, pt, null, c, origin, afterA, afterB);
    }

    private Operand Equality(Node e, int mark, Operand a, Operand b, IlPos origin, int afterA, int afterB)
    {
        var x = a;
        var y = b;
        var lt = a.Type;
        var rt = b.Type;
        var type = TypeSym.BoolType;
        // Comparison with null
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null)
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            if (!other.IsNullable && other.Kind != TypeKind.Null && other.Kind != TypeKind.TypeParam)
            {
                // int == null is always false (C# warns)
                if (other.Kind == TypeKind.Struct) Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + other.Display() + "' and '<null>'", e);
            }
            return Done(e, mark, x, y, a, b, type, null, null, origin, afterA, afterB);
        }
        var pt = BinaryPromoteOperands(a, b, lt, rt);
        if (pt != null)
        {
            a = _b.Conv.Coerce(a, pt, e.A!);
            b = _b.Conv.Coerce(b, pt, e.B!);
            return Done(e, mark, x, y, a, b, type, null, Constants.FoldCompare(e.Text, a.Const, b.Const), origin, afterA, afterB);
        }
        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable)
        {
            var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
            var innerR = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
            if (TypeSym.Same(inner, innerR) || BinaryPromote(inner, innerR) != null)
            {
                var pp = BinaryPromote(inner, innerR);
                if (pp != null && !(TypeSym.Same(inner, pp) && TypeSym.Same(innerR, pp)))
                {
                    // int? == float? etc. use a common type with both sides lifted
                    a = _b.Conv.Coerce(a, TypeSym.NullableOf(pp), e.A!);
                    b = _b.Conv.Coerce(b, TypeSym.NullableOf(pp), e.B!);
                }
                return Done(e, mark, x, y, a, b, type, null, null, origin, afterA, afterB);
            }
        }
        if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool || lt.Kind == TypeKind.String && rt.Kind == TypeKind.String)
        {
            ConstValue? c = null;
            if (a.Const != null && b.Const != null)
            {
                bool eq = a.Const.Kind == ConstKind.Bool ? a.Const.B == b.Const.B : a.Const.S == b.Const.S;
                c = ConstValue.OfBool(e.Text == "==" ? eq : !eq);
            }
            return Done(e, mark, x, y, a, b, type, null, c, origin, afterA, afterB);
        }
        if (lt.Kind == TypeKind.Tuple || rt.Kind == TypeKind.Tuple)
        {
            Error("TCS1001", "unsupported syntax: TupleEquality", e);
            return Done(e, mark, x, y, a, b, type, null, null, origin, afterA, afterB);
        }
        // Value equality of record structs
        if (lt.Kind == TypeKind.Struct && TypeSym.Same(lt, rt) && lt.Decl != null && lt.Decl.IsRecord) return Done(e, mark, x, y, a, b, type, null, null, origin, afterA, afterB);
        if (lt.Kind == TypeKind.Enum && TypeSym.Same(lt, rt))
        {
            ConstValue? c = null;
            if (a.Const != null && b.Const != null)
            {
                bool eq = a.Const.I == b.Const.I;
                c = ConstValue.OfBool(e.Text == "==" ? eq : !eq);
            }
            return Done(e, mark, x, y, a, b, type, null, c, origin, afterA, afterB);
        }
        bool ok = false;
        if (lt.Kind == TypeKind.Enum && b.Const != null && b.Const.Kind == ConstKind.Int && b.Const.I == 0) ok = true;
        // tcs relaxation: == / != between enums and integers
        else if (lt.Kind == TypeKind.Enum && rt.IsIntegral && rt.Kind != TypeKind.Char || rt.Kind == TypeKind.Enum && lt.IsIntegral && lt.Kind != TypeKind.Char) ok = true;
        // Reference comparison
        else if (lt.IsReferenceLike && rt.IsReferenceLike)
        {
            if (lt.Kind == TypeKind.Struct || rt.Kind == TypeKind.Struct)
            {
                Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                ok = true;
            }
            else if (TypeSym.Same(lt, rt) || _b.Conv.IsImplicitlyConvertible(lt, rt) || _b.Conv.IsImplicitlyConvertible(rt, lt)) ok = true;
            else if (lt.Kind == TypeKind.Interface || rt.Kind == TypeKind.Interface) ok = true;
        }
        // Between type arguments known to be reference types (where T : class), it is a reference comparison
        if (!ok && lt.Kind == TypeKind.TypeParam && TypeSym.Same(lt, rt) && _b.Conv.IsReferenceTypeParam(lt)) ok = true;
        if (!ok) Error("CS0019", "Operator '" + e.Text + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
        return Done(e, mark, x, y, a, b, type, null, null, origin, afterA, afterB);
    }

    private Operand Coalesce(Node e, TypeSym? expected, int mark, IlPos origin)
    {
        var a = _b.Exprs.Bind(e.A!, null);
        int afterA = _b.Temps.Count;
        var x = a;
        var lt = a.Type;
        Operand b;
        if (lt.IsError)
        {
            b = _b.Exprs.Bind(e.B!, expected);
            return Done(e, mark, x, b, a, b, TypeSym.ErrorType, null, null, origin, afterA, _b.Temps.Count);
        }
        if (!lt.IsNullable)
        {
            Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "'", e);
            b = _b.Exprs.Bind(e.B!, null);
            return Done(e, mark, x, b, a, b, lt, null, null, origin, afterA, _b.Temps.Count);
        }
        var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        b = _b.Exprs.Bind(e.B!, inner);
        int afterB = _b.Temps.Count;
        var y = b;
        var rt = b.Type;
        if (lt.Kind == TypeKind.Nullable)
        {
            if (rt.Kind == TypeKind.Nullable && TypeSym.Same(rt, lt)) return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
            if (_b.Conv.ImplicitKind(b.Const, rt, inner) < 0 && _b.Conv.IsImplicitlyConvertible(inner, rt))
            {
                // byte? ?? int: the result has the right-hand type
                a = _b.Conv.Coerce(a, rt.Kind == TypeKind.Nullable ? rt : TypeSym.NullableOf(rt), e.A!);
                return Done(e, mark, x, y, a, b, rt, null, null, origin, afterA, afterB);
            }
            b = _b.Conv.Coerce(b, inner, e.B!);
            return Done(e, mark, x, y, a, b, inner, null, null, origin, afterA, afterB);
        }
        if (_b.Conv.IsImplicitlyConvertible(rt, lt) || rt.Kind == TypeKind.Lambda || rt.Kind == TypeKind.MethodGroup)
        {
            b = _b.Conv.Coerce(b, lt, e.B!);
            return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
        }
        if (_b.Conv.IsImplicitlyConvertible(lt, rt))
        {
            a = _b.Conv.Coerce(a, rt, e.A!);
            return Done(e, mark, x, y, a, b, rt, null, null, origin, afterA, afterB);
        }
        Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
        return Done(e, mark, x, y, a, b, lt, null, null, origin, afterA, afterB);
    }

    // The node of a binary operator on the operands a and b, converted to what the operator takes: the operator is the one the table has for their types
    private BoundExpr BinaryNode(Node bin, Operand a, Operand b, TypeSym type, Symbol? sym, ConstValue? c, IlPos origin, int afterA, int afterB)
    {
        var lt = a.Type;
        var rt = b.Type;
        if (sym != null && sym.Builtin == "")
        {
            var operands = new List<Operand>();
            operands.Add(a);
            operands.Add(b);
            var nodes = new List<Node>();
            nodes.Add(bin.A!);
            nodes.Add(bin.B!);
            return UserOperator(sym, nodes, operands, type, origin);
        }
        // A bool the binder folded (a comparison of constants, && and || of constants) is its value: what is reachable is decided from it
        if (c != null && c.Kind == ConstKind.Bool && type.Kind == TypeKind.Bool) return new BoundLiteral(c, type, origin);
        // A constant integer remainder is the value the binder folded: C# folds int.MinValue % -1 to 0, while the remainder at run time faults on it (il-spec §5)
        if (bin.Text == "%" && c != null && c.Kind == ConstKind.Int && type.Kind == TypeKind.Int) return new BoundLiteral(c, type, origin);
        bool equality = bin.Text == "==" || bin.Text == "!=";
        // `x == null`: the literal has the type of the other operand
        if (equality && (lt.Kind == TypeKind.Null) != (rt.Kind == TypeKind.Null))
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            bool never = IsInteger(other) || IsFloat(other) || other.Kind == TypeKind.Bool || other.Kind == TypeKind.Enum;
            if (!IsReference(other) && !IsNullable(other) && !never) return No("operator " + bin.Text + " on " + other.Name + " and null", type, origin);
            var value = lt.Kind == TypeKind.Null ? _b.Val(b, bin.B!) : _b.Val(a, bin.A!);
            // A value that is never null is compared as the `T?` that has it with none: the value is still evaluated
            if (never)
            {
                var maybe = TypeSym.NullableOf(other);
                if (!SameType(value.Type, other) || !IsPlain(maybe)) return No("operator " + bin.Text + " on " + value.Type.Name + " and null", type, origin);
                BoundExpr held = new BoundConversion(BoundConversionKind.ToNullable, value, maybe, origin);
                BoundExpr absent = new BoundLiteral(new ConstValue(ConstKind.Null), maybe, origin);
                var same = bin.Text == "==" ? BoundBinaryOp.IntEq : BoundBinaryOp.IntNe;
                return lt.Kind == TypeKind.Null ? new BoundLifted(same, absent, held, type, origin) : new BoundLifted(same, held, absent, type, origin);
            }
            // A `T?` is not null when it has a value
            if (IsNullable(other))
            {
                if (!SameType(value.Type, other)) return No("operator " + bin.Text + " on " + value.Type.Name + " and null", type, origin);
                BoundExpr has = new BoundUnary(BoundUnaryOp.HasValue, value, type, origin);
                return bin.Text == "!=" ? has : new BoundUnary(BoundUnaryOp.BoolNot, has, type, origin);
            }
            BoundExpr none = new BoundLiteral(new ConstValue(ConstKind.Null), other, origin);
            var nullOp = other.Kind == TypeKind.String ? (bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe) : (bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe);
            return lt.Kind == TypeKind.Null ? new BoundBinary(nullOp, none, value, type, origin) : new BoundBinary(nullOp, value, none, type, origin);
        }
        if (bin.Text == "+" && type.Kind == TypeKind.String)
        {
            // Each operand is evaluated, and then made a string, before the next one
            int beforeText = _b.Temps.Count;
            var first = _b.Conv.Text(a, bin.A!, origin, "operator + on string and ");
            _b.SwapTemps(afterA, beforeText, _b.Temps.Count);
            var second = _b.Conv.Text(b, bin.B!, origin, "operator + on string and ");
            return new BoundBinary(BoundBinaryOp.StringConcat, first, second, type, origin);
        }
        if (!IsPlain(type) || !IsPlain(lt) || !IsPlain(rt)) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
        if (bin.Text == "??")
        {
            // On a `T?` the value is the T it has, or the right operand (a T, or a `T?` when the result is one)
            bool held = IsNullable(lt);
            if (!held && (!IsReference(lt) || !SameType(lt, rt) || !SameType(type, lt))) return No("operator ?? on " + lt.Name + " and " + rt.Name, type, origin);
            if (held && !SameType(type, rt) || held && !SameType(rt, lt) && !SameType(rt, lt.Elem)) return No("operator ?? on " + lt.Name + " and " + rt.Name, type, origin);
            var first = _b.Val(a, bin.A!);
            var second = _b.Val(b, bin.B!);
            if (!SameType(first.Type, lt) || !SameType(second.Type, rt)) return No("operator ?? on " + first.Type.Name + " and " + second.Type.Name, type, origin);
            return new BoundBinary(BoundBinaryOp.Coalesce, first, second, type, origin);
        }
        if (IsNullable(lt) || IsNullable(rt)) return Lifted(bin, a, b, type, origin);
        BoundBinaryOp op;
        if (lt.Kind == TypeKind.Enum || rt.Kind == TypeKind.Enum)
        {
            // An enum is its number: the operators are the ones of ints, between two values of one enum, or of an enum and an integer
            if (!(lt.Kind == TypeKind.Enum || IsInteger(lt)) || !(rt.Kind == TypeKind.Enum || IsInteger(rt))) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
            if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum && !SameType(lt, rt)) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
            if (equality) op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
            else if (!OperatorOf(bin.Text, TypeKind.Int, out op)) return No("operator " + bin.Text + " on " + lt.Name, type, origin);
            if (op == BoundBinaryOp.IntMul || op == BoundBinaryOp.IntDiv || op == BoundBinaryOp.IntRem || op == BoundBinaryOp.IntShl || op == BoundBinaryOp.IntShr) return No("operator " + bin.Text + " on " + lt.Name, type, origin);
            if (IlTypes.IsUIntEnum(lt) || IlTypes.IsUIntEnum(rt)) op = Unsigned(op);
        }
        else if (equality && (IsObject(lt) || lt.Kind == TypeKind.Object || lt.Kind == TypeKind.TypeParam) && (IsObject(rt) || rt.Kind == TypeKind.Object || rt.Kind == TypeKind.TypeParam))
        {
            // Two records of one class are compared by their members
            if (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord && SameType(lt, rt)) op = bin.Text == "==" ? BoundBinaryOp.RecordEq : BoundBinaryOp.RecordNe;
            // An object of a class and one of an interface, or of object, are compared by identity. A record on either side of two types is compared by the IL as records are
            else if (!SameType(lt, rt) && (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord || rt.Kind == TypeKind.Class && rt.Decl!.IsRecord)) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
            else op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // A function value is compared only with null (a null that has its type: `f == default`)
        else if (equality && IsFunction(lt) && IsFunction(rt))
        {
            var f = _b.Val(a, bin.A!);
            var g = _b.Val(b, bin.B!);
            bool none = f is BoundLiteral fl && fl.Value.Kind == ConstKind.Null || g is BoundLiteral gl && gl.Value.Kind == ConstKind.Null;
            if (!none) return No("operator " + bin.Text + " on " + lt.Name, type, origin);
            return new BoundBinary(bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe, f, g, type, origin);
        }
        // A shift counts by an int, whatever integer it shifts
        else if ((bin.Text == "<<" || bin.Text == ">>") && (lt.Kind == TypeKind.Int || lt.Kind == TypeKind.UInt) && IsInteger(rt)) op = bin.Text == "<<" ? BoundBinaryOp.IntShl : BoundBinaryOp.IntShr;
        else if (lt.Kind != rt.Kind && !(IsFloat(lt) && IsFloat(rt))) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
        // Two collections of one type, and two Randoms, are the same when they are the same object
        else if (equality && (IsCollection(lt) || lt.Kind == TypeKind.Random))
        {
            if (!SameType(lt, rt)) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
            op = bin.Text == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // Two values of one record struct are compared by their members
        else if (equality && IsStruct(lt) && lt.Kind == TypeKind.Struct && lt.Decl!.IsRecord)
        {
            if (!SameType(lt, rt)) return No("operator " + bin.Text + " on " + lt.Name + " and " + rt.Name, type, origin);
            op = bin.Text == "==" ? BoundBinaryOp.ValueEq : BoundBinaryOp.ValueNe;
        }
        else if (equality && lt.Kind == TypeKind.String) op = bin.Text == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe;
        else if (!OperatorOf(bin.Text, lt.Kind, out op)) return No("operator " + bin.Text + " on " + lt.Name, type, origin);
        if (_b.CheckedOps && type.Kind == TypeKind.Int) op = Checked(op);
        return new BoundBinary(op, _b.Val(a, bin.A!), _b.Val(b, bin.B!), type, origin);
    }

    // + - * in a checked context
    private static BoundBinaryOp Checked(BoundBinaryOp op)
    {
        if (op == BoundBinaryOp.IntAdd) return BoundBinaryOp.IntAddChecked;
        if (op == BoundBinaryOp.IntSub) return BoundBinaryOp.IntSubChecked;
        if (op == BoundBinaryOp.IntMul) return BoundBinaryOp.IntMulChecked;
        return op;
    }

    // The order of the numbers of a uint enum
    private static BoundBinaryOp Unsigned(BoundBinaryOp op)
    {
        if (op == BoundBinaryOp.IntLt) return BoundBinaryOp.UIntLt;
        if (op == BoundBinaryOp.IntLe) return BoundBinaryOp.UIntLe;
        if (op == BoundBinaryOp.IntGt) return BoundBinaryOp.UIntGt;
        if (op == BoundBinaryOp.IntGe) return BoundBinaryOp.UIntGe;
        return op;
    }

    // An operator on operands of which one is a `T?`: the operator of T on two `T?` (a T operand is the `T?` that has it)
    private BoundExpr Lifted(Node bin, Operand a, Operand b, TypeSym type, IlPos origin)
    {
        var lt = a.Type;
        var rt = b.Type;
        string what = "operator " + bin.Text + " on " + lt.Name + " and " + rt.Name;
        var held = IlTypes.UnwrapNullable(IsNullable(lt) ? lt : rt);
        bool comparison = bin.Text == "==" || bin.Text == "!=" || bin.Text == "<" || bin.Text == "<=" || bin.Text == ">" || bin.Text == ">=";
        if (!SameType(IlTypes.UnwrapNullable(lt), IlTypes.UnwrapNullable(rt)) && !(held.Kind == TypeKind.Enum && (IsInteger(IlTypes.UnwrapNullable(lt)) || IsInteger(IlTypes.UnwrapNullable(rt))))) return No(what, type, origin);
        BoundBinaryOp op;
        if (held.Kind == TypeKind.Bool && bin.Text == "&") op = BoundBinaryOp.TriAnd;
        else if (held.Kind == TypeKind.Bool && bin.Text == "|") op = BoundBinaryOp.TriOr;
        // ^ on two `bool?` is the lifted ^ of the bits
        else if (held.Kind == TypeKind.Bool && bin.Text == "^") op = BoundBinaryOp.IntXor;
        else if (held.Kind == TypeKind.Enum && (bin.Text == "==" || bin.Text == "!=")) op = bin.Text == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
        else if (!OperatorOf(bin.Text, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op) || op == BoundBinaryOp.BoolAnd || op == BoundBinaryOp.BoolOr) return No(what, type, origin);
        if (comparison ? type.Kind != TypeKind.Bool : !IsNullable(type)) return No(what, type, origin);
        var l = _b.Val(a, bin.A!);
        var r = _b.Val(b, bin.B!);
        if (!IsNullable(l.Type)) l = new BoundConversion(BoundConversionKind.ToNullable, l, TypeSym.NullableOf(l.Type), origin);
        if (!IsNullable(r.Type)) r = new BoundConversion(BoundConversionKind.ToNullable, r, TypeSym.NullableOf(r.Type), origin);
        return new BoundLifted(op, l, r, type, origin);
    }

    // An operator the program declares (+ - * / % and the negation) is a call of its method with the operands as arguments
    private BoundExpr UserOperator(Symbol op, List<Node> nodes, List<Operand> operands, TypeSym type, IlPos origin)
    {
        if (op.Kind == SymKind.Method && op.Owner != null && op.Owner.IsRef && op.Decl != null) return HostOperator(op.Decl.Text, nodes, operands, type, origin);
        if (op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || IlNames.OperatorName(op.Decl, op) == null || op.Params == null || op.Params.Count != operands.Count)
            return No("user operator", type, origin);
        if (!IsPlain(type)) return No("user operator of type " + type.Name, type, origin);
        // The type arguments of the generic type that declares an operator: those of the operand of that type, or inside the type its own type parameters
        List<TypeSym>? ownerArgs = null;
        if (op.Owner.TypeParams.Count > 0)
        {
            ownerArgs = op.Owner.SelfType().Args;
            foreach (var o in operands)
            {
                var t = IlTypes.UnwrapNullable(o.Type);
                if (t.Decl == op.Owner && t.Args != null)
                {
                    ownerArgs = t.Args;
                    break;
                }
            }
        }
        var args = new List<BoundExpr>();
        for (int i = 0; i < operands.Count; i++)
        {
            var value = _b.Val(operands[i], nodes[i]);
            var expected = op.Params[i].Type.Subst(ownerArgs, null);
            if (!SameType(value.Type, expected)) return No("user operator on " + value.Type.Name + " for " + expected.Name, type, origin);
            args.Add(value);
        }
        return new BoundCall(null, op, args, ownerArgs, null, type, origin);
    }

    // An operator of a type of the host: the host computes it
    private BoundExpr HostOperator(string op, List<Node> nodes, List<Operand> operands, TypeSym type, IlPos origin)
    {
        bool known = operands.Count == 1 ? op == "-" : op == "+" || op == "-" || op == "*" || op == "/" || op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=";
        if (!known || !IsPlain(type)) return No("operator " + op + " of a host type", type, origin);
        var values = new List<BoundExpr>();
        for (int i = 0; i < operands.Count; i++) values.Add(_b.Val(operands[i], nodes[i]));
        return new BoundHostOperator(op, values, type, origin);
    }

    // The table of built-in binary operators. A uint has the operators of an int (the IL runs both as one integer), and a double those of a float
    public static bool OperatorOf(string text, TypeKind operand, out BoundBinaryOp op)
    {
        op = BoundBinaryOp.IntAdd;
        if (operand == TypeKind.Int || operand == TypeKind.UInt)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.IntAdd; return true;
                case "-": op = BoundBinaryOp.IntSub; return true;
                case "*": op = BoundBinaryOp.IntMul; return true;
                case "/": op = BoundBinaryOp.IntDiv; return true;
                case "%": op = BoundBinaryOp.IntRem; return true;
                case "==": op = BoundBinaryOp.IntEq; return true;
                case "!=": op = BoundBinaryOp.IntNe; return true;
                case "<": op = BoundBinaryOp.IntLt; return true;
                case "<=": op = BoundBinaryOp.IntLe; return true;
                case ">": op = BoundBinaryOp.IntGt; return true;
                case ">=": op = BoundBinaryOp.IntGe; return true;
                case "&": op = BoundBinaryOp.IntAnd; return true;
                case "|": op = BoundBinaryOp.IntOr; return true;
                case "^": op = BoundBinaryOp.IntXor; return true;
                case "<<": op = BoundBinaryOp.IntShl; return true;
                case ">>": op = BoundBinaryOp.IntShr; return true;
            }
        }
        // A char, a byte and a short compare as the integers they are
        if (operand == TypeKind.Char || operand == TypeKind.Byte || operand == TypeKind.Short)
        {
            switch (text)
            {
                case "==": op = BoundBinaryOp.IntEq; return true;
                case "!=": op = BoundBinaryOp.IntNe; return true;
                case "<": op = BoundBinaryOp.IntLt; return true;
                case "<=": op = BoundBinaryOp.IntLe; return true;
                case ">": op = BoundBinaryOp.IntGt; return true;
                case ">=": op = BoundBinaryOp.IntGe; return true;
            }
        }
        if (operand == TypeKind.Float || operand == TypeKind.Double)
        {
            switch (text)
            {
                case "+": op = BoundBinaryOp.FloatAdd; return true;
                case "-": op = BoundBinaryOp.FloatSub; return true;
                case "*": op = BoundBinaryOp.FloatMul; return true;
                case "/": op = BoundBinaryOp.FloatDiv; return true;
                case "%": op = BoundBinaryOp.FloatRem; return true;
                case "==": op = BoundBinaryOp.FloatEq; return true;
                case "!=": op = BoundBinaryOp.FloatNe; return true;
                case "<": op = BoundBinaryOp.FloatLt; return true;
                case "<=": op = BoundBinaryOp.FloatLe; return true;
                case ">": op = BoundBinaryOp.FloatGt; return true;
                case ">=": op = BoundBinaryOp.FloatGe; return true;
            }
        }
        if (operand == TypeKind.Bool)
        {
            switch (text)
            {
                case "==": op = BoundBinaryOp.BoolEq; return true;
                case "!=": op = BoundBinaryOp.BoolNe; return true;
                case "&&": op = BoundBinaryOp.BoolAnd; return true;
                case "||": op = BoundBinaryOp.BoolOr; return true;
            }
        }
        return false;
    }

    // ---- Assignment ----

    public Operand Assign(Node e, int mark)
    {
        var origin = BinderState.Origin(e);
        string op = e.Text;
        var targetNode = e.A!;
        // `_! = expr` is not a discard but an assignment to the name `_`, as in C#
        if (op == "=" && targetNode.Kind == NodeKind.Name && targetNode.Text == "_" && !targetNode.NullForgiving && _b.LookupLocal("_", null) == null)
        {
            // `_ = value`: the value is evaluated and dropped
            var dropped = _b.Exprs.Bind(e.B!, null);
            if (_b.Checks.Checking(e)) _b.Checks.Assign(e, mark, dropped.Type, null, null, dropped.Type);
            var value = _b.Val(dropped, e.B!);
            return new Operand(new BoundAssign(new BoundDiscard(value.Type, origin), value, value.Type, origin), dropped.Type, null);
        }
        var target = _b.Lvalues.Target(targetNode);
        // C# does not allow the null-forgiving `!` on the target of an assignment (it does on ++ / -- and out arguments)
        var forgiven = targetNode.NullForgivingNode();
        if (forgiven != null) Error("CS8598", "The suppression operator is not allowed in this context", forgiven);
        var tt = target.Type;
        if (op == "=")
        {
            if (targetNode.Kind == NodeKind.Member && targetNode.Value == 1) Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", targetNode);
            TypeSym? written = null;
            Operand value;
            if (e.B!.Kind == NodeKind.ArrayInit) value = _b.News.ArrayInitializer(e.B, tt);
            else
            {
                var raw = _b.Exprs.Bind(e.B, tt);
                written = raw.Type;
                value = _b.Conv.Coerce(raw, tt, e.B);
            }
            var place = _b.Lvalues.Place(target, targetNode);
            if (_b.Checks.Checking(e)) _b.Checks.Assign(e, mark, tt, place is BoundElement element ? element.Recv.Type : null, written, tt);
            var t = place.Type;
            var given = _b.Val(value, e.B);
            if (!SameType(given.Type, t)) return new Operand(No("assignment of " + given.Type.Name + " to " + t.Name, tt, origin), tt, null);
            return new Operand(new BoundAssign(place, given, t, origin), tt, null);
        }
        if (op == "??=")
        {
            if (!tt.IsNullable && !tt.IsError) Error("CS0019", "Operator '??=' cannot be applied to operand of type '" + tt.Display() + "'", e);
            var inner = tt.Kind == TypeKind.Nullable ? tt.Elem : tt;
            var fallback = _b.Exprs.Bind(e.B!, inner);
            // The value of a ??= b (b also T?) is T?
            var type = tt.Kind == TypeKind.Nullable && fallback.Type.Kind == TypeKind.Nullable ? tt : inner;
            fallback = _b.Conv.Coerce(fallback, type, e.B!);
            if (_b.Checks.Checking(e)) _b.Checks.Assign(e, mark, tt, null, null, type);
            return new Operand(CoalesceAssign(e, target, fallback, type, origin), type, null);
        }
        // Compound assignment: a op= b is a = (T)(a op b)
        string bop = op.Replace("=", "");
        var b = _b.Exprs.Bind(e.B!, null);
        var rt = b.Type;
        Symbol? sym = null;
        _compounded = b;
        if (!(tt.IsError || rt.IsError)) sym = Compound(e, bop, target, tt, b, rt);
        b = _compounded;
        if (_b.Checks.Checking(e)) _b.Checks.Assign(e, mark, tt, null, null, tt);
        return new Operand(CompoundNode(e, target, b, sym, origin), tt, null);
    }

    // The operand of the compound assignment e, converted to what its operator takes
    private Operand _compounded;

    // Decides the operator of `target bop= b` (reporting when there is none), and leaves the operand converted in _compounded. Gives the operator the program declares, if it is one
    private Symbol? Compound(Node e, string bop, Operand target, TypeSym tt, Operand b, TypeSym rt)
    {
        string op = e.Text;
        _compounded = b;
        if (bop == "+" && tt.Kind == TypeKind.String)
        {
            _b.Exprs.CheckStringifiable(b.Type, e.B!);
            return null;
        }
        if ((bop == "+" || bop == "-") && tt.Kind == TypeKind.Delegate)
        {
            _b.Unsupported("DelegateCombine", e);
            return null;
        }
        if (tt.Decl != null && tt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Enum && rt.Kind != TypeKind.Interface)
        {
            var cand = _b.Overloads.UserOperator("op_" + Declarer.OperatorName(bop, 2), e.A!, target, e.B!, b, tt, rt);
            if (cand != null)
            {
                _compounded = _b.Conv.Coerce(b, cand.Params![1].Type, e.B!);
                return cand;
            }
        }
        if (tt.Kind == TypeKind.Enum)
        {
            if (bop == "&" || bop == "|" || bop == "^")
            {
                _compounded = _b.Conv.Coerce(b, tt, e.B!);
                return null;
            }
            if (bop == "+" || bop == "-")
            {
                // a op= b is a = (E)(a op b): E + U and E - U, and E - E whose result in U converts back to E
                bool nullable = rt.Kind == TypeKind.Nullable;
                var operand = nullable ? rt.Elem : rt;
                bool applies = operand.IsIntegral && _b.Conv.ImplicitKind(nullable ? null : b.Const, operand, tt.Decl!.EnumBase!) >= 0 || bop == "-" && TypeSym.Same(operand, tt);
                if (!applies) Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
                // A T? operand picks the lifted operator, and then b must convert implicitly to E, which T? does not
                else if (nullable) Error("CS0266", "Cannot implicitly convert type '" + rt.Display() + "' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
                else _compounded = _b.Conv.Coerce(b, tt.Decl!.EnumBase!, e.B!);
                return null;
            }
        }
        if (tt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool && (bop == "&" || bop == "|" || bop == "^"))
        {
            Error("TCS1001", "unsupported syntax: expression: " + (bop == "&" ? "AndAssignmentExpression" : bop == "|" ? "OrAssignmentExpression" : "ExclusiveOrAssignmentExpression"), e);
            return null;
        }
        var pt = bop == "<<" || bop == ">>" ? Promote(tt) : BinaryPromote(tt, rt);
        if ((pt == null || !tt.IsNumeric) && tt.Kind == TypeKind.Nullable)
        {
            var li = tt.Elem;
            var ri = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
            var lp = bop == "<<" || bop == ">>" ? Promote(li) : BinaryPromote(li, ri);
            if (lp != null || li.Kind == TypeKind.Bool && ri.Kind == TypeKind.Bool)
            {
                var ip = lp ?? TypeSym.BoolType;
                _compounded = _b.Conv.Coerce(b, bop == "<<" || bop == ">>" ? TypeSym.NullableOf(TypeSym.IntType) : TypeSym.NullableOf(ip), e.B!);
                return null;
            }
        }
        if (pt == null || !tt.IsNumeric)
        {
            if (tt.Kind == TypeKind.Nullable) _b.Unsupported("lifted compound assignment", e);
            else Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
            return null;
        }
        if (bop == "<<" || bop == ">>") _compounded = _b.Conv.Coerce(b, TypeSym.IntType, e.B!);
        else _compounded = _b.Conv.Coerce(b, pt, e.B!);
        if (pt.Kind == TypeKind.Float && tt.Kind != TypeKind.Float && tt.Kind != TypeKind.Double)
            Error("CS0266", "Cannot implicitly convert type 'float' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
        return null;
    }

    // `x ??= y`: y is evaluated and written only when x is null. The value of the expression is x afterwards (of a `T?`: the T it has)
    private BoundExpr CoalesceAssign(Node assign, Operand target, Operand value, TypeSym type, IlPos origin)
    {
        var place = _b.Lvalues.Place(target, assign.A!);
        var t = place.Type;
        if (!IsReference(t) && !IsNullable(t)) return No("assignment ??= on " + t.Name, type, origin);
        var fallback = _b.Val(value, assign.B!);
        if (IsNullable(t) && SameType(fallback.Type, t.Elem)) fallback = new BoundConversion(BoundConversionKind.ToNullable, fallback, t, origin);
        if (!SameType(fallback.Type, t)) return No("assignment ??= of " + fallback.Type.Name + " to " + t.Name, type, origin);
        BoundExpr whole = new BoundCompoundAssign(BoundBinaryOp.Coalesce, place, fallback, null, false, t, origin);
        if (IsNullable(t) && SameType(type, t.Elem)) whole = new BoundConversion(BoundConversionKind.FromNullable, whole, t.Elem, origin);
        return whole;
    }

    // `target op= value`: with an operator the program declares, a concatenation on a string, or the operator the table has for the numbers of the target
    private BoundExpr CompoundNode(Node assign, Operand target, Operand value, Symbol? sym, IlPos origin)
    {
        var place = _b.Lvalues.Place(target, assign.A!);
        var t = place.Type;
        var type = target.Type;
        // `x op= y` with an operator the program declares
        if (sym != null)
        {
            var op = sym;
            if (op.Builtin != "" || op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || IlNames.OperatorName(op.Decl, op) == null || op.Params == null || op.Params.Count != 2)
                return No("user operator", type, origin);
            // An operator of a generic type is the one of the type of the target
            var owned = op.Owner.TypeParams.Count > 0 ? t.Args : null;
            if (op.Owner.TypeParams.Count > 0 && (t.Decl != op.Owner || owned == null)) return No("user operator on " + t.Name, type, origin);
            if (!SameType(op.Params[0].Type.Subst(owned, null), t) || !SameType(op.Type.Subst(owned, null), t)) return No("user operator on " + t.Name, type, origin);
            var operand = _b.Val(value, assign.B!);
            var second = op.Params[1].Type.Subst(owned, null);
            if (!SameType(operand.Type, second)) return No("user operator on " + operand.Type.Name + " for " + second.Name, type, origin);
            return new BoundCompoundAssign(BoundBinaryOp.IntAdd, place, operand, op, false, t, origin);
        }
        // `s += v` on a string is a concatenation
        if (assign.Text == "+=" && t.Kind == TypeKind.String)
        {
            var added = _b.Conv.Text(value, assign.B!, origin, "operator + on string and ");
            return new BoundCompoundAssign(BoundBinaryOp.StringConcat, place, added, null, false, t, origin);
        }
        string text = "";
        switch (assign.Text)
        {
            case "+=": text = "+"; break;
            case "-=": text = "-"; break;
            case "*=": text = "*"; break;
            case "/=": text = "/"; break;
            case "%=": text = "%"; break;
            case "&=": text = "&"; break;
            case "|=": text = "|"; break;
            case "^=": text = "^"; break;
            case "<<=": text = "<<"; break;
            case ">>=": text = ">>"; break;
        }
        // The operation is the one of the numbers of the target: an integer type and an enum have those of an int, and a `T?` those of T (lifted)
        var held = IlTypes.UnwrapNullable(t);
        BoundBinaryOp found;
        var kind = IsInteger(held) || held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind;
        if (text == "" || !OperatorOf(text, kind, out found)) return No("assignment " + assign.Text + " on " + t.Name, type, origin);
        var right = _b.Val(value, assign.B!);
        var rk = IlTypes.UnwrapNullable(right.Type);
        bool fits = IsFloat(held) ? IsFloat(rk) : (IsInteger(rk) || rk.Kind == TypeKind.Enum);
        if (!fits) return No("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name, type, origin);
        if (IsNullable(t) && !IsNullable(right.Type)) right = new BoundConversion(BoundConversionKind.ToNullable, right, TypeSym.NullableOf(right.Type), origin);
        if (!IsNullable(t) && IsNullable(right.Type)) return No("assignment " + assign.Text + " of " + right.Type.Name + " to " + t.Name, type, origin);
        return new BoundCompoundAssign(found, place, right, null, false, t, origin);
    }
}
