using Common;
using Syntax;

namespace Parse;

static class ExpressionParser
{
    // ---- From the operators that bind last to those that bind first

    // expression | throw
    public static Outcome ReadOutcome(Tokens tokens) => tokens.Is(TokenKind.Throw) ? ReadThrow(tokens) : ReadExpression(tokens);

    // 'throw' 'new' 'Exception' '(' expression ')'
    public static ThrowSyntax ReadThrow(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Expect(TokenKind.Throw);
        if (!tokens.Take(TokenKind.New) || tokens.Now().Text != "Exception" || !tokens.Take(TokenKind.Name) || !tokens.Take(TokenKind.OpenParen))
            tokens.Fail("a throw is written throw new Exception(\"why\")");
        var text = ReadExpression(tokens);
        tokens.Expect(TokenKind.CloseParen);
        return new ThrowSyntax(tokens.Since(start), text);
    }

    // coalesce ('?' outcome ':' outcome)?
    public static ExpressionSyntax ReadExpression(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Deeper();
        var value = ReadCoalesce(tokens);
        if (tokens.Take(TokenKind.Question))
        {
            var then = ReadOutcome(tokens);
            tokens.Expect(TokenKind.Colon);
            var other = ReadOutcome(tokens);
            value = new ExpressionSyntax(tokens.Since(start), new ConditionalSyntax(value, then, other));
        }
        tokens.Higher(1);
        return value;
    }

    // or_else ('??' (coalesce | throw))?
    static ExpressionSyntax ReadCoalesce(Tokens tokens)
    {
        var start = tokens.Position();
        var value = ReadBinary(tokens, Operators.LowestLevel);
        if (!tokens.Take(TokenKind.QuestionQuestion)) return value;
        tokens.Deeper();
        Outcome other = tokens.Is(TokenKind.Throw) ? ReadThrow(tokens) : ReadCoalesce(tokens);
        tokens.Higher(1);
        return new ExpressionSyntax(tokens.Since(start), new CoalesceSyntax(value, other));
    }

    // From or_else down to multiplicative: the operators from a level on, those of one level from left to right.
    static ExpressionSyntax ReadBinary(Tokens tokens, int level)
    {
        var start = tokens.Position();
        var value = ReadChoice(tokens);
        var steps = 0;
        while (Operators.CanBeInfix(tokens.Kind()) && ReadOperation(tokens, value, level) is { } form)
        {
            value = new ExpressionSyntax(tokens.Since(start), form);
            steps++;
            tokens.Deeper();
            if (Compares(form) && GoesOnComparing(tokens))
                tokens.Refuse(tokens.Of(tokens.Now()), form is IsSyntax ? "write ( ) around the is in front of this operator" : "a comparison gives a bool, which is not compared again; write a < b && b < c");
        }
        tokens.Higher(steps);
        return value;
    }

    static bool Compares(ExpressionForm form) => form switch
    {
        IsSyntax => true,
        BinarySyntax binary => Operators.Compares(binary.Operator),
        _ => false,
    };

    // Behind a pattern C# reads no such operator, or takes it for a part of the pattern.
    static bool GoesOnComparing(Tokens tokens) => tokens.Is(TokenKind.Is) || Operators.Ahead(tokens) is { } infix && infix.Level >= Operators.RelationalLevel;

    // The operator that stands here and what stands to its right, or null when none from this level on does.
    static ExpressionForm? ReadOperation(Tokens tokens, ExpressionSyntax left, int level)
    {
        if (level <= Operators.RelationalLevel && tokens.Is(TokenKind.Is)) return ReadIs(tokens, left);
        if (Operators.Ahead(tokens) is not { } infix || infix.Level < level) return null;
        for (var i = 0; i < infix.Tokens; i++) _ = tokens.Next();
        return new BinarySyntax(infix.Operator, left, ReadBinary(tokens, infix.Level + 1));
    }

    // 'is' question | 'is' 'not' single
    static IsSyntax ReadIs(Tokens tokens, ExpressionSyntax of)
    {
        tokens.Expect(TokenKind.Is);
        var start = tokens.Position();
        var isNot = tokens.Take(TokenKind.Not);
        var question = PatternParser.ReadQuestion(tokens);
        if (isNot && question is CasePattern cases && cases.Cases.Count > 1)
        {
            var names = cases.Cases.Select(type => type.Form is NamedType named ? named.Name : "");
            tokens.Refuse(tokens.Since(start), $"C# reads `not {names.Join(" or ")}` as `(not {names[0]}) or ...`; write `x is not {names.Join(" && x is not ")}`");
        }
        return new IsSyntax(of, isNot, question);
    }

