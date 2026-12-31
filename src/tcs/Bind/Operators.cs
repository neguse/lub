using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// The table of operators (docs/tcs/language.md, chapter 9). Both sides have been read.
static class Operators
{
    public static Operand Binary(BodyReader body, Place at, BinaryOperator by, Operand left, Operand right)
    {
        // Most often the two sides of a comparison are of one type.
        if (left.Form is Typed known && Folding.RelationOf(by) != null && body.Contents.Caret is { } caret) caret.Want(right.At, known.Type);
        if (left.Form is Failed || right.Form is Failed) return Operands.Fail(at);
        if (IsText(left) && right.Form is CharacterOperand || IsText(right) && left.Form is CharacterOperand)
            return body.Fail(at, "a character is a whole number here, no string; write it in \"\"");
        if (Folding.RelationOf(by) is { } relation)
        {
            if (relation == Relation.Equal || relation == Relation.Unequal) return Equality(body, at, relation == Relation.Equal, left, right);
            return Ordered(body, at, relation, left, right);
        }
        if (Folding.ArithmeticOf(by) is not { } arithmetic) throw new Exception("&& and || are conditions");
        if (Conversions.Settle(body, Operands.NumberOf(left)) is not { } a || Conversions.Settle(body, Operands.NumberOf(right)) is not { } b) return Operands.Fail(at);
        if (HasOperators(body, a.Type) || HasOperators(body, b.Type)) return Written(body, at, SignOf(by), [AsSide(left, a), AsSide(right, b)]);
        return arithmetic switch
        {
            ArithmeticOperator.ShiftLeft or ArithmeticOperator.ShiftRight or ArithmeticOperator.ShiftRightUnsigned => Shift(body, at, arithmetic, a, b, SignOf(by)),
            ArithmeticOperator.And or ArithmeticOperator.Or or ArithmeticOperator.Xor => Bits(body, at, arithmetic, a, b, SignOf(by)),
            _ => Calculate(body, at, arithmetic, a, b, SignOf(by)),
        };
    }

    static bool IsText(Operand operand) => operand.Form is Typed value && value.Type == Types.String;

    // An operator that is written takes 'a' and a switch as any other place does: the one becomes no byte, the other may.
    static Operand AsSide(Operand side, Typed settled) => side.Form is CharacterOperand or SwitchOperand ? side : side with { Form = settled };

    static string SignOf(BinaryOperator by) => by switch
    {
        BinaryOperator.Add => "+",
        BinaryOperator.Subtract => "-",
        BinaryOperator.Multiply => "*",
        BinaryOperator.Divide => "/",
        BinaryOperator.Remainder => "%",
        BinaryOperator.And => "&",
        BinaryOperator.Or => "|",
        BinaryOperator.Xor => "^",
        BinaryOperator.ShiftLeft => "<<",
        BinaryOperator.ShiftRight => ">>",
        BinaryOperator.ShiftRightUnsigned => ">>>",
        BinaryOperator.Equal => "==",
        BinaryOperator.Unequal => "!=",
        BinaryOperator.Less => "<",
        BinaryOperator.LessOrEqual => "<=",
        BinaryOperator.Greater => ">",
        BinaryOperator.GreaterOrEqual => ">=",
        BinaryOperator.AndAlso => "&&",
        BinaryOperator.OrElse => "||",
    };

    static Operand Wrong(BodyReader body, Place at, string sign, Typed left, Typed right)
    {
        var table = body.Table();
        foreach (var side in new Pair(left, right).Both())
            if (table.InMaybe(side.Type) is { } inside) return body.Fail(at, Lookup.WhyMaybe(body, inside));
        if (sign == "+" && (left.Type == Types.String || right.Type == Types.String)) return body.Fail(at, "strings are put together with $\"...\", not with +");
        return body.Fail(at, $"there is no {sign} for {table.Show(left.Type)} and {table.Show(right.Type)}");
    }

