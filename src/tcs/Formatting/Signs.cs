using Parse;

namespace Formatting;

// What the rules say about a sign wherever it stands. What depends on the form it stands in, the walks add.
static class Signs
{
    public static bool IsCloseBefore(TokenKind kind) => kind switch
    {
        TokenKind.Comma or TokenKind.Semicolon or TokenKind.Dot or TokenKind.CloseParen or TokenKind.CloseBracket => true,
        TokenKind.PlusPlus or TokenKind.MinusMinus => true,
        TokenKind.InterpolationText or TokenKind.HoleStart or TokenKind.HoleFormat or TokenKind.HoleEnd or TokenKind.InterpolationEnd => true,
        TokenKind.End => true,
        _ => false,
    };

    public static bool IsCloseBehind(TokenKind kind) => kind switch
    {
        TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.Dot or TokenKind.HoleStart => true,
        _ => false,
    };

    public static int? BreaksBefore(TokenKind kind) => kind switch
    {
        TokenKind.OpenBrace or TokenKind.CloseBrace or TokenKind.Else or TokenKind.Case or TokenKind.Default => 1,
        _ => null,
    };

    public static int? BreaksBehind(TokenKind kind) => kind switch
    {
        TokenKind.OpenBrace => 1,
        TokenKind.Semicolon => 0,
        _ => null,
    };
}