    // unary ('switch' '{' arm (',' arm)* ','? '}' | 'with' '{' setting (',' setting)* ','? '}')*
    static ExpressionSyntax ReadChoice(Tokens tokens)
    {
        var start = tokens.Position();
        var value = ReadUnary(tokens);
        var steps = 0;
        while (tokens.Is(TokenKind.Switch) || tokens.Is(TokenKind.With))
        {
            ExpressionForm form = tokens.Is(TokenKind.Switch) ? ReadSwitch(tokens, value) : ReadWith(tokens, value);
            value = new ExpressionSyntax(tokens.Since(start), form);
            steps++;
            tokens.Deeper();
        }
        tokens.Higher(steps);
        return value;
    }

    static SwitchExpressionSyntax ReadSwitch(Tokens tokens, ExpressionSyntax on)
    {
        tokens.Expect(TokenKind.Switch);
        List<ArmSyntax> arms = [];
        if (tokens.Open(TokenKind.OpenBrace) is not { } open) return new SwitchExpressionSyntax(on, arms);
        while (!tokens.Is(TokenKind.CloseBrace) || arms.Count == 0)
        {
            var start = tokens.Position();
            var pattern = PatternParser.ReadPattern(tokens);
            tokens.Expect(TokenKind.Arrow);
            arms.Add(new ArmSyntax(pattern, ReadOutcome(tokens)));
            if (!tokens.Another(open, start)) break;
        }
        tokens.Expect(TokenKind.CloseBrace);
        return new SwitchExpressionSyntax(on, arms);
    }

    static WithSyntax ReadWith(Tokens tokens, ExpressionSyntax of)
    {
        tokens.Expect(TokenKind.With);
        var start = tokens.Position();
        var settings = ReadSettings(tokens);
        if (settings.Count == 0) tokens.Refuse(tokens.Since(start), "a with changes at least one part");
        return new WithSyntax(of, settings);
    }

    // '{' (setting (',' setting)* ','?)? '}'
    static List<Setting> ReadSettings(Tokens tokens)
    {
        List<Setting> settings = [];
        if (tokens.Open(TokenKind.OpenBrace) is not { } open) return settings;
        var isTold = false;
        while (!tokens.Is(TokenKind.CloseBrace))
        {
            var start = tokens.Position();
            var isSetting = tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Equal;
            // Who writes a List or a Dictionary like this hears it once.
            if (!isSetting && isTold) tokens.GiveUp();
            isTold = isTold || !isSetting;
            var name = ReadSettingName(tokens);
            tokens.Expect(TokenKind.Equal);
            settings.Add(new Setting(name, ReadExpression(tokens)));
            if (!tokens.Another(open, start)) break;
        }
        tokens.Expect(TokenKind.CloseBrace);
        return settings;
    }

    // The name in front of a =. It is in the tree also where no = follows: an editor asks which names can stand there.
    static Name ReadSettingName(Tokens tokens)
    {
        var token = tokens.Now();
        if (tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Equal) return tokens.NameHere();
        tokens.Fail("in these { } stands `Name = value`; a List is written [a, b], and a Dictionary [(key, value)]");
        return token.Kind == TokenKind.Name ? new Name(tokens.Of(token), token.Text) : new Name(tokens.Here(), "");
    }

    // ('-' | '!' | '~') unary | '(' number_type ')' unary | primary
    static ExpressionSyntax ReadUnary(Tokens tokens)
    {
        switch (tokens.Kind())
        {
            case TokenKind.Minus: return ReadSigned(tokens, UnaryOperator.Minus);
            case TokenKind.Exclamation: return ReadSigned(tokens, UnaryOperator.Not);
            case TokenKind.Tilde: return ReadSigned(tokens, UnaryOperator.Complement);
            case TokenKind.Plus:
                tokens.Refuse(tokens.Of(tokens.Now()), "there is no + in front of a value; leave it out");
                _ = tokens.Next();
                return ReadPrimary(tokens);
            case TokenKind.OpenParen:
                return IsCast(tokens) ? ReadCast(tokens) : ReadPrimary(tokens);
            default: return ReadPrimary(tokens);
        }
    }

