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
    public required List<int> Pairs; // what Pair says about these tokens
    // For a file that has been cut off (Parser.ParseUpTo): the first byte of the name behind which it ends, and those of the brackets that something closes in the
    // text behind it. null and none for a whole file.
    public int? Cut = null;
    public List<int> ClosedLater = [];
    List<Error> errors = [];
    int at = 0; // how many tokens have been read
    bool failed = false;
    int turned = -1; // where reading stopped the last time that it turned back (TurnBack)
    TokenKind kind = TokenKind.End; // always KindAt(at), which is asked many times for each token
    int depth = 0;

    public static Tokens Begin(int file, bool isLibrary, Lexed source)
    {
        var tokens = new Tokens { File = file, IsLibrary = isLibrary, Source = source, Pairs = Pair(source.Tokens) };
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
    // Whether the file has been cut off in front of token number `number`.
    public bool IsCut(int number) => Cut is { } name && number > 0 && Source.Tokens[number - 1].Start == name;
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

    // The bracket that closes the one at token number `open`. After a mistake between the two reading goes on behind the second, and where that is missing with
    // the block or the line that comes next. Where the first is missing, that is the mistake.
    public void Close(int open)
    {
        if (Source.Tokens[open].Kind != TokenKind.OpenParen) return;
        var closing = Closing(Source.Tokens[open].Kind);
        if (Take(closing)) return;
        Lack(Spelling(closing));
        if (Match(open) is { } end && end >= at) at = end + 1;
        else if (!Now().StartsLine && Now().Kind != TokenKind.OpenBrace) return;
        Resume();
    }

    // ---- Several with a , between them, in brackets

    // The bracket in front of them, by its number. null when there is none, and where it has been left alone.
    public int? Open(TokenKind bracket)
    {
        var number = at;
        Expect(bracket);
        if (Now().StartsLine && IsBelow(number)) Lack(Spelling(Closing(bracket)));
        return failed ? null : number;
    }

    // Whether another one follows the one that began at token number `start`, behind the bracket at token number `open`. A mistake stays in the one that has it.
    // Where nothing but the , is missing, at the end of a line, reading goes on.
    public bool Another(int open, int start)
    {
        var closing = Closing(Source.Tokens[open].Kind);
        if (!failed)
        {
            if (Take(TokenKind.Comma) && !(Now().StartsLine && IsBelow(open))) return true;
            if (Is(closing)) return false;
            if (TakeLine(open, int.MaxValue) || closing == TokenKind.CloseBrace && Is(TokenKind.Name) && Ahead(1) == TokenKind.Equal)
            {
                Refuse(Here(), "expected ,");
                return true;
            }
            Lack(Spelling(closing));
        }
        var stopped = at;
        var column = Source.ColumnAt(Source.Tokens[start].Start);
        var isBelow = IsBelow(open);
        Resume();
        if (OpenParen(start) is { } paren && Match(paren) is { } end && end >= at) GoTo(end + 1);
        else if (TurnBack(start, Least(open), column)) return true;
        while (Match(open) != at)
        {
            if (!isBelow && (Take(TokenKind.Comma) && !(Now().StartsLine && IsBelow(open)) || at > start && TakeLine(open, column))) return true;
            // The closing bracket is missing as well.
            var isBehind = Is(TokenKind.End) || Is(TokenKind.Semicolon) && closing != TokenKind.CloseBrace || Match(at) is { } other && other < open;
            if (isBelow || isBehind || Now().StartsLine && IsBelow(open))
            {
                GoTo(stopped);
                GiveUp();
                return false;
            }
            GoTo((IsOpening(kind) ? Match(at) ?? at : at) + 1);
        }
        return false;
    }

    // Whether the next token stands on a line that is no part of what the bracket at token number `open` holds: nothing closes that, and the line is indented no
    // further than its own. The line that somebody is writing can still become a part of it.
    bool IsBelow(int open) =>
        !IsClosed(open) && Column(at) <= Column(open) && Source.FirstOfLine(at) > open && !(Cut is { } name && LineOf(name) == LineOf(Now().Start));

    bool IsClosed(int open) => Match(open) != null || ClosedLater.Contains(Source.Tokens[open].Start);

    int LineOf(int place) => Lines.At(Source.LineStarts, place);

    // Whether one of several stands here, on a line of its own that begins no further to the right than `column`.
    bool TakeLine(int open, int column)
    {
        // Behind a line that ends where the file has no ; (Parser.EndLineBefore).
        var line = Is(TokenKind.Semicolon) && Now().Start == Now().End ? at + 1 : at;
        if (!BeginsLine(line, Least(open), column) || !CanBeOne(Source.Tokens[line].Kind)) return false;
        GoTo(line);
        return true;
    }

    // Those in brackets stand on lines that are indented further than this. Where nothing closes the bracket the next line can be the next statement.
    int Least(int open) => IsClosed(open) ? -1 : Column(open);

    // Whether it can be the first token of an argument, of what stands in a List, of an arm or of a `Name = value`.
    static bool CanBeOne(TokenKind kind) => ExpressionParser.BeginsValue(kind) || kind == TokenKind.Underscore || kind == TokenKind.DotDot || kind == TokenKind.Var;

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

    // Says what is wrong with something that has been understood. Reading goes on. When a mistake in it has been told, that is the one to begin with.
    public void Refuse(Place place, string text)
    {
        var isWrongInside = errors.Count > 0 && errors[errors.Count - 1].At.Start >= place.Start;
        if (!failed && !isWrongInside) errors.Add(new Error(place, text));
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

    // All mistakes of the file in the order of their places. One that begins in another one, or directly behind it, comes from it. On a line where a bracket
    // stands alone nobody knows what belongs to what, so that only the first one there is told.
    public List<Error> Errors()
    {
        var all = Source.Mistakes.Select(mistake => new Error(Between(mistake.Start, mistake.End), mistake.Text));
        foreach (var error in errors) all.Add(error);
        if (all.Count == 0) return all;
        var torn = TornLines();
        List<Error> once = [];
        foreach (var error in all.OrderBy(error => error.At.Start))
            if (once.Count == 0 || !ComesFrom(error.At.Start, once[once.Count - 1].At, torn)) once.Add(error);
        return once;
    }

    bool ComesFrom(int start, Place before, HashSet<int> torn) => before.End >= start || LineOf(before.Start) == LineOf(start) && torn.Contains(LineOf(start));

    // The lines with a bracket that stands alone.
    HashSet<int> TornLines()
    {
        HashSet<int> lines = [];
        for (var i = 0; i < Source.Tokens.Count; i++)
            if (IsBracket(Source.Tokens[i].Kind) && Match(i) == null) lines.Add(LineOf(Source.Tokens[i].Start));
        return lines;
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
        else if (TurnBack(start, -1, column)) return;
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

    // What began at token number `start` can have been left alone, like a `hp =`, and then it has taken the next line for a part of itself. Where a line on the way
    // is indented no further than `column`, but further than `least`, reading goes back to it. It does so once for each place where it stops, so that no text is
    // read again and again. When only the end is missing, all that is there made sense, and a list often stands in [ ] that are not indented.
    bool TurnBack(int start, int least, int column)
    {
        if (at <= turned || Now().End == Now().Start) return false;
        var number = start;
        while (number < at)
        {
            if (number > start && !IsOpening(Source.Tokens[number].Kind) && BeginsLine(number, least, column))
            {
                turned = at;
                GoTo(number);
                return true;
            }
            number = (IsOpening(Source.Tokens[number].Kind) && Match(number) is { } end && end < at ? end : number) + 1;
        }
        return false;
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
    bool BeginsAnew(int start, int column) => at > start && BeginsLine(at, -1, column);

    // Whether a line begins with token number `number` that does not go on with the one before, and that is indented further than `least` and no further than `most`.
    bool BeginsLine(int number, int least, int most) =>
        Source.Tokens[number].StartsLine && CanBegin(Source.Tokens[number].Kind) && Column(number) > least && Column(number) <= most;

    // Whether a statement or a member can begin with it. The others go on with what stands before them.
    static bool CanBegin(TokenKind kind) => kind switch
    {
        TokenKind.OpenBrace or TokenKind.Else or TokenKind.CloseParen or TokenKind.CloseBracket or TokenKind.Semicolon => false,
        TokenKind.Dot or TokenKind.Comma or TokenKind.Colon or TokenKind.Question or TokenKind.QuestionQuestion or TokenKind.Arrow or TokenKind.Is or TokenKind.With => false,
        TokenKind.Exclamation or TokenKind.Tilde => true,
        _ => !Operators.CanBeInfix(kind) && kind < TokenKind.Equal,
    };

    // How far the line of a token is indented, in bytes.
    int Column(int number) => Source.ColumnAt(Source.Tokens[Source.FirstOfLine(number)].Start);

    // ---- Brackets

    static bool IsOpening(TokenKind kind) => kind == TokenKind.OpenParen || kind == TokenKind.OpenBracket || kind == TokenKind.OpenBrace;
    static bool IsBracket(TokenKind kind) => kind >= TokenKind.OpenBrace && kind <= TokenKind.CloseParen;

    static TokenKind Closing(TokenKind open) => open switch
    {
        TokenKind.OpenParen => TokenKind.CloseParen,
        TokenKind.OpenBracket => TokenKind.CloseBracket,
        _ => TokenKind.CloseBrace,
    };

    // For each bracket the number of the one that belongs to it, -1 for one that stands alone and for all other tokens. What closes belongs to the last of its
    // kind that is open in the same { }, and those that have been opened behind that one stand alone.
    static List<int> Pair(List<Token> tokens)
    {
        var pairs = Lists.Repeat(-1, tokens.Count);
        List<int> open = [];
        for (var i = 0; i < tokens.Count; i++)
        {
            var kind = tokens[i].Kind;
            if (!IsBracket(kind)) continue;
            if (IsOpening(kind))
            {
                open.Add(i);
                continue;
            }
            var last = open.Count - 1;
            while (last >= 0 && Closing(tokens[open[last]].Kind) != kind && tokens[open[last]].Kind != TokenKind.OpenBrace) last--;
            if (last < 0 || Closing(tokens[open[last]].Kind) != kind) continue;
            pairs[open[last]] = i;
            pairs[i] = open[last];
            while (open.Count > last) open.RemoveAt(open.Count - 1);
        }
        return pairs;
    }

    // The number of the bracket that belongs to the one at token number `bracket`, also behind a mistake. null when that stands alone.
    public int? Match(int bracket) => Pairs[bracket] < 0 ? null : Pairs[bracket];

    // The first bytes of the brackets in front of byte `at` that something closes behind it.
    public List<int> ClosedBehind(int at)
    {
        List<int> starts = [];
        for (var i = 0; i < Source.Tokens.Count; i++)
            if (Match(i) is { } end && Source.Tokens[i].Start < at && Source.Tokens[end].Start >= at) starts.Add(Source.Tokens[i].Start);
        return starts;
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