    // The value as another kind of number, a constant at once.
    static Typed Widen(Typed value, NumberKind from, NumberKind to)
    {
        if (from == to) return value;
        var type = Types.OfNumber(to);
        if (value.Constant is not { } known) return new Typed(type, new Convert(from, to, value.Code), null);
        var wide = Numbers.Change(known, to);
        return new Typed(type, Numbers.Literal(wide, type), wide);
    }

    static Operand Folded(BodyReader body, Place at, Folded result, TypeId type)
    {
        switch (result)
        {
            case Constant value: return Operands.Known(at, type, value);
            case NoFold why: return body.Fail(at, why.Why);
        }
        throw new Exception("neither calculated nor refused");
    }

    static Operand Calculate(BodyReader body, Place at, ArithmeticOperator by, Typed left, Typed right, string sign)
    {
        if (Numbers.KindOf(left.Type) is not { } a || Numbers.KindOf(right.Type) is not { } b) return Wrong(body, at, sign, left, right);
        var kind = Numbers.Common(a, b);
        var x = Widen(left, a, kind);
        var y = Widen(right, b, kind);
        if (x.Constant is { } known && y.Constant is { } other) return Folded(body, at, Folding.Calculate(by, known, other), Types.OfNumber(kind));
        return Operands.Of(at, Types.OfNumber(kind), new Arithmetic(by, kind, x.Code, y.Code));
    }

    static Operand Bits(BodyReader body, Place at, ArithmeticOperator by, Typed left, Typed right, string sign)
    {
        if (left.Type == Types.Bool && right.Type == Types.Bool) return BothSides(body, at, by, left, right);
        if (Numbers.KindOf(left.Type) is { } a && Numbers.KindOf(right.Type) is { } b && Numbers.IsWhole(a) && Numbers.IsWhole(b)) return Calculate(body, at, by, left, right, sign);
        return Wrong(body, at, sign, left, right);
    }

    // & | ^ of bools always look at both sides.
    static Operand BothSides(BodyReader body, Place at, ArithmeticOperator by, Typed left, Typed right)
    {
        if (left.Constant is bool x && right.Constant is bool y)
            return Operands.Known(at, Types.Bool, by == ArithmeticOperator.And ? x && y : by == ArithmeticOperator.Or ? x || y : x != y);
        List<Statement> first = [];
        var a = body.Hold(first, at, left.Code);
        var b = body.Hold(first, at, right.Code);
        Expression both = by == ArithmeticOperator.And ? new And(a, b) : by == ArithmeticOperator.Or ? new Or(a, b) : new Not(new Equal(a, b));
        return Operands.Of(at, Types.Bool, Writer.After(first, both));
    }

    static Operand Shift(BodyReader body, Place at, ArithmeticOperator by, Typed left, Typed right, string sign)
    {
        if (Numbers.KindOf(left.Type) is not { } a || Numbers.KindOf(right.Type) is not { } b || !Numbers.IsWhole(a) || b > NumberKind.Int) return Wrong(body, at, sign, left, right);
        var kind = a == NumberKind.Long ? NumberKind.Long : NumberKind.Int;
        var x = Widen(left, a, kind);
        var y = Widen(right, b, NumberKind.Int);
        if (x.Constant is { } known && y.Constant is { } count) return Folded(body, at, Folding.Calculate(by, known, count), Types.OfNumber(kind));
        return Operands.Of(at, Types.OfNumber(kind), new Arithmetic(by, kind, x.Code, y.Code));
    }