    static ExpressionSyntax ReadSigned(Tokens tokens, UnaryOperator sign)
    {
        var start = tokens.Position();
        _ = tokens.Next();
        tokens.Deeper();
        // One more number stands below zero than above, so a number behind a minus is read together with it.
        var isNumber = sign == UnaryOperator.Minus && tokens.Is(TokenKind.IntegerLiteral) && !ContinuesValue(tokens.Ahead(1));
        var of = isNumber ? ReadInteger(tokens, true) : ReadUnary(tokens);
        tokens.Higher(1);
        return new ExpressionSyntax(tokens.Since(start), new UnarySyntax(sign, of));
    }

    // Whether a type stands here in ( ) that can be nothing else. (A)b is found by ReadPrimary, which knows what stands behind it.
    static bool IsCast(Tokens tokens)
    {
        if (TypeParser.Behind(tokens, tokens.Position() + 1) is not { } end || tokens.KindAt(end) != TokenKind.CloseParen) return false;
        var last = tokens.KindAt(end - 1);
        return last != TokenKind.Name && last != TokenKind.CloseParen && BeginsValue(tokens.KindAt(end + 1));
    }

    // Whether what stands in the ( ) that begin at token number `from` could be the name of a type: (v) and (a.B), but not (this.B), (F().B) or ((v)).
    static bool IsTypeInParentheses(Tokens tokens, int from) =>
        TypeParser.BehindNamed(tokens, from + 1) is { } end && tokens.KindAt(end) == TokenKind.CloseParen;

    static ExpressionSyntax ReadCast(Tokens tokens)
    {
        var start = tokens.Position();
        _ = tokens.Next();
        if (!tokens.Is(TokenKind.ForeignType) && !(TypeParser.IsNumber(tokens.Kind()) && tokens.Ahead(1) == TokenKind.CloseParen))
            tokens.Refuse(tokens.Of(tokens.Now()), NoCast);
        var type = TypeParser.ReadType(tokens);
        tokens.Expect(TokenKind.CloseParen);
        tokens.Deeper();
        var of = ReadUnary(tokens);
        tokens.Higher(1);
        return new ExpressionSyntax(tokens.Since(start), new CastSyntax(type, of));
    }

    // ---- Values and what stands directly behind them: .Name [ ] ( )

    static bool ContinuesValue(TokenKind kind) =>
        kind == TokenKind.Dot || kind == TokenKind.OpenBracket || kind == TokenKind.OpenParen || kind == TokenKind.Exclamation;

    static ExpressionSyntax ReadPrimary(Tokens tokens)
    {
        var start = tokens.Position();
        var value = ReadAtom(tokens);
        var isParenthesized = tokens.IsParenthesized(start, value.At);
        if (isParenthesized && value.Form is NameSyntax or MemberSyntax)
        {
            if (tokens.Is(TokenKind.With) && IsTypeInParentheses(tokens, start)) tokens.Refuse(tokens.Of(tokens.Now()), "C# reads a name in ( ) in front of with as a cast; take the ( ) away");
            else if (BeginsValue(tokens.Kind()) && !IsInfixToo(tokens.Kind())) tokens.Fail(NoCast);
        }
        if (tokens.Is(TokenKind.OpenParen) && (isParenthesized || !(value.Form is NameSyntax or MemberSyntax))) tokens.Fail(NoCall);
        var steps = 0;
        while (CanBeSuffix(tokens.Kind()) && ReadSuffix(tokens, value) is { } form)
        {
            value = new ExpressionSyntax(tokens.Since(start), form);
            steps++;
            tokens.Deeper();
        }
        tokens.Higher(steps);
        return value;
    }

    // Asked first, because most values have nothing behind them.
    static bool CanBeSuffix(TokenKind kind) => ContinuesValue(kind) || kind == TokenKind.Question;

