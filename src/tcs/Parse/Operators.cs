using Syntax;

namespace Parse;

// An operator between two values. The one with the higher Level binds first. It is made of so many Tokens.
record struct Infix(BinaryOperator Operator, int Level, int Tokens);

// = has no Operator, += has Add.
record struct Assignment(BinaryOperator? Operator, int Tokens);

static class Operators
{
    public const int LowestLevel = 1;
    public const int RelationalLevel = 7; // also of `is`

    // Whether a value can go on with it. Asked first, because behind most values stands no operator.
    public static bool CanBeInfix(TokenKind kind) => kind >= TokenKind.Plus && kind <= TokenKind.LessLess || kind == TokenKind.Is;

    // The operator that stands here, if one does.
    public static Infix? Ahead(Tokens tokens) => tokens.Kind() switch
    {
        TokenKind.BarBar => new Infix(BinaryOperator.OrElse, LowestLevel, 1),
        TokenKind.AmpersandAmpersand => new Infix(BinaryOperator.AndAlso, 2, 1),
        TokenKind.Bar => new Infix(BinaryOperator.Or, 3, 1),
        TokenKind.Caret => new Infix(BinaryOperator.Xor, 4, 1),
        TokenKind.Ampersand => new Infix(BinaryOperator.And, 5, 1),
        TokenKind.EqualEqual => new Infix(BinaryOperator.Equal, 6, 1),
        TokenKind.ExclamationEqual => new Infix(BinaryOperator.Unequal, 6, 1),
        TokenKind.Less => new Infix(BinaryOperator.Less, RelationalLevel, 1),
        TokenKind.LessEqual => new Infix(BinaryOperator.LessOrEqual, RelationalLevel, 1),
        TokenKind.Greater => Greater(tokens),
        TokenKind.GreaterEqual => new Infix(BinaryOperator.GreaterOrEqual, RelationalLevel, 1),
        TokenKind.LessLess => new Infix(BinaryOperator.ShiftLeft, 8, 1),
        TokenKind.Plus => new Infix(BinaryOperator.Add, 9, 1),
        TokenKind.Minus => new Infix(BinaryOperator.Subtract, 9, 1),
        TokenKind.Star => new Infix(BinaryOperator.Multiply, 10, 1),
        TokenKind.Slash => new Infix(BinaryOperator.Divide, 10, 1),
        TokenKind.Percent => new Infix(BinaryOperator.Remainder, 10, 1),
        _ => null,
    };

    // Whether it stands on the level of `is`.
    public static bool Compares(BinaryOperator op) =>
        op == BinaryOperator.Less || op == BinaryOperator.LessOrEqual || op == BinaryOperator.Greater || op == BinaryOperator.GreaterOrEqual;

    // > or >> or >>>, but not >>= and >>>=.
    static Infix? Greater(Tokens tokens)
    {
        if (AssignmentAhead(tokens) != null) return null;
        var count = GreaterCount(tokens);
        return count == 1 ? new Infix(BinaryOperator.Greater, RelationalLevel, 1)
            : count == 2 ? new Infix(BinaryOperator.ShiftRight, 8, 2)
            : new Infix(BinaryOperator.ShiftRightUnsigned, 8, 3);
    }

    // How many > stand here without a space, up to 3.
    static int GreaterCount(Tokens tokens)
    {
        var count = 1;
        while (count < 3 && tokens.Ahead(count) == TokenKind.Greater && tokens.IsJoined(count)) count++;
        return count;
    }

    public static Assignment? AssignmentAhead(Tokens tokens) => tokens.Kind() switch
    {
        TokenKind.Equal => new Assignment(null, 1),
        TokenKind.PlusEqual => new Assignment(BinaryOperator.Add, 1),
        TokenKind.MinusEqual => new Assignment(BinaryOperator.Subtract, 1),
        TokenKind.StarEqual => new Assignment(BinaryOperator.Multiply, 1),
        TokenKind.SlashEqual => new Assignment(BinaryOperator.Divide, 1),
        TokenKind.PercentEqual => new Assignment(BinaryOperator.Remainder, 1),
        TokenKind.AmpersandEqual => new Assignment(BinaryOperator.And, 1),
        TokenKind.BarEqual => new Assignment(BinaryOperator.Or, 1),
        TokenKind.CaretEqual => new Assignment(BinaryOperator.Xor, 1),
        TokenKind.LessLessEqual => new Assignment(BinaryOperator.ShiftLeft, 1),
        TokenKind.Greater => GreaterAssignment(tokens),
        _ => null,
    };

    // >>= is > and >=, and >>>= is >, > and >=.
    static Assignment? GreaterAssignment(Tokens tokens)
    {
        var count = GreaterCount(tokens);
        if (count > 2 || tokens.Ahead(count) != TokenKind.GreaterEqual || !tokens.IsJoined(count)) return null;
        return new Assignment(count == 1 ? BinaryOperator.ShiftRight : BinaryOperator.ShiftRightUnsigned, count + 1);
    }
}