    static Operand Ordered(BodyReader body, Place at, Relation by, Operand left, Operand right)
    {
        if (Conversions.Settle(body, Operands.NumberOf(left)) is not { } a || Conversions.Settle(body, Operands.NumberOf(right)) is not { } b) return Operands.Fail(at);
        if (Numbers.KindOf(a.Type) is { } x && Numbers.KindOf(b.Type) is { } y) return Compared(at, by, Numbers.Common(x, y), a, x, b, y);
        if (a.Type != b.Type || !body.Contents.IsEnum(a.Type)) return Wrong(body, at, Sign(by), a, b);
        if (a.Constant is EnumConstant one && b.Constant is EnumConstant other) return Operands.Known(at, Types.Bool, Folding.Compare(by, one.Number, other.Number));
        return Operands.Of(at, Types.Bool, new Compare(by, NumberKind.Int, new EnumNumber(a.Code), new EnumNumber(b.Code)));
    }

    static string Sign(Relation by) => by switch
    {
        Relation.Equal => "==",
        Relation.Unequal => "!=",
        Relation.Less => "<",
        Relation.LessOrEqual => "<=",
        Relation.Greater => ">",
        Relation.GreaterOrEqual => ">=",
    };

    static Operand Compared(Place at, Relation by, NumberKind kind, Typed left, NumberKind leftKind, Typed right, NumberKind rightKind)
    {
        var x = Widen(left, leftKind, kind);
        var y = Widen(right, rightKind, kind);
        if (x.Constant is { } known && y.Constant is { } other) return Operands.Known(at, Types.Bool, Folding.Compare(by, known, other));
        return Operands.Of(at, Types.Bool, new Compare(by, kind, x.Code, y.Code));
    }

    // ---- == and !=

    static Operand Equality(BodyReader body, Place at, bool isEqual, Operand left, Operand right)
    {
        if (left.Form is NullOperand) return AgainstNull(body, at, isEqual, right);
        if (right.Form is NullOperand) return AgainstNull(body, at, isEqual, left);
        if (Conversions.Settle(body, Operands.NumberOf(left)) is not { } a || Conversions.Settle(body, Operands.NumberOf(right)) is not { } b) return Operands.Fail(at);
        if (a.Constant is { } known && b.Constant is { } other && AreSame(body, a, known, b, other) is { } same) return Operands.Known(at, Types.Bool, same == isEqual);
        var table = body.Table();
        var ofA = table.InMaybe(a.Type);
        var ofB = table.InMaybe(b.Type);
        if (CommonOf(body, ofA ?? a.Type, ofB ?? b.Type) is not { } common) return Wrong(body, at, isEqual ? "==" : "!=", a, b);
        if (NoEquality(body, common) is { } why) return body.Fail(at, why);
        if (ofA == null && ofB == null)
        {
            if (Numbers.KindOf(common) is { } kind) return Operands.Of(at, Types.Bool, new Compare(isEqual ? Relation.Equal : Relation.Unequal, kind, As(body, at, a, common), As(body, at, b, common)));
            return Operands.Of(at, Types.Bool, NotWhen(!isEqual, AreEqual(body, at, As(body, at, a, common), As(body, at, b, common), common)));
        }
        List<Statement> first = [];
        var x = new Typed(a.Type, body.Hold(first, at, a.Code), null);
        var y = new Typed(b.Type, body.Hold(first, at, b.Code), null);
        var both = AreEqual(body, at, As(body, at, Content(x, ofA), common), As(body, at, Content(y, ofB), common), common);
        Expression all = ofA == null ? new And(new IsCase(y.Code, 1), both)
            : ofB == null ? new And(new IsCase(x.Code, 1), both)
            : new Conditional(new IsCase(x.Code, 1), new And(new IsCase(y.Code, 1), both), new IsCase(y.Code, 0));
        return Operands.Of(at, Types.Bool, Writer.After(first, NotWhen(!isEqual, all)));
    }

    static Expression NotWhen(bool isTurned, Expression code) => isTurned ? new Not(code) : code;

    static Typed Content(Typed value, TypeId? inside) => inside is { } type ? new Typed(type, new LoadCase(value.Code, 1, type), null) : value;

    static Expression As(BodyReader body, Place at, Typed value, TypeId to) => Conversions.Change(body, at, value.Code, value.Type, to);