    // What stands behind a value and belongs to it, or null when nothing does.
    static ExpressionForm? ReadSuffix(Tokens tokens, ExpressionSyntax value)
    {
        var token = tokens.Now();
        if (tokens.Is(TokenKind.Question) && tokens.Ahead(1) == TokenKind.Dot)
        {
            _ = tokens.Next();
            tokens.Refuse(tokens.Of(token), "there is no ?. ; write if (x is { } v)");
        }
        if (tokens.Take(TokenKind.Dot))
        {
            var name = tokens.ExpectName("the name of a field or a method");
            var start = tokens.Position();
            var types = ReadCallTypes(tokens);
            if (types.Count > 0 && tokens.Is(TokenKind.Dot)) tokens.Refuse(tokens.Since(start), "nothing stands in front of the name of a type");
            return new MemberSyntax(value, name, types);
        }
        if (tokens.Is(TokenKind.OpenBracket)) return new IndexSyntax(value, ReadIndex(tokens));
        if (tokens.Is(TokenKind.OpenParen))
        {
            if (!(value.Form is NameSyntax or MemberSyntax)) tokens.Fail(NoCall);
            return new InvocationSyntax(value, ReadArguments(tokens));
        }
        if (!tokens.Is(TokenKind.Exclamation) || BeginsValue(tokens.Ahead(1)) && !IsInfixToo(tokens.Ahead(1))) return null;
        _ = tokens.Next();
        tokens.Refuse(tokens.Of(token), "there is no ! behind a value; write if (x is { } v)");
        return value.Form;
    }

    const string NoCall = "what is called is a method, by its name";
    const string NoCast = "a cast makes only one kind of number out of another; ask with `x is Hit h` which case a union holds";

    // (a) - b takes b from a, and is no cast of -b.
    static bool IsInfixToo(TokenKind kind) => kind == TokenKind.OpenBracket || kind == TokenKind.Minus || kind == TokenKind.Plus;

    // Whether a value can begin with it.
    public static bool BeginsValue(TokenKind kind) => kind switch
    {
        TokenKind.Name or TokenKind.IntegerLiteral or TokenKind.RealLiteral or TokenKind.CharacterLiteral or TokenKind.StringLiteral => true,
        TokenKind.InterpolationStart or TokenKind.True or TokenKind.False or TokenKind.Null or TokenKind.This or TokenKind.New => true,
        TokenKind.OpenParen or TokenKind.OpenBracket or TokenKind.Minus or TokenKind.Exclamation or TokenKind.Tilde or TokenKind.Plus => true,
        _ => TypeParser.IsBuiltIn(kind),
    };

    // What a value that could not be read leaves behind.
    static ExpressionSyntax Missing(Tokens tokens) => new ExpressionSyntax(tokens.Here(), new NameSyntax("", TypeParser.NoArguments));

    static ExpressionSyntax ReadAtom(Tokens tokens)
    {
        var start = tokens.Position();
        var token = tokens.Now();
        switch (tokens.Kind())
        {
            case TokenKind.IntegerLiteral: return ReadInteger(tokens, false);
            case TokenKind.RealLiteral: return ReadWord(tokens, new NumberSyntax(token.Text));
            case TokenKind.CharacterLiteral: return ReadWord(tokens, new CharacterSyntax(token.Text.CodeAt(0)));
            case TokenKind.StringLiteral: return ReadWord(tokens, new StringSyntax(token.Text));
            case TokenKind.True: return ReadWord(tokens, new BoolSyntax(true));
            case TokenKind.False: return ReadWord(tokens, new BoolSyntax(false));
            case TokenKind.Null: return ReadWord(tokens, new NullSyntax());
            case TokenKind.This: return ReadWord(tokens, new ThisSyntax());
            case TokenKind.Name:
                if (token.Text == "from" && tokens.Ahead(1) == TokenKind.Name && tokens.Ahead(2) == TokenKind.In)
                    tokens.Fail("there are no queries; write xs.Where(x => ...).Select(x => ...)");
                if (token.Text == "from" && tokens.Ahead(1) == TokenKind.With) tokens.Refuse(tokens.Of(token), "C# reads from as the beginning of a query here; give it another name");
                _ = tokens.Next();
                var types = ReadCallTypes(tokens);
                return new ExpressionSyntax(tokens.Since(start), new NameSyntax(token.Text, types));
            case TokenKind.InterpolationStart: return ReadInterpolation(tokens);
            case TokenKind.OpenParen: return ReadParenthesized(tokens);
            case TokenKind.OpenBracket: return ReadList(tokens);
            case TokenKind.New: return ReadNew(tokens);
            default:
                if (TypeParser.IsBuiltIn(tokens.Kind()) && tokens.Ahead(1) == TokenKind.Dot) return ReadBuiltIn(tokens);
                tokens.Lack(token.Kind == TokenKind.Underscore ? "a value; _ is no name" : "a value");
                return Missing(tokens);
        }
    }

