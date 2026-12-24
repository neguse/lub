using Common;
using Syntax;

namespace Parse;

// The tokens of one file and how far the parsers have read.
//
// After a mistake (Fail) every parser sees the end of the file until GoOn. So each of them comes back by itself, no matter how deep it stands,
// and one mistake gives one error. What could not be read is a name without text, "".
class Tokens
{
    public const int DeepestNesting = 200;
    // .NET takes names of 1023 bytes, and C# makes longer ones of some.
    const int LongestName = 255;

    public required int File;
    public required bool IsLibrary;
    public required Lexed Source;
    List<Error> errors = [];
    int at = 0; // how many tokens have been read
    bool failed = false;
    TokenKind kind = TokenKind.End; // always KindAt(at), which is asked many times for each token
    int depth = 0;

    public static Tokens Begin(int file, bool isLibrary, Lexed source)
    {
        var tokens = new Tokens { File = file, IsLibrary = isLibrary, Source = source };
        tokens.GoTo(0);
        return tokens;
    }

    // ---- Reading

    void GoTo(int number)
    {
        at = number;
        kind = KindAt(number);
    }

    // The number of the token that is read next.
    public int Position() => at;
    public Token Now() => Source.Tokens[at];
    public TokenKind KindAt(int number) => failed || number >= Source.Tokens.Count ? TokenKind.End : Source.Tokens[number].Kind;
    public TokenKind Kind() => kind;
    public TokenKind Ahead(int count) => KindAt(at + count);
    public string TextAhead(int count) => Ahead(count) == TokenKind.End ? "" : Source.Tokens[at + count].Text;
    public bool Is(TokenKind wanted) => kind == wanted;
    public bool Failed() => failed;
    // Whether nothing stands between the token `count` steps ahead and the one before it.
    public bool IsJoined(int count) => Source.Tokens[at + count - 1].End == Source.Tokens[at + count].Start;
    // The `///` lines in front of the next token.
    public string Doc() => Source.Docs.GetOrNull(at) ?? "";

    public Token Next()
    {
        var token = Now();
        if (!Is(TokenKind.End)) GoTo(at + 1);
        return token;
    }

    public bool Take(TokenKind wanted)
    {
        if (!Is(wanted)) return false;
        GoTo(at + 1);
        return true;
    }

    public void Expect(TokenKind wanted)
    {
        if (!Take(wanted)) Lack(Spelling(wanted));
    }

    // The one that stands here.
    public Name NameHere()
    {
        var token = Next();
        return new Name(Of(token), token.Text);
    }

    public Name ExpectName(string what)
    {
        if (Is(TokenKind.Name)) return NameHere();
        var token = Now();
        if (token.Kind == TokenKind.Underscore) Fail($"expected {what}; _ is no name");
        else if (IsWord(token.Kind) && !token.StartsLine) Fail($"expected {what}; {token.Text} is a word of C# and no name");
        else Stop(Here(), $"expected {what}");
        return new Name(Here(), "");
    }

    // A name that is made here; ExpectName also reads those that are looked up.
    public Name NewName(string what)
    {
        var name = ExpectName(what);
        if (name.Text.Contains("__")) Refuse(name.At, $"{name.Text} has two _ in a row; C# keeps such names for itself");
        else if (name.Text.ByteCount() > LongestName) Refuse(name.At, $"a name has at most {LongestName} letters");
        return name;
    }

    public static bool IsWord(TokenKind kind) => kind >= TokenKind.Foreign && kind <= TokenKind.With;

    // The ; at the end of a statement or a member. Where nothing but the ; is missing, reading goes on. In front of a { more is missing.
    public void EndStatement()
    {
        if (Take(TokenKind.Semicolon)) return;
        if (Now().StartsLine && !Is(TokenKind.OpenBrace) || Is(TokenKind.CloseBrace) || Is(TokenKind.End)) Refuse(Here(), "expected ;");
        else Lack(";");
    }

    // The bracket that closes the one at token number `open`. After a mistake between the two reading goes on behind the second.
    // Where the first is missing, that is the mistake.
    public void Close(int open)
    {
        if (Source.Tokens[open].Kind != TokenKind.OpenParen) return;
        var closing = Closing(Source.Tokens[open].Kind);
        if (Take(closing)) return;
        Lack(Spelling(closing));
        if (Match(open) is not { } end || end < at) return;
        at = end + 1;
        Resume();
    }

