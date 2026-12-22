namespace Parse;

enum TokenKind
{
    End, // behind the last token, and all that a parser sees after a mistake (Tokens.Fail)
    Wrong, // the Lexer has reported it
    Name, Underscore, IntegerLiteral, RealLiteral, CharacterLiteral, StringLiteral,
    // $"hp {hp:F2}" is InterpolationStart, InterpolationText, HoleStart, the tokens of the value, HoleFormat, HoleEnd, InterpolationEnd.
    InterpolationStart, InterpolationText, HoleStart, HoleFormat, HoleEnd, InterpolationEnd,

    // Words of C# that TinyC# does not have (Words.Advice); a ForeignType is the name of a type.
    Foreign, ForeignType,
    Bool, Break, Byte, Case, Class, Const, Continue, Default, Double, Else, Enum, False, Float, For, Foreach, If, In, Int, Interface, Internal,
    Is, Long, Namespace, New, Not, Null, Operator, Or, Partial, Public, Readonly, Record, Required, Return, Static, String, Struct, Switch,
    This, Throw, True, Union, Using, Var, Void, Where, While, With,

    OpenBrace, CloseBrace, OpenBracket, CloseBracket, OpenParen, CloseParen,
    Dot, DotDot, Comma, Colon, Semicolon, Question, QuestionQuestion, Arrow,
    Plus, Minus, Star, Slash, Percent, Ampersand, Bar, Caret, Exclamation, Tilde,
    AmpersandAmpersand, BarBar, EqualEqual, ExclamationEqual, Less, LessEqual, Greater, GreaterEqual, LessLess,
    // There is no token `>>`: two of them can close two lists of type arguments. Operators.Ahead joins what stands without a space.
    PlusPlus, MinusMinus,
    Equal, PlusEqual, MinusEqual, StarEqual, SlashEqual, PercentEqual, AmpersandEqual, BarEqual, CaretEqual, LessLessEqual,
}

// Start and End count bytes. Text is a word or a number as it is written, a string or a piece of one as it is meant, "" for a sign. Code is
// the number of the character of a CharacterLiteral.
record struct Token(TokenKind Kind, int Start, int End, bool StartsLine, string Text, int Code);