    // '-'? integer | character | string | 'true' | 'false' | 'null' | name '.' name, in a pattern
    public static ExpressionSyntax ReadConstant(Tokens tokens)
    {
        var start = tokens.Position();
        if (tokens.Take(TokenKind.Minus))
        {
            var number = ReadInteger(tokens, true);
            return new ExpressionSyntax(tokens.Since(start), new UnarySyntax(UnaryOperator.Minus, number));
        }
        if (!tokens.Is(TokenKind.Name)) return ReadAtom(tokens);
        var of = ReadAtom(tokens);
        tokens.Expect(TokenKind.Dot);
        var name = tokens.ExpectName("the name of a constant");
        return new ExpressionSyntax(tokens.Since(start), new MemberSyntax(of, name, TypeParser.NoArguments));
    }

    // A value that is one token.
    static ExpressionSyntax ReadWord(Tokens tokens, ExpressionForm form) => new ExpressionSyntax(tokens.Of(tokens.Next()), form);

    // int.MaxValue, float.IsNaN(x)
    static ExpressionSyntax ReadBuiltIn(Tokens tokens)
    {
        var token = tokens.Next();
        if (TypeParser.IsNumber(token.Kind)) return new ExpressionSyntax(tokens.Of(token), new NameSyntax(token.Text, TypeParser.NoArguments));
        tokens.Refuse(tokens.Of(token), token.Kind == TokenKind.ForeignType ? Words.Advice(token.Text) : $"there is no {tokens.TextAhead(1)} in {token.Text}; write $\"...\", xs.Join(\", \") or s == \"\"");
        return new ExpressionSyntax(tokens.Of(token), new NameSyntax("", TypeParser.NoArguments));
    }

    static ExpressionSyntax ReadInteger(Tokens tokens, bool isNegative)
    {
        if (!tokens.Is(TokenKind.IntegerLiteral))
        {
            tokens.Fail("behind this - stands a whole number");
            return Missing(tokens);
        }
        var token = tokens.Next();
        if (Fits(token.Text, isNegative)) return new ExpressionSyntax(tokens.Of(token), new NumberSyntax(token.Text));
        tokens.Refuse(tokens.Of(token), token.Text.EndsWith("L") ? "this number does not fit into a long" : "this number does not fit into an int; a long ends with L");
        return new ExpressionSyntax(tokens.Of(token), new NumberSyntax("0"));
    }

    // Counts downwards, because one more number stands below zero than above. C# joins the minus only with a number that is written in tens.
    static bool Fits(string text, bool isNegative)
    {
        var isHex = text.StartsWith("0x");
        var lowest = text.EndsWith("L") ? long.MinValue : (long)int.MinValue;
        var radix = isHex ? 16 : 10;
        var value = 0L;
        for (var i = isHex ? 2 : 0; i < text.ByteCount(); i++)
        {
            var digit = Lexer.HexDigit(text.ByteAt(i));
            if (digit < 0) continue; // a _ or the L
            if (value < (lowest + digit) / radix) return false;
            value = value * radix - digit;
        }
        return value > lowest || isNegative && !isHex;
    }

    const string TypeArguments = "C# reads this < as the beginning of type arguments; write ( ) around the comparison";

    // The type arguments of a method, F<int>(x), or of a type in front of a static method, Grid<int>.Make(3, 3, 0). C# takes a < as the
    // beginning of type arguments when what stands behind the > fits (standard, 6.2.5), so `F(a < b, c > (d))` has one argument.
    static List<TypeSyntax> ReadCallTypes(Tokens tokens)
    {
        if (!tokens.Is(TokenKind.Less) || TypeParser.BehindArguments(tokens, tokens.Position()) is not { } end) return TypeParser.NoArguments;
        var next = tokens.KindAt(end);
        // Cut off as a<b it can as well become a comparison.
        if (next == TokenKind.OpenParen || next == TokenKind.Dot || tokens.IsCut(end) && end > tokens.Position() + 2) return TypeParser.ReadArguments(tokens);
        if (next == TokenKind.OpenBracket) tokens.Fail(TypeArguments);
        return TypeParser.NoArguments;
    }

    // '[' expression (',' expression)? ']'
    static List<ExpressionSyntax> ReadIndex(Tokens tokens)
    {
        tokens.Expect(TokenKind.OpenBracket);
        if (tokens.Is(TokenKind.Caret)) tokens.Fail("there is no ^ that counts from the end; write xs[xs.Count - 1]");
        List<ExpressionSyntax> at = [ReadExpression(tokens)];
        if (tokens.Take(TokenKind.Comma)) at.Add(ReadExpression(tokens));
        tokens.Expect(TokenKind.CloseBracket);
        return at;
    }