    static bool? AreSame(BodyReader body, Typed left, Constant a, Typed right, Constant b)
    {
        if (a is string s && b is string t) return s == t;
        if (a is bool p && b is bool q) return p == q;
        if (a is EnumConstant m && b is EnumConstant n) return m.Type == n.Type ? m.Number == n.Number : null;
        if (Numbers.KindOf(left.Type) is not { } x || Numbers.KindOf(right.Type) is not { } y) return null;
        var kind = Numbers.Common(x, y);
        return Folding.Compare(Relation.Equal, Numbers.Change(a, kind), Numbers.Change(b, kind));
    }

    static Operand AgainstNull(BodyReader body, Place at, bool isEqual, Operand other)
    {
        if (Conversions.Settle(body, Operands.NumberOf(other)) is not { } value) return Operands.Fail(at);
        if (body.Table().InMaybe(value.Type) == null) return body.Fail(at, $"{body.A(value.Type)} is never null");
        return Operands.Of(at, Types.Bool, new IsCase(value.Code, isEqual ? 0 : 1));
    }

    // The one type as which two are compared: one becomes the other by itself.
    static TypeId? CommonOf(BodyReader body, TypeId a, TypeId b)
    {
        if (Numbers.KindOf(a) is { } x && Numbers.KindOf(b) is { } y) return Types.OfNumber(Numbers.Common(x, y));
        if (a == b) return a;
        if (body.Contents.IsInterface(b) && Conversions.CanChange(body.Contents, a, b)) return b;
        return body.Contents.IsInterface(a) && Conversions.CanChange(body.Contents, b, a) ? a : null;
    }

    public static string? NoEquality(BodyReader body, TypeId type)
    {
        var contents = body.Contents;
        if (contents.ContainerOf(type) != ContainerKind.None) return $"{body.A(type)} can not be compared; compare what is in it";
        if (contents.CasesOf(type) != null) return $"the union {body.Show(type)} can not be compared; ask with is or switch";
        return contents.NoAnswer(Ability.Same, type);
    }

    // Two values of one type. A number that is not one is not equal to itself, but inside of a value it is.
    static Expression AreEqual(BodyReader body, Place at, Expression a, Expression b, TypeId type)
    {
        if (Numbers.KindOf(type) is { } kind) return new Compare(Relation.Equal, kind, a, b);
        return body.Contents.KindOf(type) != TypeKind.Value ? new Equal(a, b) : new Call(body.Use(Ability.Same, [type], at), [a, b], Types.Bool);
    }

    // ---- One side

    public static Operand Unary(BodyReader body, Place at, UnaryOperator by, Operand of)
    {
        if (Conversions.Settle(body, Operands.NumberOf(of)) is not { } value) return Operands.Fail(at);
        if (by == UnaryOperator.Minus && HasOperators(body, value.Type)) return Written(body, at, "-", [of with { Form = value }]);
        var sign = by == UnaryOperator.Minus ? "-" : by == UnaryOperator.Not ? "!" : "~";
        if (by != UnaryOperator.Not && Numbers.KindOf(value.Type) is { } given && (by == UnaryOperator.Minus || Numbers.IsWhole(given)))
        {
            var kind = Numbers.Common(given, NumberKind.Int);
            var wide = Widen(value, given, kind);
            if (by == UnaryOperator.Minus)
                return wide.Constant is { } known ? Folded(body, at, Folding.Negate(known), Types.OfNumber(kind)) : Operands.Of(at, Types.OfNumber(kind), new Negate(kind, wide.Code));
            // ~x is x ^ -1.
            var ones = Numbers.Change(-1, kind);
            return wide.Constant is { } bits
                ? Folded(body, at, Folding.Calculate(ArithmeticOperator.Xor, bits, ones), Types.OfNumber(kind))
                : Operands.Of(at, Types.OfNumber(kind), new Arithmetic(ArithmeticOperator.Xor, kind, wide.Code, Numbers.Literal(ones, Types.OfNumber(kind))));
        }
        return body.Fail(at, body.Table().InMaybe(value.Type) is { } inside ? Lookup.WhyMaybe(body, inside) : $"there is no {sign} for {body.A(value.Type)}");
    }

