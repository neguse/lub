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

    private void Error(string code, string message, Syntax at) => _b.Error(code, message, at);

    private BoundExpr No(string what, TypeSym type, int origin)
    {
        _b.Refuse(what);
        return new BoundBad(type, origin);
    }

    // Whether the operand type t, or a constraint of the type parameter t, declares the operator name (op_Addition) as a declaration the subset refused:
    // an operator it has no row for, or one of an interface. The operation that C# gives it has no node, and is not reported (the declaration was)
    private bool RefusedOperator(TypeSym t, string name)
    {
        var held = TypeFacts.UnwrapNullable(t);
        if (held.Decl != null) return DeclaresRefusedOperator(held.Decl, name);
        var cs = _b.Conv.ConstraintsOf(held);
        if (cs == null) return false;
        foreach (var c in cs)
        {
            if (c.Decl != null && DeclaresRefusedOperator(c.Decl, name)) return true;
        }
        return false;
    }

    private static bool DeclaresRefusedOperator(TypeDeclSym d, string name)
    {
        var ops = d.Lookup(name);
        if (ops == null) return false;
        foreach (var o in ops)
        {
            if (o.Operator != "" && (d.IsInterface || !Subset.IsDeclarableOperator(o.Operator, o.ParamCount))) return true;
        }
        return false;
    }

    // ---- Unary ----

    public Operand Unary(UnarySyntax e)
    {
        var origin = _b.Pos(e);
        string op = e.Op;
        // Semantic: no Index (`^1`). Runtime: IL has no pointers (`&x`, `*p`)
        if (op == "^" || op == "&" || op == "*")
        {
            _b.Exprs.Synthesize(e.Operand);
            return _b.RefusedValue(e, "unary '" + op + "'", op == "^" ? Reason.Semantic : Reason.Runtime);
        }
        Operand a;
        if (op == "-" && e.Operand is IntLiteralSyntax)
        {
            a = _b.Exprs.Synthesize(e.Operand);
            if (_b.Exprs.ExactMin)
            {
                // -2147483648 is the literal int.MinValue (2147483648 alone is a uint): its value is no fold of the negation
                return Unary(e, a, TypeSym.IntType, null, ConstValue.OfInt(-2147483647 - 1), origin);
            }
        }
        else a = _b.Exprs.Synthesize(e.Operand);
        var t = a.Type;
        if (t.IsError) return UnaryDone(e, a, t, null, origin);
        if (RefusedOperator(t, "op_" + TypeNames.OperatorName(op, 1))) return _b.Bad(TypeSym.ErrorType, origin);
        if (t.Kind == TypeKind.Nullable && (op == "-" || op == "!" || op == "~" || op == "+"))
        {
            // Lifted unary operators
            var inner = op == "!" ? TypeSym.BoolType : Promote(t.Elem);
            if (inner != null && (op != "!" || t.Elem.Kind == TypeKind.Bool))
            {
                a = _b.Conv.Coerce(a, _c.Interner.NullableOf(inner), e.Operand);
                return UnaryDone(e, a, _c.Interner.NullableOf(inner), null, origin);
            }
        }
        switch (op)
        {
            case "!":
                {
                    a = _b.Conv.Coerce(a, TypeSym.BoolType, e.Operand);
                    return UnaryDone(e, a, TypeSym.BoolType, null, origin);
                }
            case "-":
            case "+":
                {
                    if (t.Decl != null)
                    {
                        var op1 = _b.Overloads.UserUnaryOperator(op == "-" ? "op_UnaryNegation" : "op_UnaryPlus", op, e.Operand, a, t, e, out bool ambiguous);
                        if (op1 != null) return UnaryDone(e, a, op1.Type, op1, origin);
                        if (ambiguous) return UnaryDone(e, a, TypeSym.ErrorType, null, origin);
                    }
                    var pt = Promote(t);
                    if (pt == null)
                    {
                        Error("CS0023", "Operator '" + op + "' cannot be applied to operand of type '" + t.Display() + "'", e);
                        return UnaryDone(e, a, TypeSym.ErrorType, null, origin);
                    }
                    a = _b.Conv.Coerce(a, pt, e.Operand);
                    return UnaryDone(e, a, pt, null, origin);
                }
            case "~":
                {
                    if (t.Kind == TypeKind.Enum) return UnaryDone(e, a, t, null, origin);
                    var pt = Promote(t);
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0023", "Operator '~' cannot be applied to operand of type '" + t.Display() + "'", e);
                        return UnaryDone(e, a, TypeSym.ErrorType, null, origin);
                    }
                    a = _b.Conv.Coerce(a, pt, e.Operand);
                    return UnaryDone(e, a, pt, null, origin);
                }
        }
        Error("CS0023", "Operator '" + op + "' cannot be applied", e);
        return UnaryDone(e, a, TypeSym.ErrorType, null, origin);
    }

    // The operator is decided: a is the operand converted to what it takes, and type the type of the result. An operator the program declares has no constant value
    private Operand UnaryDone(UnarySyntax u, Operand a, TypeSym type, Symbol? sym, int origin)
    {
        return Unary(u, a, type, sym, sym == null ? Constants.Fold(u.Op, a.Const, a.Type, type, _b, u) : null, origin);
    }

    private Operand Unary(UnarySyntax u, Operand a, TypeSym type, Symbol? sym, ConstValue? c, int origin)
    {
        if (_b.Refusable) RefuseUnary(u, type, sym);
        return new Operand(UnaryNode(u, a, type, sym, c, origin), type, c);
    }

    private BoundExpr UnaryNode(UnarySyntax u, Operand a, TypeSym type, Symbol? sym, ConstValue? c, int origin)
    {
        if (sym != null && sym.Builtin == "")
        {
            var operands = new List<Operand>();
            operands.Add(a);
            var nodes = new List<ExprSyntax>();
            nodes.Add(u.Operand);
            return UserOperator(sym, nodes, operands, type, origin);
        }
        // A bool the binder folded is its value: what is reachable is decided from it
        if (c != null && c.Kind == ConstKind.Bool && type.Kind == TypeKind.Bool) return new BoundConst(c, type, origin);
        // int.MinValue is written as the negation of a literal that is not an int
        if (u.Op == "-" && c != null && c.Kind == ConstKind.Int && c.I == -2147483647 - 1 && type.Kind == TypeKind.Int) return new BoundConst(c, type, origin);
        var t = a.Type;
        if (!IsPlain(t) || !IsPlain(type)) return No("unary operand", type, origin);
        if (u.Op == "+") return _b.Val(a, u.Operand);
        var held = TypeFacts.UnwrapNullable(t);
        BoundUnaryOp op;
        if (u.Op == "-" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt)) op = _b.CheckedOps && t.Kind == TypeKind.Int ? BoundUnaryOp.IntNegChecked : BoundUnaryOp.IntNeg;
        else if (u.Op == "-" && IsFloat(held)) op = BoundUnaryOp.FloatNeg;
        else if (u.Op == "~" && (held.Kind == TypeKind.Int || held.Kind == TypeKind.UInt || held.Kind == TypeKind.Enum)) op = BoundUnaryOp.IntNot;
        else if (u.Op == "!" && held.Kind == TypeKind.Bool) op = BoundUnaryOp.BoolNot;
        else return No("operator " + u.Op + " on " + t.Name, type, origin);
        var e = _b.Val(a, u.Operand);
        if (e.Type.Canon != t.Canon) return No("operator " + u.Op + " on " + e.Type.Name, type, origin);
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

    // `x++` and `--x`: x = x + 1. The value of the postfix form is x before the write.
    // e is the PrefixSyntax or the PostfixSyntax (postfix), and text its operator
    public Operand Step(ExprSyntax e, string text, ExprSyntax operand, bool postfix)
    {
        var origin = _b.Pos(e);
        var target = _b.Lvalues.Target(operand);
        var t = target.Type;
        if (RefusedOperator(t, "op_" + TypeNames.OperatorName(text, 1))) return _b.Bad(t, origin);
        if (!t.IsError && !(t.IsNumeric || t.Kind == TypeKind.Enum) && !(t.Kind == TypeKind.Nullable && t.Elem.IsNumeric))
            Error("CS0023", "Operator '" + text + "' cannot be applied to operand of type '" + t.Display() + "'", e);
        if (_b.Refusable) RefuseStep(e, t);
        var place = _b.Lvalues.Place(target, operand);
        var pt = place.Type;
        bool up = text == "++";
        var held = TypeFacts.UnwrapNullable(pt);
        BoundExpr one;
        BoundBinaryOp op;
        if (IsInteger(held) || held.Kind == TypeKind.Enum)
        {
            one = new BoundConst(ConstValue.OfInt(1), TypeSym.IntType, origin);
            op = up ? BoundBinaryOp.IntAdd : BoundBinaryOp.IntSub;
        }
        else if (IsFloat(held))
        {
            one = new BoundConst(ConstValue.OfFloat(1f), TypeSym.FloatType, origin);
            op = up ? BoundBinaryOp.FloatAdd : BoundBinaryOp.FloatSub;
        }
        else return new Operand(No("step on " + pt.Name, t, origin), t, null);
        if (IsNullable(pt)) one = Conversions.ToNullable(one, _c.Interner.NullableOf(one.Type), origin);
        return new Operand(new BoundCompoundAssign(op, place, one, null, postfix, pt, origin), t, null);
    }

    // ---- Binary ----

    // Whether e is the default literal without a type; parentheses around it leave it the same literal, as in C#
    private static bool IsDefaultLiteral(ExprSyntax e) => ExprBinder.IsDefaultLiteral(e);

    public Operand Binary(BinarySyntax e, TypeSym? expected)
    {
        var origin = _b.Pos(e);
        string op = e.Op;
        if (op == "??") return Coalesce(e, expected, origin);
        Operand a;
        Operand b;
        if (op == "&&" || op == "||")
        {
            a = _b.Exprs.Check(e.Left, TypeSym.BoolType);
            b = _b.Exprs.Check(e.Right, TypeSym.BoolType);
            return Done(e, a, b, a, b, TypeSym.BoolType, null, origin, 0, 0);
        }
        int afterA;
        // == default / != default: the type of default comes from the other operand
        if ((op == "==" || op == "!=") && IsDefaultLiteral(e.Left))
        {
            b = _b.Exprs.Synthesize(e.Right);
            a = _b.Exprs.Synthesize(e.Left, b.Type);
            afterA = _b.Temps.Count;
        }
        else if ((op == "==" || op == "!=") && IsDefaultLiteral(e.Right))
        {
            a = _b.Exprs.Synthesize(e.Left);
            afterA = _b.Temps.Count;
            b = _b.Exprs.Synthesize(e.Right, a.Type);
        }
        else
        {
            a = _b.Exprs.Synthesize(e.Left);
            afterA = _b.Temps.Count;
            b = _b.Exprs.Synthesize(e.Right);
        }
        int afterB = _b.Temps.Count;
        var x = a;
        var y = b;
        var lt = a.Type;
        var rt = b.Type;
        if (lt.IsError || rt.IsError)
            return Done(e, x, y, a, b, op == "==" || op == "!=" || op == "<" || op == ">" || op == "<=" || op == ">=" ? TypeSym.BoolType : TypeSym.ErrorType, null, origin, afterA, afterB);
        // Delegate combination (multicast) is not mapped; null is the delegate of no method
        if ((op == "+" || op == "-") && (lt.Kind == TypeKind.Delegate && (rt.Kind == TypeKind.Delegate || rt.Kind == TypeKind.MethodGroup || rt.Kind == TypeKind.Lambda || rt.Kind == TypeKind.Null)
            || lt.Kind == TypeKind.Null && rt.Kind == TypeKind.Delegate))
        {
            _b.Out.Refuse(Refusal.Syntax("DelegateCombine", Reason.Runtime), _b.File!, e);
            return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
        }
        // User-defined operators (choose the one that matches the arguments from the operators of both operand types)
        if (lt.Decl != null && lt.Kind != TypeKind.Interface && lt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Interface && rt.Kind != TypeKind.Enum)
        {
            var cand = _b.Overloads.UserOperator("op_" + TypeNames.OperatorName(op, 2), op, e.Left, a, e.Right, b, lt, rt, e, out bool ambiguous);
            if (ambiguous) return Done(e, x, y, a, b, TypeSym.ErrorType, null, origin, afterA, afterB);
            if (cand != null)
            {
                var oa = _b.Overloads.OperatorOwnerArgs;
                a = _b.Conv.Coerce(a, cand.Params![0].Type.Subst(oa, null), e.Left);
                b = _b.Conv.Coerce(b, cand.Params[1].Type.Subst(oa, null), e.Right);
                return Done(e, x, y, a, b, cand.Type.Subst(oa, null), cand, origin, afterA, afterB);
            }
        }
        string opName = "op_" + TypeNames.OperatorName(op, 2);
        if (RefusedOperator(lt, opName) || RefusedOperator(rt, opName)) return _b.Bad(TypeSym.ErrorType, origin);
        switch (op)
        {
            case "+":
                if (lt.Kind == TypeKind.String || rt.Kind == TypeKind.String)
                {
                    _b.Exprs.CheckStringifiable(a.Type, e.Left);
                    _b.Exprs.CheckStringifiable(b.Type, e.Right);
                    return Done(e, x, y, a, b, TypeSym.StringType, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(b, rt, lt))
                {
                    b = _b.Conv.Coerce(b, lt.Decl!.EnumBase!, e.Right);
                    return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
                }
                if (rt.Kind == TypeKind.Enum && ConvertsToEnumBase(a, lt, rt))
                {
                    a = _b.Conv.Coerce(a, rt.Decl!.EnumBase!, e.Left);
                    return Done(e, x, y, a, b, rt, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Delegate && rt.Kind == TypeKind.Delegate)
                {
                    _b.Out.Refuse(Refusal.Syntax("DelegateCombine", Reason.Runtime), _b.File!, e);
                    return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
                }
                return Arithmetic(e, x, y, origin, afterA, afterB);
            case "-":
                if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum)
                {
                    // E - E is the difference in the base type; two different enum types have no subtraction
                    if (lt.Canon != rt.Canon) Error("CS0019", "Operator '-' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                    return Done(e, x, y, a, b, lt.Decl!.EnumBase!, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && ConvertsToEnumBase(b, rt, lt))
                {
                    b = _b.Conv.Coerce(b, lt.Decl!.EnumBase!, e.Right);
                    return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
                }
                return Arithmetic(e, x, y, origin, afterA, afterB);
            case "*":
            case "/":
            case "%":
                return Arithmetic(e, x, y, origin, afterA, afterB);
            case "<<":
            case ">>":
                {
                    var pl = Promote(lt);
                    if ((lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) && TryLifted(e, a, b, false)) return Done(e, x, y, _x, _y, _liftedType, null, origin, afterA, afterB);
                    if (pl == null || pl.Kind == TypeKind.Float || Promote(rt) == null || Promote(rt)!.Kind != TypeKind.Int)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, x, y, a, b, TypeSym.ErrorType, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pl, e.Left);
                    b = _b.Conv.Coerce(b, TypeSym.IntType, e.Right);
                    return Done(e, x, y, a, b, pl, null, origin, afterA, afterB);
                }
            case "&":
            case "|":
            case "^":
                if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool)
                {
                    // Non-short-circuit bool & | ^ are not mapped to the VM / C (and / or short-circuit)
                    _b.Out.Refuse(Refusal.Syntax("expression: " + (op == "&" ? "BitwiseAndExpression" : op == "|" ? "BitwiseOrExpression" : "ExclusiveOrExpression"), Reason.Semantic), _b.File!, e);
                    return Done(e, x, y, a, b, TypeSym.BoolType, null, origin, afterA, afterB);
                }
                if (lt.Kind == TypeKind.Enum && lt.Canon == rt.Canon) return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
                if (lt.Kind == TypeKind.Enum && b.Const != null && rt.IsIntegral) return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
                {
                    var pt = BinaryPromoteOperands(a, b, lt, rt);
                    if (pt == null && TryLifted(e, a, b, false)) return Done(e, x, y, _x, _y, _liftedType, null, origin, afterA, afterB);
                    if (pt == null || pt.Kind == TypeKind.Float)
                    {
                        Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, x, y, a, b, TypeSym.ErrorType, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pt, e.Left);
                    b = _b.Conv.Coerce(b, pt, e.Right);
                    return Done(e, x, y, a, b, pt, null, origin, afterA, afterB);
                }
            case "==":
            case "!=":
                return Equality(e, x, y, origin, afterA, afterB);
            case "<":
            case ">":
            case "<=":
            case ">=":
                {
                    if (lt.Kind == TypeKind.Enum && lt.Canon == rt.Canon) return Done(e, x, y, a, b, TypeSym.BoolType, null, origin, afterA, afterB);
                    var pt = BinaryPromoteOperands(a, b, lt, rt);
                    if (pt == null)
                    {
                        if (TryLifted(e, a, b, true)) return Done(e, x, y, _x, _y, _liftedType, null, origin, afterA, afterB);
                        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) _b.Out.Refuse(Refusal.Syntax("lifted comparison", Reason.Semantic), _b.File!, e);
                        else Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                        return Done(e, x, y, a, b, TypeSym.BoolType, null, origin, afterA, afterB);
                    }
                    a = _b.Conv.Coerce(a, pt, e.Left);
                    b = _b.Conv.Coerce(b, pt, e.Right);
                    return Done(e, x, y, a, b, TypeSym.BoolType, null, origin, afterA, afterB);
                }
        }
        Error("CS0019", "Operator '" + op + "' cannot be applied", e);
        return Done(e, x, y, a, b, TypeSym.ErrorType, null, origin, afterA, afterB);
    }

    // The operator is decided: x and y are the operands as written, a and b the operands converted to what the operator takes, and type the type of the result.
    // afterA and afterB are how many temporaries the body had when each operand was bound. An operator the program declares has no constant value
    private Operand Done(BinarySyntax e, Operand x, Operand y, Operand a, Operand b, TypeSym type, Symbol? sym, int origin, int afterA, int afterB)
    {
        var c = sym == null ? Constants.Fold(e.Op, a.Const, a.Type, b.Const, b.Type, type, _b, e) : null;
        if (_b.Refusable) RefuseBinary(e, x, y, a, b, type, sym);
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
    private bool TryLifted(BinarySyntax e, Operand a, Operand b, bool comparison)
    {
        var lt = a.Type;
        var rt = b.Type;
        if (lt.Kind != TypeKind.Nullable && rt.Kind != TypeKind.Nullable) return false;
        var li = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        var ri = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
        if (lt.Kind == TypeKind.Null || rt.Kind == TypeKind.Null) return false;
        TypeSym? pt;
        if (li.Kind == TypeKind.Bool && ri.Kind == TypeKind.Bool && (e.Op == "&" || e.Op == "|" || e.Op == "^")) pt = TypeSym.BoolType;
        else if ((e.Op == "<<" || e.Op == ">>") && Promote(li) != null) pt = Promote(li);
        else pt = BinaryPromote(li, ri);
        if (pt == null) return false;
        var npt = _c.Interner.NullableOf(pt);
        _x = _b.Conv.Coerce(a, npt, e.Left);
        _y = _b.Conv.Coerce(b, e.Op == ">>" || e.Op == "<<" ? _c.Interner.NullableOf(TypeSym.IntType) : npt, e.Right);
        _liftedType = comparison ? TypeSym.BoolType : npt;
        return true;
    }

    private Operand Arithmetic(BinarySyntax e, Operand a, Operand b, int origin, int afterA, int afterB)
    {
        var x = a;
        var y = b;
        var lt = a.Type;
        var rt = b.Type;
        var pt = BinaryPromoteOperands(a, b, lt, rt);
        if (pt == null)
        {
            if (TryLifted(e, a, b, false)) return Done(e, x, y, _x, _y, _liftedType, null, origin, afterA, afterB);
            if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable) _b.Out.Refuse(Refusal.Syntax("lifted arithmetic", Reason.Semantic), _b.File!, e);
            else Error("CS0019", "Operator '" + e.Op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
            return Done(e, x, y, a, b, TypeSym.ErrorType, null, origin, afterA, afterB);
        }
        a = _b.Conv.Coerce(a, pt, e.Left);
        b = _b.Conv.Coerce(b, pt, e.Right);
        return Done(e, x, y, a, b, pt, null, origin, afterA, afterB);
    }

    private Operand Equality(BinarySyntax e, Operand a, Operand b, int origin, int afterA, int afterB)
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
                if (other.Kind == TypeKind.Struct) Error("CS0019", "Operator '" + e.Op + "' cannot be applied to operands of type '" + other.Display() + "' and '<null>'", e);
            }
            return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
        }
        var pt = BinaryPromoteOperands(a, b, lt, rt);
        if (pt != null)
        {
            a = _b.Conv.Coerce(a, pt, e.Left);
            b = _b.Conv.Coerce(b, pt, e.Right);
            return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
        }
        if (lt.Kind == TypeKind.Nullable || rt.Kind == TypeKind.Nullable)
        {
            var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
            var innerR = rt.Kind == TypeKind.Nullable ? rt.Elem : rt;
            if (inner.Canon == innerR.Canon || BinaryPromote(inner, innerR) != null)
            {
                var pp = BinaryPromote(inner, innerR);
                if (pp != null && !(inner.Canon == pp.Canon && innerR.Canon == pp.Canon))
                {
                    // int? == float? etc. use a common type with both sides lifted
                    a = _b.Conv.Coerce(a, _c.Interner.NullableOf(pp), e.Left);
                    b = _b.Conv.Coerce(b, _c.Interner.NullableOf(pp), e.Right);
                }
                return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
            }
        }
        if (lt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool || lt.Kind == TypeKind.String && rt.Kind == TypeKind.String)
        {
            return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
        }
        if (lt.Kind == TypeKind.Tuple || rt.Kind == TypeKind.Tuple)
        {
            _b.Out.Refuse(Refusal.Syntax("TupleEquality", Reason.Semantic), _b.File!, e);
            return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
        }
        // Value equality of record structs
        if (lt.Kind == TypeKind.Struct && lt.Canon == rt.Canon && lt.Decl != null && lt.Decl.IsRecord) return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
        if (lt.Kind == TypeKind.Enum && lt.Canon == rt.Canon)
        {
            return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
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
                Error("CS0019", "Operator '" + e.Op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
                ok = true;
            }
            else if (lt.Canon == rt.Canon || _b.Conv.IsImplicitlyConvertible(lt, rt) || _b.Conv.IsImplicitlyConvertible(rt, lt)) ok = true;
            else if (lt.Kind == TypeKind.Interface || rt.Kind == TypeKind.Interface) ok = true;
        }
        // Between type arguments known to be reference types (where T : class), it is a reference comparison
        if (!ok && lt.Kind == TypeKind.TypeParam && lt.Canon == rt.Canon && _b.Conv.IsReferenceTypeParam(lt)) ok = true;
        if (!ok) Error("CS0019", "Operator '" + e.Op + "' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
        return Done(e, x, y, a, b, type, null, origin, afterA, afterB);
    }

    private Operand Coalesce(BinarySyntax e, TypeSym? expected, int origin)
    {
        var a = _b.Exprs.Synthesize(e.Left);
        int afterA = _b.Temps.Count;
        var x = a;
        var lt = a.Type;
        Operand b;
        if (lt.IsError)
        {
            b = expected != null ? _b.Exprs.Synthesize(e.Right, expected) : _b.Exprs.Synthesize(e.Right);
            return Done(e, x, b, a, b, TypeSym.ErrorType, null, origin, afterA, _b.Temps.Count);
        }
        if (!lt.IsNullable)
        {
            b = _b.Exprs.Synthesize(e.Right);
            // As for the other binary operators, an operand that is an error has no type to report the operator with
            if (!b.Type.IsError) Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "'", e);
            return Done(e, x, b, a, b, lt, null, origin, afterA, _b.Temps.Count);
        }
        var inner = lt.Kind == TypeKind.Nullable ? lt.Elem : lt;
        b = _b.Exprs.Synthesize(e.Right, inner);
        int afterB = _b.Temps.Count;
        var y = b;
        var rt = b.Type;
        if (lt.Kind == TypeKind.Nullable)
        {
            if (rt.Kind == TypeKind.Nullable && rt.Canon == lt.Canon) return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
            if (_b.Conv.ImplicitKind(b.Const, rt, inner) < 0 && _b.Conv.IsImplicitlyConvertible(inner, rt))
            {
                // byte? ?? int: the result has the right-hand type
                a = _b.Conv.Coerce(a, rt.Kind == TypeKind.Nullable ? rt : _c.Interner.NullableOf(rt), e.Left);
                return Done(e, x, y, a, b, rt, null, origin, afterA, afterB);
            }
            b = _b.Conv.Coerce(b, inner, e.Right);
            return Done(e, x, y, a, b, inner, null, origin, afterA, afterB);
        }
        if (_b.Conv.IsImplicitlyConvertible(rt, lt) || rt.Kind == TypeKind.Lambda || rt.Kind == TypeKind.MethodGroup)
        {
            b = _b.Conv.Coerce(b, lt, e.Right);
            return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
        }
        if (_b.Conv.IsImplicitlyConvertible(lt, rt))
        {
            a = _b.Conv.Coerce(a, rt, e.Left);
            return Done(e, x, y, a, b, rt, null, origin, afterA, afterB);
        }
        Error("CS0019", "Operator '??' cannot be applied to operands of type '" + lt.Display() + "' and '" + rt.Display() + "'", e);
        return Done(e, x, y, a, b, lt, null, origin, afterA, afterB);
    }

    // The node of a binary operator on the operands a and b, converted to what the operator takes: the operator is the one the table has for their types
    private BoundExpr BinaryNode(BinarySyntax bin, Operand a, Operand b, TypeSym type, Symbol? sym, ConstValue? c, int origin, int afterA, int afterB)
    {
        var lt = a.Type;
        var rt = b.Type;
        if (sym != null && sym.Builtin == "")
        {
            var operands = new List<Operand>();
            operands.Add(a);
            operands.Add(b);
            var nodes = new List<ExprSyntax>();
            nodes.Add(bin.Left);
            nodes.Add(bin.Right);
            return UserOperator(sym, nodes, operands, type, origin);
        }
        // A bool the binder folded (a comparison of constants, && and || of constants) is its value: what is reachable is decided from it
        if (c != null && c.Kind == ConstKind.Bool && type.Kind == TypeKind.Bool) return new BoundConst(c, type, origin);
        // A constant integer remainder is the value the binder folded: C# folds int.MinValue % -1 to 0, while the remainder at run time faults on it (il-spec §5)
        if (bin.Op == "%" && c != null && c.Kind == ConstKind.Int && type.Kind == TypeKind.Int) return new BoundConst(c, type, origin);
        bool equality = bin.Op == "==" || bin.Op == "!=";
        // `x == null`: the literal has the type of the other operand
        if (equality && (lt.Kind == TypeKind.Null) != (rt.Kind == TypeKind.Null))
        {
            var other = lt.Kind == TypeKind.Null ? rt : lt;
            bool never = IsInteger(other) || IsFloat(other) || other.Kind == TypeKind.Bool || other.Kind == TypeKind.Enum;
            if (!IsReference(other) && !IsNullable(other) && !never) return No("operator " + bin.Op + " on " + other.Name + " and null", type, origin);
            var value = lt.Kind == TypeKind.Null ? _b.Val(b, bin.Right) : _b.Val(a, bin.Left);
            // A value that is never null is compared as the `T?` that has it with none: the value is still evaluated
            if (never)
            {
                var maybe = _c.Interner.NullableOf(other);
                if (value.Type.Canon != other.Canon || !IsPlain(maybe)) return No("operator " + bin.Op + " on " + value.Type.Name + " and null", type, origin);
                var held = Conversions.ToNullable(value, maybe, origin);
                BoundExpr absent = new BoundConst(new ConstValue(ConstKind.Null), maybe, origin);
                var same = bin.Op == "==" ? BoundBinaryOp.IntEq : BoundBinaryOp.IntNe;
                return lt.Kind == TypeKind.Null ? new BoundLifted(same, absent, held, type, origin) : new BoundLifted(same, held, absent, type, origin);
            }
            // A `T?` is not null when it has a value
            if (IsNullable(other))
            {
                if (value.Type.Canon != other.Canon) return No("operator " + bin.Op + " on " + value.Type.Name + " and null", type, origin);
                BoundExpr has = new BoundUnary(BoundUnaryOp.HasValue, value, type, origin);
                return bin.Op == "!=" ? has : new BoundUnary(BoundUnaryOp.BoolNot, has, type, origin);
            }
            BoundExpr none = new BoundConst(new ConstValue(ConstKind.Null), other, origin);
            var nullOp = other.Kind == TypeKind.String ? (bin.Op == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe) : (bin.Op == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe);
            return lt.Kind == TypeKind.Null ? new BoundBinary(nullOp, none, value, type, origin) : new BoundBinary(nullOp, value, none, type, origin);
        }
        if (bin.Op == "+" && type.Kind == TypeKind.String)
        {
            // Each operand is evaluated, and then made a string, before the next one
            int beforeText = _b.Temps.Count;
            var first = _b.Conv.Text(a, bin.Left, origin, "operator + on string and ");
            _b.SwapTemps(afterA, beforeText, _b.Temps.Count);
            var second = _b.Conv.Text(b, bin.Right, origin, "operator + on string and ");
            return new BoundBinary(BoundBinaryOp.StringConcat, first, second, type, origin);
        }
        if (!IsPlain(type) || !IsPlain(lt) || !IsPlain(rt)) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
        if (bin.Op == "??")
        {
            // On a `T?` the value is the T it has, or the right operand (a T, or a `T?` when the result is one)
            bool held = IsNullable(lt);
            if (!held && (!IsReference(lt) || lt.Canon != rt.Canon || type.Canon != lt.Canon)) return No("operator ?? on " + lt.Name + " and " + rt.Name, type, origin);
            if (held && type.Canon != rt.Canon || held && rt.Canon != lt.Canon && rt.Canon != lt.Elem.Canon) return No("operator ?? on " + lt.Name + " and " + rt.Name, type, origin);
            var first = _b.Val(a, bin.Left);
            var second = _b.Val(b, bin.Right);
            if (first.Type.Canon != lt.Canon || second.Type.Canon != rt.Canon) return No("operator ?? on " + first.Type.Name + " and " + second.Type.Name, type, origin);
            return new BoundCoalesce(first, second, type, origin);
        }
        if (IsNullable(lt) || IsNullable(rt)) return Lifted(bin, a, b, type, origin);
        BoundBinaryOp op;
        if (lt.Kind == TypeKind.Enum || rt.Kind == TypeKind.Enum)
        {
            // An enum is its number: the operators are the ones of ints, between two values of one enum, or of an enum and an integer
            if (!(lt.Kind == TypeKind.Enum || IsInteger(lt)) || !(rt.Kind == TypeKind.Enum || IsInteger(rt))) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
            if (lt.Kind == TypeKind.Enum && rt.Kind == TypeKind.Enum && lt.Canon != rt.Canon) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
            if (equality) op = bin.Op == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
            else if (!OperatorOf(bin.Op, TypeKind.Int, out op)) return No("operator " + bin.Op + " on " + lt.Name, type, origin);
            if (op == BoundBinaryOp.IntMul || op == BoundBinaryOp.IntDiv || op == BoundBinaryOp.IntRem || op == BoundBinaryOp.IntShl || op == BoundBinaryOp.IntShr) return No("operator " + bin.Op + " on " + lt.Name, type, origin);
            if (TypeFacts.IsUIntEnum(lt) || TypeFacts.IsUIntEnum(rt)) op = Unsigned(op);
        }
        else if (equality && (IsObject(lt) || lt.Kind == TypeKind.Object || lt.Kind == TypeKind.TypeParam) && (IsObject(rt) || rt.Kind == TypeKind.Object || rt.Kind == TypeKind.TypeParam))
        {
            // Two records of one class are compared by their members
            if (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord && lt.Canon == rt.Canon) op = bin.Op == "==" ? BoundBinaryOp.RecordEq : BoundBinaryOp.RecordNe;
            // An object of a class and one of an interface, or of object, are compared by identity. A record on either side of two types is compared by the IL as records are
            else if (lt.Canon != rt.Canon && (lt.Kind == TypeKind.Class && lt.Decl!.IsRecord || rt.Kind == TypeKind.Class && rt.Decl!.IsRecord)) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
            else op = bin.Op == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // A function value is compared only with null (a null that has its type: `f == default`)
        else if (equality && IsFunction(lt) && IsFunction(rt))
        {
            var f = _b.Val(a, bin.Left);
            var g = _b.Val(b, bin.Right);
            bool none = f is BoundConst fl && fl.Value.Kind == ConstKind.Null || g is BoundConst gl && gl.Value.Kind == ConstKind.Null;
            if (!none) return No("operator " + bin.Op + " on " + lt.Name, type, origin);
            return new BoundBinary(bin.Op == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe, f, g, type, origin);
        }
        // A shift counts by an int, whatever integer it shifts
        else if ((bin.Op == "<<" || bin.Op == ">>") && (lt.Kind == TypeKind.Int || lt.Kind == TypeKind.UInt) && IsInteger(rt)) op = bin.Op == "<<" ? BoundBinaryOp.IntShl : BoundBinaryOp.IntShr;
        else if (lt.Kind != rt.Kind && !(IsFloat(lt) && IsFloat(rt))) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
        // Two collections of one type, and two Randoms, are the same when they are the same object
        else if (equality && (IsCollection(lt) || lt.Kind == TypeKind.Random))
        {
            if (lt.Canon != rt.Canon) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
            op = bin.Op == "==" ? BoundBinaryOp.RefEq : BoundBinaryOp.RefNe;
        }
        // Two values of one record struct are compared by their members
        else if (equality && IsStruct(lt) && lt.Kind == TypeKind.Struct && lt.Decl!.IsRecord)
        {
            if (lt.Canon != rt.Canon) return No("operator " + bin.Op + " on " + lt.Name + " and " + rt.Name, type, origin);
            op = bin.Op == "==" ? BoundBinaryOp.ValueEq : BoundBinaryOp.ValueNe;
        }
        else if (equality && lt.Kind == TypeKind.String) op = bin.Op == "==" ? BoundBinaryOp.StringEq : BoundBinaryOp.StringNe;
        else if (!OperatorOf(bin.Op, lt.Kind, out op)) return No("operator " + bin.Op + " on " + lt.Name, type, origin);
        if (_b.CheckedOps && type.Kind == TypeKind.Int) op = Checked(op);
        return new BoundBinary(op, _b.Val(a, bin.Left), _b.Val(b, bin.Right), type, origin);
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
    private BoundExpr Lifted(BinarySyntax bin, Operand a, Operand b, TypeSym type, int origin)
    {
        var lt = a.Type;
        var rt = b.Type;
        string what = "operator " + bin.Op + " on " + lt.Name + " and " + rt.Name;
        var held = TypeFacts.UnwrapNullable(IsNullable(lt) ? lt : rt);
        bool comparison = bin.Op == "==" || bin.Op == "!=" || bin.Op == "<" || bin.Op == "<=" || bin.Op == ">" || bin.Op == ">=";
        if (TypeFacts.UnwrapNullable(lt).Canon != TypeFacts.UnwrapNullable(rt).Canon && !(held.Kind == TypeKind.Enum && (IsInteger(TypeFacts.UnwrapNullable(lt)) || IsInteger(TypeFacts.UnwrapNullable(rt))))) return No(what, type, origin);
        BoundBinaryOp op;
        if (held.Kind == TypeKind.Bool && bin.Op == "&") op = BoundBinaryOp.TriAnd;
        else if (held.Kind == TypeKind.Bool && bin.Op == "|") op = BoundBinaryOp.TriOr;
        // ^ on two `bool?` is the lifted ^ of the bits
        else if (held.Kind == TypeKind.Bool && bin.Op == "^") op = BoundBinaryOp.IntXor;
        else if (held.Kind == TypeKind.Enum && (bin.Op == "==" || bin.Op == "!=")) op = bin.Op == "==" ? BoundBinaryOp.EnumEq : BoundBinaryOp.EnumNe;
        else if (!OperatorOf(bin.Op, held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind, out op) || op == BoundBinaryOp.BoolAnd || op == BoundBinaryOp.BoolOr) return No(what, type, origin);
        if (comparison ? type.Kind != TypeKind.Bool : !IsNullable(type)) return No(what, type, origin);
        var l = _b.Val(a, bin.Left);
        var r = _b.Val(b, bin.Right);
        if (!IsNullable(l.Type)) l = Conversions.ToNullable(l, _c.Interner.NullableOf(l.Type), origin);
        if (!IsNullable(r.Type)) r = Conversions.ToNullable(r, _c.Interner.NullableOf(r.Type), origin);
        return new BoundLifted(op, l, r, type, origin);
    }

    // An operator the program declares (+ - * / % and the negation) is a call of its method with the operands as arguments
    private BoundExpr UserOperator(Symbol op, List<ExprSyntax> nodes, List<Operand> operands, TypeSym type, int origin)
    {
        if (op.Kind == SymKind.Method && op.Owner != null && op.Owner.IsRef && op.Decl != null) return HostOperator(op.Operator, nodes, operands, type, origin);
        if (op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || Names.Operator(op) == null || op.Params == null || op.Params.Count != operands.Count)
            return No("user operator", type, origin);
        if (!IsPlain(type)) return No("user operator of type " + type.Name, type, origin);
        // The type arguments of the generic type that declares an operator: those of the operand of that type, or inside the type its own type parameters
        List<TypeSym>? ownerArgs = null;
        if (op.Owner.TypeParams.Count > 0)
        {
            ownerArgs = op.Owner.SelfType().Args;
            foreach (var o in operands)
            {
                var t = TypeFacts.UnwrapNullable(o.Type);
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
            if (value.Type.Canon != expected.Canon) return No("user operator on " + value.Type.Name + " for " + expected.Name, type, origin);
            args.Add(value);
        }
        return new BoundCall(null, op, args, ownerArgs, null, type, origin);
    }

    // An operator of a type of the host: the host computes it
    private BoundExpr HostOperator(string op, List<ExprSyntax> nodes, List<Operand> operands, TypeSym type, int origin)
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

    public Operand Assign(AssignSyntax e)
    {
        var origin = _b.Pos(e);
        string op = e.Op;
        var targetNode = e.Target;
        // Runtime: IL has no managed references
        if (op == "=" && e.Value is RefExprSyntax reference)
        {
            _b.Exprs.Synthesize(targetNode);
            _b.Exprs.Synthesize(reference.Value);
            return _b.RefusedValue(reference, "ref assignment", Reason.Runtime);
        }
        // `_! = expr` is not a discard but an assignment to the name `_`, as in C#
        if (op == "=" && targetNode is NameSyntax name && name.Name == "_" && !_b.File!.NullForgiving(targetNode) && _b.LookupLocal("_", null) == null)
        {
            // `_ = value`: the value is evaluated and dropped
            var dropped = _b.Exprs.Synthesize(e.Value);
            if (_b.Refusable) RefuseAssign(e, dropped.Type, dropped.Type);
            var value = _b.Val(dropped, e.Value);
            return new Operand(new BoundAssign(_b.Lvalues.Discard(value.Type, origin), value, value.Type, origin), dropped.Type, null);
        }
        var target = _b.Lvalues.Target(targetNode);
        // An event's add and remove, which the declaration table refused: the handler converts to the type of the event, and what it gives is an error that is not reported
        if ((op == "+=" || op == "-=") && IsEvent(target.E))
        {
            _b.Exprs.Check(e.Value, target.Type);
            _b.Fail("event accessor");
            return new Operand(new BoundBad(target.Type, origin), target.Type, null);
        }
        // C# does not allow the null-forgiving `!` on the target of an assignment (it does on ++ / -- and out arguments)
        var forgiven = _b.File!.NullForgivingNode(targetNode);
        if (forgiven != null) Error("CS8598", "The suppression operator is not allowed in this context", forgiven);
        var tt = target.Type;
        if (op == "=")
        {
            if (targetNode is MemberAccessSyntax member && member.Conditional) Error("CS0131", "The left-hand side of an assignment must be a variable, property or indexer", targetNode);
            Operand value;
            if (e.Value is ArrayInitSyntax init) value = _b.News.ArrayInitializer(init, tt);
            else value = _b.Exprs.Check(e.Value, tt);
            var place = _b.Lvalues.Place(target, targetNode);
            if (_b.Refusable) RefuseAssign(e, tt, tt);
            var t = place.Type;
            var given = _b.Val(value, e.Value);
            if (given.Type.Canon != t.Canon) return new Operand(No("assignment of " + given.Type.Name + " to " + t.Name, tt, origin), tt, null);
            return new Operand(new BoundAssign(place, given, t, origin), tt, null);
        }
        if (op == "??=")
        {
            var inner = tt.Kind == TypeKind.Nullable ? tt.Elem : tt;
            var fallback = _b.Exprs.Synthesize(e.Value, inner);
            // As for `??`, an operand that is an error has no type to report the operator with
            if (!tt.IsNullable && !tt.IsError && !fallback.Type.IsError) Error("CS0019", "Operator '??=' cannot be applied to operand of type '" + tt.Display() + "'", e);
            // The value of a ??= b (b also T?) is T?
            var type = tt.Kind == TypeKind.Nullable && fallback.Type.Kind == TypeKind.Nullable ? tt : inner;
            fallback = _b.Conv.Coerce(fallback, type, e.Value);
            if (_b.Refusable) RefuseAssign(e, tt, type);
            return new Operand(CoalesceAssign(e, target, fallback, type, origin), type, null);
        }
        // Compound assignment: a op= b is a = (T)(a op b)
        string bop = op.Replace("=", "");
        var b = _b.Exprs.Synthesize(e.Value);
        var rt = b.Type;
        Symbol? sym = null;
        _compounded = b;
        if (!(tt.IsError || rt.IsError)) sym = Compound(e, bop, target, tt, b, rt);
        b = _compounded;
        if (_b.Refusable) RefuseAssign(e, tt, tt);
        return new Operand(CompoundNode(e, target, b, sym, origin), tt, null);
    }

    // Whether a target is a field of an event
    private static bool IsEvent(BoundExpr target) =>
        target is FieldPlace field && field.Field.IsEvent || target is StructFieldPlace part && part.Field.IsEvent || target is StaticPlace stat && stat.Field.IsEvent;

    // The operand of the compound assignment e, converted to what its operator takes
    private Operand _compounded;

    // Decides the operator of `target bop= b` (reporting when there is none), and leaves the operand converted in _compounded. Gives the operator the program declares, if it is one
    private Symbol? Compound(AssignSyntax e, string bop, Operand target, TypeSym tt, Operand b, TypeSym rt)
    {
        string op = e.Op;
        _compounded = b;
        if (bop == "+" && tt.Kind == TypeKind.String)
        {
            _b.Exprs.CheckStringifiable(b.Type, e.Value);
            return null;
        }
        if ((bop == "+" || bop == "-") && tt.Kind == TypeKind.Delegate)
        {
            _b.Out.Refuse(Refusal.Syntax("DelegateCombine", Reason.Runtime), _b.File!, e);
            return null;
        }
        if (tt.Decl != null && tt.Kind != TypeKind.Enum || rt.Decl != null && rt.Kind != TypeKind.Enum && rt.Kind != TypeKind.Interface)
        {
            var cand = _b.Overloads.UserOperator("op_" + TypeNames.OperatorName(bop, 2), bop, e.Target, target, e.Value, b, tt, rt, e, out bool ambiguous);
            if (ambiguous) return null;
            if (cand != null)
            {
                _compounded = _b.Conv.Coerce(b, cand.Params![1].Type, e.Value);
                return cand;
            }
        }
        if (tt.Kind == TypeKind.Enum)
        {
            if (bop == "&" || bop == "|" || bop == "^")
            {
                _compounded = _b.Conv.Coerce(b, tt, e.Value);
                return null;
            }
            if (bop == "+" || bop == "-")
            {
                // a op= b is a = (E)(a op b): E + U and E - U, and E - E whose result in U converts back to E
                bool nullable = rt.Kind == TypeKind.Nullable;
                var operand = nullable ? rt.Elem : rt;
                bool applies = operand.IsIntegral && _b.Conv.ImplicitKind(nullable ? null : b.Const, operand, tt.Decl!.EnumBase!) >= 0 || bop == "-" && operand.Canon == tt.Canon;
                if (!applies) Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
                // A T? operand picks the lifted operator, and then b must convert implicitly to E, which T? does not
                else if (nullable) Error("CS0266", "Cannot implicitly convert type '" + rt.Display() + "' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
                else _compounded = _b.Conv.Coerce(b, tt.Decl!.EnumBase!, e.Value);
                return null;
            }
        }
        if (tt.Kind == TypeKind.Bool && rt.Kind == TypeKind.Bool && (bop == "&" || bop == "|" || bop == "^"))
        {
            _b.Out.Refuse(Refusal.Syntax("expression: " + (bop == "&" ? "AndAssignmentExpression" : bop == "|" ? "OrAssignmentExpression" : "ExclusiveOrAssignmentExpression"), Reason.Semantic), _b.File!, e);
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
                _compounded = _b.Conv.Coerce(b, bop == "<<" || bop == ">>" ? _c.Interner.NullableOf(TypeSym.IntType) : _c.Interner.NullableOf(ip), e.Value);
                return null;
            }
        }
        if (pt == null || !tt.IsNumeric)
        {
            if (tt.Kind == TypeKind.Nullable) _b.Out.Refuse(Refusal.Syntax("lifted compound assignment", Reason.Semantic), _b.File!, e);
            else Error("CS0019", "Operator '" + op + "' cannot be applied to operands of type '" + tt.Display() + "' and '" + rt.Display() + "'", e);
            return null;
        }
        if (bop == "<<" || bop == ">>") _compounded = _b.Conv.Coerce(b, TypeSym.IntType, e.Value);
        else _compounded = _b.Conv.Coerce(b, pt, e.Value);
        if (pt.Kind == TypeKind.Float && tt.Kind != TypeKind.Float && tt.Kind != TypeKind.Double)
            Error("CS0266", "Cannot implicitly convert type 'float' to '" + tt.Display() + "'. An explicit conversion exists (are you missing a cast?)", e);
        return null;
    }

    // `x ??= y`: y is evaluated and written only when x is null. The value of the expression is x afterwards (of a `T?`: the T it has)
    private BoundExpr CoalesceAssign(AssignSyntax assign, Operand target, Operand value, TypeSym type, int origin)
    {
        var place = _b.Lvalues.Place(target, assign.Target);
        var t = place.Type;
        if (!IsReference(t) && !IsNullable(t)) return No("assignment ??= on " + t.Name, type, origin);
        var fallback = _b.Val(value, assign.Value);
        if (IsNullable(t) && fallback.Type.Canon == t.Elem.Canon) fallback = Conversions.ToNullable(fallback, t, origin);
        if (fallback.Type.Canon != t.Canon) return No("assignment ??= of " + fallback.Type.Name + " to " + t.Name, type, origin);
        BoundExpr whole = new BoundCompoundAssign(BoundBinaryOp.Coalesce, place, fallback, null, false, t, origin);
        if (IsNullable(t) && type.Canon == t.Elem.Canon) whole = Conversions.FromNullable(whole, t.Elem, origin);
        return whole;
    }

    // `target op= value`: with an operator the program declares, a concatenation on a string, or the operator the table has for the numbers of the target
    private BoundExpr CompoundNode(AssignSyntax assign, Operand target, Operand value, Symbol? sym, int origin)
    {
        var place = _b.Lvalues.Place(target, assign.Target);
        var t = place.Type;
        var type = target.Type;
        // `x op= y` with an operator the program declares
        if (sym != null)
        {
            var op = sym;
            if (op.Builtin != "" || op.Kind != SymKind.Method || op.Owner == null || op.Owner.IsInterface || op.Owner.IsRef || op.Decl == null || Names.Operator(op) == null || op.Params == null || op.Params.Count != 2)
                return No("user operator", type, origin);
            // An operator of a generic type is the one of the type of the target
            var owned = op.Owner.TypeParams.Count > 0 ? t.Args : null;
            if (op.Owner.TypeParams.Count > 0 && (t.Decl != op.Owner || owned == null)) return No("user operator on " + t.Name, type, origin);
            if (op.Params[0].Type.Subst(owned, null).Canon != t.Canon || op.Type.Subst(owned, null).Canon != t.Canon) return No("user operator on " + t.Name, type, origin);
            var operand = _b.Val(value, assign.Value);
            var second = op.Params[1].Type.Subst(owned, null);
            if (operand.Type.Canon != second.Canon) return No("user operator on " + operand.Type.Name + " for " + second.Name, type, origin);
            return new BoundCompoundAssign(BoundBinaryOp.IntAdd, place, operand, op, false, t, origin);
        }
        // `s += v` on a string is a concatenation
        if (assign.Op == "+=" && t.Kind == TypeKind.String)
        {
            var added = _b.Conv.Text(value, assign.Value, origin, "operator + on string and ");
            return new BoundCompoundAssign(BoundBinaryOp.StringConcat, place, added, null, false, t, origin);
        }
        string text = "";
        switch (assign.Op)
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
        var held = TypeFacts.UnwrapNullable(t);
        BoundBinaryOp found;
        var kind = IsInteger(held) || held.Kind == TypeKind.Enum ? TypeKind.Int : held.Kind;
        if (text == "" || !OperatorOf(text, kind, out found)) return No("assignment " + assign.Op + " on " + t.Name, type, origin);
        var right = _b.Val(value, assign.Value);
        var rk = TypeFacts.UnwrapNullable(right.Type);
        bool fits = IsFloat(held) ? IsFloat(rk) : (IsInteger(rk) || rk.Kind == TypeKind.Enum);
        if (!fits) return No("assignment " + assign.Op + " of " + right.Type.Name + " to " + t.Name, type, origin);
        if (IsNullable(t) && !IsNullable(right.Type)) right = Conversions.ToNullable(right, _c.Interner.NullableOf(right.Type), origin);
        if (!IsNullable(t) && IsNullable(right.Type)) return No("assignment " + assign.Op + " of " + right.Type.Name + " to " + t.Name, type, origin);
        return new BoundCompoundAssign(found, place, right, null, false, t, origin);
    }

    // ---- The rows of the operator table the subset leaves out ----

    // A binary operator decided: x and y are the operands as written, a and b converted to what the operator takes
    private void RefuseBinary(BinarySyntax n, Operand x, Operand y, Operand a, Operand b, TypeSym type, Symbol? sym)
    {
        string op = n.Op;
        if (op == "==" || op == "!=" || op == "<" || op == "<=" || op == ">" || op == ">=")
        {
            // A comparison with 0 is the one use of the value of string.CompareOrdinal (BinderState.EndBody)
            if (IsZero(b)) ComparedWithZero(x.E);
            if (IsZero(a)) ComparedWithZero(y.E);
        }
        if (_b.CheckedOps && IsCheckedArithmetic(op, type, sym)) _b.Out.Refuse(Refusal.Syntax("CheckedOperation", Reason.Semantic), _b.File!, n);
        if (op == "+" && type.Kind == TypeKind.String)
        {
            _b.Conv.RefuseText(n.Left, x.Type, x.Type.Canon != a.Type.Canon && Subset.IsReferenceTarget(a.Type));
            _b.Conv.RefuseText(n.Right, y.Type, y.Type.Canon != b.Type.Canon && Subset.IsReferenceTarget(b.Type));
        }
        RefuseEquality(n, x, y, a, b);
        // uint has the same representation as i32, so an operation whose result can leave 0 to 2^31-1 gives a different value from .NET
        if ((op == "+" || op == "-" || op == "*" || op == "<<") && Subset.IsUInt(type)) _b.Out.Refuse(Refusal.Syntax("UIntArithmetic", Reason.Runtime), _b.File!, n);
        _b.RefuseDouble(n, type, null, null);
    }

    private void ComparedWithZero(BoundExpr value)
    {
        foreach (var sign in _b.Facts.Signs)
        {
            if (sign.Value == value) sign.Compared = true;
        }
    }

    private static bool IsZero(Operand e)
    {
        return e.Const != null && e.Const.Kind == ConstKind.Int && e.Const.I == 0;
    }

    // checked detects overflow only for i32 + - * / % and unary - (other checked operations are left out)
    private static bool IsCheckedArithmetic(string op, TypeSym type, Symbol? sym)
    {
        if (op != "+" && op != "-" && op != "*" && op != "/" && op != "%") return false;
        if (sym != null && sym.Builtin == "" && sym.Kind == SymKind.Method) return false;
        if (!TypeFacts.IsIntegral(type)) return false;
        return type.Kind != TypeKind.Int;
    }

    private static Syntax Unwrap(Syntax e)
    {
        while (e is ParenSyntax paren) e = paren.Inner;
        return e;
    }

    // == / != on delegates (except comparison with null), and comparison of Utf8Bytes with null (Utf8Bytes is a struct)
    private void RefuseEquality(BinarySyntax bin, Operand x, Operand y, Operand a, Operand b)
    {
        if (bin.Op != "==" && bin.Op != "!=") return;
        var l = Unwrap(bin.Left);
        var r = Unwrap(bin.Right);
        bool lNull = l is NullLiteralSyntax || l is DefaultSyntax ld && ld.Type == null;
        bool rNull = r is NullLiteralSyntax || r is DefaultSyntax rd && rd.Type == null;
        bool function = a.Type.Kind == TypeKind.Delegate || x.Type.Kind == TypeKind.Delegate || b.Type.Kind == TypeKind.Delegate || y.Type.Kind == TypeKind.Delegate;
        if (function && !lNull && !rNull) _b.Out.Refuse(Refusal.Syntax("DelegateEquality", Reason.Runtime), _b.File!, bin);
        if ((lNull && y.Type.Kind == TypeKind.Utf8Bytes) || (rNull && x.Type.Kind == TypeKind.Utf8Bytes))
            Error("CS0019", "Operator '" + bin.Op + "' cannot be applied to operands of type 'Utf8Bytes' and '<null>'", bin);
    }

    private void RefuseUnary(UnarySyntax n, TypeSym type, Symbol? sym)
    {
        if (n.Op == "~" && Subset.IsUInt(type)) _b.Out.Refuse(Refusal.Syntax("UIntArithmetic", Reason.Runtime), _b.File!, n);
        if (_b.CheckedOps && n.Op == "-" && type.Kind != TypeKind.Int && TypeFacts.IsIntegral(type) && sym == null) _b.Out.Refuse(Refusal.Syntax("CheckedOperation", Reason.Semantic), _b.File!, n);
        _b.RefuseDouble(n, type, null, null);
    }

    // `++` and `--` on a place of type target
    private void RefuseStep(Syntax n, TypeSym target)
    {
        if (_b.CheckedOps && TypeFacts.IsIntegral(target)) _b.Out.Refuse(Refusal.Syntax("CheckedOperation", Reason.Semantic), _b.File!, n);
        // ++ / -- and compound assignment on byte do not wrap to 0..255
        if (Subset.IsByte(target)) _b.Out.Refuse(Refusal.Syntax("ByteNarrowing", Reason.Runtime), _b.File!, n);
        if (Subset.IsUInt(target)) _b.Out.Refuse(Refusal.Syntax("UIntArithmetic", Reason.Runtime), _b.File!, n);
        _b.RefuseDouble(n, target, null, null);
    }

    // An assignment to a place of type target, whose value has the type type
    private void RefuseAssign(AssignSyntax n, TypeSym target, TypeSym type)
    {
        if (_b.CheckedOps && n.Op != "=" && n.Op != "??=" && TypeFacts.IsIntegral(target) && n.Op != "&=" && n.Op != "|=" && n.Op != "^=") _b.Out.Refuse(Refusal.Syntax("CheckedOperation", Reason.Semantic), _b.File!, n);
        if (n.Op != "=" && n.Op != "??=" && Subset.IsByte(target)) _b.Out.Refuse(Refusal.Syntax("ByteNarrowing", Reason.Runtime), _b.File!, n);
        if ((n.Op == "+=" || n.Op == "-=" || n.Op == "*=" || n.Op == "<<=") && Subset.IsUInt(target)) _b.Out.Refuse(Refusal.Syntax("UIntArithmetic", Reason.Runtime), _b.File!, n);
        _b.RefuseDouble(n, type, null, null);
    }
}