    // '(' expression ')' | '(' expression (',' expression)+ ')'. The value in ( ) keeps its own place.
    static ExpressionSyntax ReadParenthesized(Tokens tokens)
    {
        var start = tokens.Position();
        if (IsLambda(tokens)) tokens.Fail("a lambda can stand only as an argument");
        tokens.Expect(TokenKind.OpenParen);
        List<ExpressionSyntax> elements = [ReadElement(tokens, true)];
        while (tokens.Take(TokenKind.Comma)) elements.Add(ReadElement(tokens, false));
        tokens.Expect(TokenKind.CloseParen);
        return elements.Count == 1 ? elements[0] : new ExpressionSyntax(tokens.Since(start), new TupleSyntax(elements));
    }

    static ExpressionSyntax ReadElement(Tokens tokens, bool isFirst)
    {
        if (tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Colon) tokens.Fail("the parts of a tuple get their names from its type; write only the values");
        if (TypeParser.IsNewVariable(tokens, isFirst)) tokens.Refuse(tokens.Of(tokens.Now()), TypeArguments);
        return ReadExpression(tokens);
    }

    // '[' (item (',' item)* ','?)? ']'
    static ExpressionSyntax ReadList(Tokens tokens)
    {
        var first = tokens.Position();
        List<ListItem> items = [];
        if (tokens.Open(TokenKind.OpenBracket) is { } open)
        {
            while (!tokens.Is(TokenKind.CloseBracket))
            {
                var start = tokens.Position();
                var isSpread = tokens.Take(TokenKind.DotDot);
                items.Add(new ListItem(isSpread, ReadExpression(tokens)));
                if (!tokens.Another(open, start)) break;
            }
            tokens.Expect(TokenKind.CloseBracket);
        }
        return new ExpressionSyntax(tokens.Since(first), new ListSyntax(items));
    }

    // 'new' named_type '(' arguments? ')' | 'new' named_type '{' (setting (',' setting)* ','?)? '}'
    static ExpressionSyntax ReadNew(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Expect(TokenKind.New);
        if (tokens.Is(TokenKind.OpenBracket)) tokens.Fail(NoArray);
        if (tokens.Is(TokenKind.OpenParen) || tokens.Is(TokenKind.OpenBrace)) tokens.Fail("behind new stands the type: new Cell(1, 2) or new Enemy { }");
        var type = TypeParser.ReadNamedType(tokens);
        if (tokens.Is(TokenKind.OpenBracket)) tokens.Fail(NoArray);
        if (tokens.Is(TokenKind.OpenBrace))
        {
            var settings = ReadSettings(tokens);
            return new ExpressionSyntax(tokens.Since(start), new NewObjectSyntax(type, settings));
        }
        if (!tokens.Is(TokenKind.OpenParen)) tokens.Fail("behind the type stands ( ) for a record struct or { } for a class");
        var arguments = ReadArguments(tokens);
        if (tokens.Is(TokenKind.OpenBrace)) tokens.Fail("there are no constructors; a class is made with new Enemy { Hp = 3 }");
        return new ExpressionSyntax(tokens.Since(start), new NewValueSyntax(type, arguments));
    }

    const string NoArray = "there are no arrays; write [a, b], Lists.Repeat(0, 10) or Grid<int>.Make(3, 3, 0)";

    // ---- Arguments

    // '(' (argument (',' argument)*)? ')'
    static List<ArgumentSyntax> ReadArguments(Tokens tokens)
    {
        List<ArgumentSyntax> arguments = [];
        if (tokens.Open(TokenKind.OpenParen) is not { } open) return arguments;
        var isMore = !tokens.Is(TokenKind.CloseParen);
        while (isMore)
        {
            var start = tokens.Position();
            arguments.Add(ReadArgument(tokens));
            isMore = tokens.Another(open, start);
        }
        tokens.Expect(TokenKind.CloseParen);
        return arguments;
    }

    // (name ':')? (expression | lambda)
    static ArgumentSyntax ReadArgument(Tokens tokens)
    {
        Name? name = null;
        if (tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Colon)
        {
            name = tokens.ExpectName("a name");
            tokens.Expect(TokenKind.Colon);
        }
        var word = tokens.Now();
        if (tokens.Take(TokenKind.In)) tokens.Refuse(tokens.Of(word), "there is no in; a value is handed over as it is");
        ArgumentValue value = IsLambda(tokens) ? ReadLambda(tokens) : ReadExpression(tokens);
        return new ArgumentSyntax(name, value);
    }