    // ---- Places

    // All places of the tree and of the errors are made here.
    Place Between(int start, int end) => new Place(File, start, end);

    public Place Of(Token token) => Between(token.Start, token.End);

    // From token number `start` up to the last one that has been read.
    public Place Since(int start)
    {
        var first = Source.Tokens[start].Start;
        return Between(first, at > start ? Source.Tokens[at - 1].End : first);
    }

    // Whether the value that has been read from token number `start` on stands in ( ), which its place leaves out.
    public bool IsParenthesized(int start, Place value) => Source.Tokens[start].Start != value.Start;

    // Where something is missing: the next token, or behind the last one when the next one stands on another line.
    public Place Here()
    {
        var token = Now();
        if (at == 0 || !token.StartsLine && token.Kind != TokenKind.End) return Of(token);
        var end = Source.Tokens[at - 1].End;
        return Between(end, end);
    }

    // ---- Mistakes

    // Says what is wrong with something that has been understood. Reading goes on.
    public void Refuse(Place place, string text)
    {
        if (!failed) errors.Add(new Error(place, text));
    }

    // Says what is wrong with the token that stands here. Nobody knows how to go on.
    public void Fail(string text)
    {
        Stop(Is(TokenKind.End) ? Here() : Of(Now()), text);
    }

    // Says what is missing here. Nobody knows how to go on.
    public void Lack(string what)
    {
        var token = Now();
        var known = token.StartsLine ? null : Known(token);
        Stop(Here(), known ?? $"expected {what}");
    }

    void Stop(Place place, string text)
    {
        if (failed) return;
        if (Now().Kind != TokenKind.Wrong) errors.Add(new Error(place, text));
        GiveUp();
    }

    // What follows belongs to a mistake that has been told. It is stepped over like after a Fail.
    public void GiveUp()
    {
        failed = true;
        kind = TokenKind.End;
    }

    void Resume()
    {
        failed = false;
        GoTo(at);
    }

    // What is said about a token that C# has in many places and TinyC# in few or none.
    static string? Known(Token token) => token.Kind switch
    {
        TokenKind.Foreign or TokenKind.ForeignType => Words.Advice(token.Text),
        TokenKind.PlusPlus or TokenKind.MinusMinus => "x++ and x-- are statements and have no value",
        TokenKind.Equal => "an assignment is a statement and has no value",
        TokenKind.Arrow => "a lambda can stand only as an argument",
        TokenKind.Throw => "a throw stands as a statement, or behind =>, behind ?? and on both sides of ? :",
        TokenKind.Default => "there is no default; write the value itself",
        TokenKind.DotDot => "there are no ranges; write xs.Skip(a).Take(b)",
        TokenKind.HoleFormat => "a ? : in $\"...\" stands in ( )",
        _ => null,
    };

    // All mistakes of the file in the order of their places. One that begins in another one, or directly behind it, comes from it.
    public List<Error> Errors()
    {
        var all = Source.Mistakes.Select(mistake => new Error(Between(mistake.Start, mistake.End), mistake.Text));
        foreach (var error in errors) all.Add(error);
        List<Error> once = [];
        foreach (var error in all.OrderBy(error => error.At.Start))
            if (once.Count == 0 || once[once.Count - 1].At.End < error.At.Start) once.Add(error);
        return once;
    }

    // Goes on behind a mistake in the statement, the member or the type that began at token number `start`: at the next one, or at the } that
    // closes the block around it. Without a mistake nothing happens, but that at least one token has been read afterwards.
    public void GoOn(int start)
    {
        if (failed)
        {
            Resume();
            Skip(start);
        }
        if (at == start && !Is(TokenKind.End)) GoTo(at + 1);
    }

    void Skip(int start)
    {
        var column = Column(start);
        if (OpenParen(start) is { } paren && Match(paren) is { } end && end >= at) GoTo(end + 1);
        var open = 0; // braces that opened since `start`
        for (var i = start; i < at; i++)
        {
            if (KindAt(i) == TokenKind.OpenBrace) open++;
            if (KindAt(i) == TokenKind.CloseBrace && open > 0) open--;
        }
        while (!Is(TokenKind.End) && (open > 0 || !Is(TokenKind.CloseBrace) && !BeginsAnew(start, column)))
        {
            var last = Next().Kind;
            if (last == TokenKind.OpenBrace) open++;
            if (last == TokenKind.CloseBrace) open--;
            var isEnd = last == TokenKind.Semicolon || last == TokenKind.CloseBrace && Now().StartsLine && CanBegin(kind);
            if (open == 0 && isEnd) return;
        }
    }

