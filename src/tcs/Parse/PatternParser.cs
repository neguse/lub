using Common;
using Syntax;

namespace Parse;

static class PatternParser
{
    // named_type ('or' named_type)* | named_type name | '{' '}' name, behind `is`
    public static Question ReadQuestion(Tokens tokens)
    {
        switch (tokens.Kind())
        {
            case TokenKind.OpenBrace: return ReadSome(tokens);
            case TokenKind.Null: tokens.Fail("a value that is not there is asked for with x == null or x != null"); break;
            case TokenKind.Name:
                if (tokens.Ahead(1) == TokenKind.Dot) tokens.Fail(NoValue);
                break;
            case TokenKind.Var: tokens.Fail("behind is stands a type or { } and a name; a new name is made with var x = ...;"); break;
            case TokenKind.Not: tokens.Fail("behind is stands at most one not"); break;
            default:
                if (IsValue(tokens.Kind())) tokens.Fail(NoValue);
                RefuseCondition(tokens);
                break;
        }
        var cases = ReadCases(tokens);
        if (tokens.Is(TokenKind.Or)) tokens.Fail("behind this `or` stands a type, without a name");
        return cases;
    }

    const string NoValue = "is asks for a case of a union or for { }; a value is compared with ==";
    const string NoName = "a pattern in an `or` gives no name to what it finds";

    static bool IsValue(TokenKind kind) => kind switch
    {
        TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.CharacterLiteral or TokenKind.StringLiteral or TokenKind.InterpolationStart => true,
        TokenKind.True or TokenKind.False or TokenKind.Null or TokenKind.Minus => true,
        _ => false,
    };

    static void RefuseCondition(Tokens tokens)
    {
        if (tokens.Is(TokenKind.Less) || tokens.Is(TokenKind.LessEqual) || tokens.Is(TokenKind.Greater) || tokens.Is(TokenKind.GreaterEqual))
            tokens.Fail("there are no patterns with < and >; write if or ? :");
        if (tokens.Is(TokenKind.OpenBracket)) tokens.Fail("there are no patterns for a List; write if or ? :");
    }

    // '{' '}' name
    static SomePattern ReadSome(Tokens tokens)
    {
        tokens.Expect(TokenKind.OpenBrace);
        if (!tokens.Is(TokenKind.CloseBrace)) tokens.Fail("between these { } stands nothing; the parts are read from the name behind them");
        tokens.Expect(TokenKind.CloseBrace);
        if (!tokens.Is(TokenKind.Name) && !Tokens.IsWord(tokens.Kind())) tokens.Fail("behind { } stands a name; whether there is something is asked with x != null");
        return new SomePattern(tokens.NewName("a name"));
    }

    // name | '_'
    public static Name ReadDesignation(Tokens tokens)
    {
        var token = tokens.Now();
        return tokens.Take(TokenKind.Underscore) ? new Name(tokens.Of(token), "_") : tokens.NewName("a name or _");
    }

    static CasePattern ReadCases(Tokens tokens)
    {
        List<TypeSyntax> cases = [TypeParser.ReadNamedType(tokens)];
        if (tokens.Is(TokenKind.OpenBracket)) TypeParser.RefuseArray(tokens);
        if (tokens.Is(TokenKind.Underscore)) tokens.Fail("a type alone asks the same; leave out the _");
        if (tokens.Is(TokenKind.Name))
        {
            var name = tokens.NewName("a name");
            if (tokens.Is(TokenKind.Or)) tokens.Fail(NoName);
            return new CasePattern(cases, name);
        }
        while (tokens.Is(TokenKind.Or) && IsCase(tokens, tokens.Position() + 1))
        {
            _ = tokens.Next();
            cases.Add(TypeParser.ReadNamedType(tokens));
        }
        return new CasePattern(cases, null);
    }

    // Whether token number `from` begins a type with no name behind it.
    static bool IsCase(Tokens tokens, int from)
    {
        if (TypeParser.BehindNamed(tokens, from) is not { } end) return false;
        var next = tokens.KindAt(end);
        return next != TokenKind.Name && !(tokens.KindAt(from) == TokenKind.Name && tokens.KindAt(from + 1) == TokenKind.Dot);
    }