    static bool IsLambda(Tokens tokens)
    {
        if (tokens.Is(TokenKind.Name) || tokens.Is(TokenKind.Underscore)) return tokens.Ahead(1) == TokenKind.Arrow;
        return tokens.Is(TokenKind.OpenParen) && tokens.Match(tokens.Position()) is { } close && tokens.KindAt(close + 1) == TokenKind.Arrow;
    }

    // (name | '(' (name (',' name)*)? ')') '=>' expression
    static LambdaSyntax ReadLambda(Tokens tokens)
    {
        var start = tokens.Position();
        List<Name> parameters = [];
        if (!tokens.Take(TokenKind.OpenParen)) parameters.Add(tokens.NewName("the name of a parameter"));
        else
        {
            var hasTypes = false;
            while (!tokens.Is(TokenKind.CloseParen) || parameters.Count > 0)
            {
                if (IsLambdaType(tokens))
                {
                    var type = TypeParser.ReadType(tokens);
                    if (!hasTypes) tokens.Refuse(type.At, "the parameters of a lambda have no types; write only the names");
                    hasTypes = true;
                }
                parameters.Add(tokens.NewName("the name of a parameter"));
                if (!tokens.Take(TokenKind.Comma)) break;
            }
            tokens.Expect(TokenKind.CloseParen);
        }
        tokens.Expect(TokenKind.Arrow);
        if (!tokens.Is(TokenKind.OpenBrace))
        {
            var value = ReadExpression(tokens);
            return new LambdaSyntax(tokens.Since(start), parameters, value);
        }
        tokens.Refuse(tokens.Of(tokens.Now()), "a lambda is one expression; write a method and call it here");
        var missing = Missing(tokens);
        tokens.SkipBrackets();
        return new LambdaSyntax(tokens.Since(start), parameters, missing);
    }

    static bool IsLambdaType(Tokens tokens) => TypeParser.Behind(tokens, tokens.Position()) is { } end && tokens.KindAt(end) == TokenKind.Name;

    // ---- $"..."

    static ExpressionSyntax ReadInterpolation(Tokens tokens)
    {
        var start = tokens.Position();
        List<Piece> pieces = [];
        tokens.Expect(TokenKind.InterpolationStart);
        while (!tokens.Is(TokenKind.InterpolationEnd) && !tokens.Is(TokenKind.End))
        {
            var token = tokens.Now();
            if (tokens.Take(TokenKind.InterpolationText)) pieces.Add(token.Text);
            else pieces.Add(ReadHole(tokens));
        }
        tokens.Expect(TokenKind.InterpolationEnd);
        return new ExpressionSyntax(tokens.Since(start), new InterpolationSyntax(pieces));
    }

    // '{' expression (':' format)? '}'
    static Hole ReadHole(Tokens tokens)
    {
        tokens.Expect(TokenKind.HoleStart);
        var value = ReadExpression(tokens);
        if (tokens.Is(TokenKind.Comma)) tokens.Fail("there is no width in $\"...\"; C# counts it in UTF-16");
        var hole = new Hole(value, Format.None, 0);
        var token = tokens.Now();
        if (tokens.Take(TokenKind.HoleFormat))
        {
            if (ReadFormat(value, token.Text) is { } read) hole = read;
            else tokens.Refuse(tokens.Of(token), "a format is F, D or X and one or two digits, as in {x:F2}");
        }
        tokens.Expect(TokenKind.HoleEnd);
        return hole;
    }

    // ('F' | 'D' | 'X') digit digit?
    static Hole? ReadFormat(ExpressionSyntax value, string text)
    {
        var bytes = text.Utf8();
        if (bytes.Count < 2 || bytes.Count > 3) return null;
        var digits = 0;
        foreach (var b in bytes.Skip(1))
        {
            if (b < '0' || b > '9') return null;
            digits = digits * 10 + b - '0';
        }
        return (int)bytes[0] switch
        {
            'F' => new Hole(value, Format.Fixed, digits),
            'D' => new Hole(value, Format.Decimal, digits),
            'X' => new Hole(value, Format.Hex, digits),
            _ => null,
        };
    }
}