    // The number of the first ( or [ since token number `start` that is still open.
    int? OpenParen(int start)
    {
        var parens = 0;
        int? first = null;
        for (var i = start; i < at; i++)
        {
            var other = KindAt(i);
            if (other == TokenKind.OpenParen || other == TokenKind.OpenBracket)
            {
                if (parens == 0) first = i;
                parens++;
            }
            if ((other == TokenKind.CloseParen || other == TokenKind.CloseBracket) && parens > 0)
            {
                parens--;
                if (parens == 0) first = null;
            }
        }
        return first;
    }

    // Whether the next token begins something new: it is the first of its line, and stands no further to the right than the last beginning.
    bool BeginsAnew(int start, int column) => at > start && Now().StartsLine && CanBegin(kind) && Column(at) <= column;

    // Whether a statement or a member can begin with it. The others go on with what stands before them.
    static bool CanBegin(TokenKind kind) => kind switch
    {
        TokenKind.OpenBrace or TokenKind.Else or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Semicolon => false,
        TokenKind.Dot or TokenKind.Comma or TokenKind.Colon or TokenKind.Question or TokenKind.QuestionQuestion or TokenKind.Arrow => false,
        _ => true,
    };

    // How far the line of a token is indented, in bytes.
    int Column(int number)
    {
        var first = number;
        while (first > 0 && !Source.Tokens[first].StartsLine) first--;
        return Source.ColumnAt(Source.Tokens[first].Start);
    }

    // ---- Brackets

    static TokenKind Closing(TokenKind open) => open switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket => TokenKind.CloseBracket,
        _ => TokenKind.CloseBrace,
    };

    // The number of the token that closes the bracket at token number `open`, looked up also behind a mistake. null when nothing closes it.
    public int? Match(int open)
    {
        var parens = 0; // ( and [
        var braces = 0;
        for (var i = open; i < Source.Tokens.Count; i++)
        {
            var other = Source.Tokens[i].Kind;
            if (other == TokenKind.OpenBrace) braces++;
            if (other == TokenKind.CloseBrace) braces--;
            if (braces == 0 && (other == TokenKind.OpenParen || other == TokenKind.OpenBracket)) parens++;
            if (braces == 0 && (other == TokenKind.CloseParen || other == TokenKind.CloseBracket)) parens--;
            if (braces == 0 && parens == 0) return i;
            if (braces < 0) return null;
        }
        return null;
    }

    // Steps over the bracket that stands here and all up to the one that closes it.
    public void SkipBrackets()
    {
        if (failed) return;
        if (Match(at) is { } end) GoTo(end + 1);
        else Fail($"there is no {Spelling(Closing(kind))} to this");
    }

    // ---- Depth

    // One step down in the tree. The layers behind walk it with functions that call themselves, so it can not be of any depth.
    public void Deeper()
    {
        depth++;
        if (depth > DeepestNesting) Fail("this is nested too deeply");
    }

    public void Higher(int steps)
    {
        depth -= steps;
    }

    static string Spelling(TokenKind kind) => kind switch
    {
        TokenKind.OpenBrace => "{",
        TokenKind.CloseBrace => "}",
        TokenKind.OpenParen => "(",
        TokenKind.CloseParen => ")",
        TokenKind.OpenBracket => "[",
        TokenKind.CloseBracket => "]",
        TokenKind.Less => "<",
        TokenKind.Greater => ">",
        TokenKind.Colon => ":",
        TokenKind.Equal => "=",
        TokenKind.Arrow => "=>",
        TokenKind.Dot => ".",
        TokenKind.Semicolon => ";",
        TokenKind.InterpolationStart => "$\"",
        TokenKind.HoleStart => "{",
        TokenKind.HoleEnd => "}",
        TokenKind.InterpolationEnd => "\"",
        _ => Words.Of(kind),
    };
}