    // ---- In a switch

    // alternative ('or' alternative)*. The types that follow one another in it are one CasePattern.
    public static PatternSyntax ReadPattern(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Deeper();
        var pattern = ReadAlternative(tokens);
        var steps = 1;
        while (tokens.Is(TokenKind.Or))
        {
            if (tokens.Ahead(1) == TokenKind.Minus && !IsLiteral(tokens.Ahead(-1)))
                tokens.Refuse(tokens.Of(tokens.Now()), "C# reads this `or` as a name, because a - comes next; write the number below 0 first: -1 or Most");
            _ = tokens.Next();
            if (GivesName(pattern)) tokens.Refuse(pattern.At, NoName);
            var right = ReadAlternative(tokens);
            if (GivesName(right)) tokens.Refuse(right.At, NoName);
            pattern = new PatternSyntax(tokens.Since(start), new OrPattern(pattern, right));
            steps++;
            tokens.Deeper();
        }
        tokens.Higher(steps);
        return pattern;
    }

    // Whether C# knows that no name comes behind it. One does behind a type, and a constant with a name looks like a type.
    static bool IsLiteral(TokenKind kind) => IsValue(kind) || kind == TokenKind.Underscore;

    static bool GivesName(PatternSyntax pattern) => pattern.Form switch
    {
        Question question => question switch
        {
            CasePattern cases => cases.Gets != null,
            SomePattern => true,
        },
        AnyPattern any => any.Gets != null,
        TuplePattern tuple => tuple.Elements.Any(element => GivesName(element)),
        OrPattern or ConstantPattern => false,
    };

    static PatternSyntax ReadAlternative(Tokens tokens)
    {
        var start = tokens.Position();
        var form = ReadForm(tokens);
        return new PatternSyntax(tokens.Since(start), form);
    }

    static PatternForm ReadForm(Tokens tokens)
    {
        if (tokens.Take(TokenKind.Underscore)) return new AnyPattern(null);
        if (tokens.Take(TokenKind.Var))
        {
            if (tokens.Is(TokenKind.OpenParen)) tokens.Fail("each name has a var of its own: (var a, var b)");
            if (tokens.Is(TokenKind.Underscore)) tokens.Fail("what is not needed is _ alone, without var");
            return new AnyPattern(tokens.NewName("a name"));
        }
        if (tokens.Is(TokenKind.OpenParen)) return ReadTuple(tokens);
        if (tokens.Is(TokenKind.OpenBrace))
        {
            Question some = ReadSome(tokens);
            return some;
        }
        if (tokens.Is(TokenKind.RealLiteral) || tokens.Is(TokenKind.Minus) && tokens.Ahead(1) == TokenKind.RealLiteral) tokens.Fail("a switch takes no float and no double; write if");
        if (tokens.Is(TokenKind.InterpolationStart)) tokens.Fail("a pattern is a constant; write \"...\"");
        if (TypeParser.IsBuiltIn(tokens.Kind()) && tokens.Ahead(1) == TokenKind.Dot) tokens.Fail($"give this constant of {tokens.Now().Text} a name of its own with const, and write that name");
        if (tokens.Is(TokenKind.Not)) tokens.Fail("there is no not in a switch; write _ behind all the others");
        RefuseCondition(tokens);
        if (IsValue(tokens.Kind()) || tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Dot) return new ConstantPattern(ExpressionParser.ReadConstant(tokens));
        Question cases = ReadCases(tokens);
        return cases;
    }

    // '(' pattern (',' pattern)+ ')'
    static TuplePattern ReadTuple(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        List<PatternSyntax> elements = [ReadPattern(tokens)];
        while (tokens.Take(TokenKind.Comma)) elements.Add(ReadPattern(tokens));
        tokens.Expect(TokenKind.CloseParen);
        if (elements.Count == 1) tokens.Refuse(tokens.Since(start), "a pattern in ( ) has two parts or more");
        return new TuplePattern(elements);
    }
}