    public static Operand Cast(BodyReader body, Place at, TypeId to, Operand of)
    {
        // About a cast to something else than a number Parse has said what is wrong.
        if (Numbers.KindOf(to) is not { } wanted || Conversions.Settle(body, Operands.NumberOf(of)) is not { } value) return Operands.Fail(at);
        if (Numbers.KindOf(value.Type) is not { } given)
            return body.Fail(at, body.Table().InMaybe(value.Type) is { } inside ? Lookup.WhyMaybe(body, inside) : body.Contents.IsEnum(value.Type) ? $"the enum {body.Show(value.Type)} has no numbers; a switch gives one for each name" : $"{body.A(value.Type)} does not become {body.A(to)}");
        if (value.Constant is not { } known) return Operands.Of(at, to, given == wanted ? value.Code : new Convert(given, wanted, value.Code));
        return Numbers.Fits(known, wanted) ? Operands.Known(at, to, Numbers.Change(known, wanted)) : body.Fail(at, $"this number does not fit into {body.A(to)}");
    }

    // ---- The operators that a record struct has written

    public static bool HasOperators(BodyReader body, TypeId type) => body.Contents.ValueIn(type) is { } content && content.HasOperators;

    static Operand Written(BodyReader body, Place at, string sign, List<Operand> sides)
    {
        List<WrittenOperator> found = [];
        List<TypeId> asked = [];
        foreach (var side in sides)
            if (side.Form is Typed typed && !asked.Contains(typed.Type))
            {
                asked.Add(typed.Type);
                foreach (var one in Fitting(body, sign, sides, typed.Type)) found.Add(one);
            }
        var types = sides.Select(side => Conversions.TypeOf(body, side) is { } type ? body.Show(type) : "a character").Join(" and ");
        if (found.Count == 0) return body.Fail(at, $"there is no {sign} for {types}");
        if (found.Count > 1) return body.Fail(at, $"there are {found.Count} operators {sign} that take {types}");
        var by = found[0];
        if (body.Purpose == Purpose.Constant || body.Purpose == Purpose.Initial && !by.Method.IsForInitial)
            return body.Fail(at, "an initial value uses no operators that the program has written");
        List<Expression> arguments = [];
        for (var i = 0; i < sides.Count; i++) arguments.Add(Conversions.To(body, sides[i], by.Parameters[i]));
        return Operands.Of(at, by.Result, new Call(body.Use(by.Method, by.Arguments, at), arguments, by.Result));
    }

    // Those in this type that take both sides.
    static List<WrittenOperator> Fitting(BodyReader body, string sign, List<Operand> sides, TypeId type)
    {
        List<WrittenOperator> found = [];
        if (body.Contents.MemberIn(type, sign) is not { } member || member is not MethodMember methods) return found;
        var arguments = body.Contents.ArgumentsOf(type);
        foreach (var method in methods.Methods)
        {
            if (method.Parameters.Count != sides.Count) continue;
            var parameters = method.Parameters.Select(parameter => body.Table().Fill(parameter.Type, arguments));
            var fits = true;
            for (var i = 0; i < sides.Count; i++)
                if (!Conversions.Can(body, sides[i], parameters[i])) fits = false;
            if (fits) found.Add(new WrittenOperator(method, arguments, parameters, body.Table().Fill(method.Result, arguments)));
        }
        return found;
    }
}

record struct WrittenOperator(Method Method, List<TypeId> Arguments, List<TypeId> Parameters, TypeId Result);

record struct Pair(Typed Left, Typed Right)
{
    public List<Typed> Both() => [Left, Right];
}
