using Common;
using Syntax;

namespace Parse;

static class StatementParser
{
    // '{' statement* '}'
    public static BlockSyntax ReadBlock(Tokens tokens)
    {
        List<StatementSyntax> statements = [];
        tokens.Expect(TokenKind.OpenBrace);
        while (!EndsBlock(tokens)) statements.Add(ReadOne(tokens));
        tokens.Expect(TokenKind.CloseBrace);
        return new BlockSyntax(statements);
    }

    static bool EndsBlock(Tokens tokens) => tokens.Is(TokenKind.CloseBrace) || tokens.Is(TokenKind.End);
    static bool EndsSection(Tokens tokens) => EndsBlock(tokens) || tokens.Is(TokenKind.Case) || tokens.Is(TokenKind.Default);

    // A statement whose mistakes stay in it.
    static StatementSyntax ReadOne(Tokens tokens)
    {
        var start = tokens.Position();
        var statement = ReadStatement(tokens);
        tokens.GoOn(start);
        return statement;
    }

    // The statement of an if or a loop.
    static StatementSyntax ReadEmbedded(Tokens tokens)
    {
        if (EndsSection(tokens))
        {
            var at = tokens.Here();
            tokens.Refuse(at, "expected a statement");
            return new StatementSyntax(at, new BlockSyntax([]));
        }
        if (IsLabel(tokens)) tokens.Refuse(tokens.Of(tokens.Now()), "a loop with a name stands in a block; write { }");
        else if (IsDeclaration(tokens)) tokens.Refuse(tokens.Of(tokens.Now()), "a variable is made in a block; write { }");
        return ReadOne(tokens);
    }

    static StatementSyntax ReadStatement(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Deeper();
        var form = ReadForm(tokens);
        tokens.Higher(1);
        return new StatementSyntax(tokens.Since(start), form);
    }

    static StatementForm ReadForm(Tokens tokens)
    {
        var token = tokens.Now();
        switch (tokens.Kind())
        {
            case TokenKind.OpenBrace: return ReadBlock(tokens);
            case TokenKind.If: return ReadIf(tokens);
            case TokenKind.Switch: return ReadSwitch(tokens);
            case TokenKind.While or TokenKind.For or TokenKind.Foreach: return ReadLoop(tokens, null);
            case TokenKind.Break:
                _ = tokens.Next();
                return new BreakSyntax(ReadLabel(tokens));
            case TokenKind.Continue:
                _ = tokens.Next();
                return new ContinueSyntax(ReadLabel(tokens));
            case TokenKind.Return: return ReadReturn(tokens);
            case TokenKind.Throw:
                var thrown = ExpressionParser.ReadThrow(tokens);
                tokens.EndStatement();
                return thrown;
            case TokenKind.Semicolon:
                _ = tokens.Next();
                tokens.Refuse(tokens.Of(token), "a ; alone is no statement; write { }");
                return new BlockSyntax([]);
            case TokenKind.Foreign: return ReadForeign(tokens);
            case TokenKind.Using:
                tokens.Fail("there is no using in a method; what has an end is ended by a call");
                return new BlockSyntax([]);
            case TokenKind.Const:
                tokens.Fail("a const stands in a type; in a method write var");
                return new BlockSyntax([]);
            case TokenKind.Else:
                tokens.Fail("this else has no if in front");
                return new BlockSyntax([]);
            case TokenKind.Case or TokenKind.Default:
                tokens.Fail("case and default stand directly in the { } of a switch");
                return new BlockSyntax([]);
            default:
                if (IsLabel(tokens)) return ReadLabeled(tokens);
                if (IsMethod(tokens)) return RefuseMethod(tokens);
                if (IsDeclaration(tokens)) return ReadDeclaration(tokens);
                if (!ExpressionParser.BeginsValue(tokens.Kind()) && !tokens.Is(TokenKind.PlusPlus) && !tokens.Is(TokenKind.MinusMinus) && !tokens.Is(TokenKind.Underscore))
                    tokens.Fail("expected a statement");
                var action = ReadAction(tokens);
                tokens.EndStatement();
                return action;
        }
    }

    // ---- Variables

    static bool IsDeclaration(Tokens tokens)
    {
        if (tokens.Is(TokenKind.Var)) return true;
        if (TypeParser.IsBuiltIn(tokens.Kind())) return tokens.Ahead(1) != TokenKind.Dot;
        if (TypeParser.Behind(tokens, tokens.Position()) is not { } end) return false;
        if (tokens.Is(TokenKind.OpenParen) && tokens.IsCut(end)) return true;
        return tokens.KindAt(end) == TokenKind.Name || Tokens.IsWord(tokens.KindAt(end)) && tokens.KindAt(end + 1) == TokenKind.Equal;
    }

    // ('var' | type) name '=' expression ';' | 'var' '(' designation (',' designation)+ ')' '=' expression ';'
    static StatementForm ReadDeclaration(Tokens tokens)
    {
        if (!tokens.Is(TokenKind.Var) || tokens.Ahead(1) != TokenKind.OpenParen)
        {
            var local = ReadLocal(tokens);
            if (tokens.Is(TokenKind.Comma)) tokens.Fail(NoSecond);
            tokens.EndStatement();
            return local;
        }
        _ = tokens.Next();
        var names = ReadDesignations(tokens);
        tokens.Expect(TokenKind.Equal);
        var value = ExpressionParser.ReadExpression(tokens);
        tokens.EndStatement();
        return new DeconstructSyntax(names, value);
    }

    const string NoSecond = "a declaration makes one variable; write another one for the next";

    // ('var' | type) name '=' expression
    static LocalSyntax ReadLocal(Tokens tokens)
    {
        TypeSyntax? type = null;
        if (!tokens.Take(TokenKind.Var)) type = TypeParser.ReadType(tokens);
        var name = tokens.NewName("the name of the variable");
        if (tokens.Is(TokenKind.Comma)) tokens.Fail(NoSecond);
        if (tokens.Is(TokenKind.Semicolon))
        {
            tokens.Refuse(name.At, "a variable gets its value where it is made; write = and the value");
            return new LocalSyntax(name, type, new ExpressionSyntax(tokens.Here(), new NameSyntax("", TypeParser.NoArguments)));
        }
        tokens.Expect(TokenKind.Equal);
        return new LocalSyntax(name, type, ExpressionParser.ReadExpression(tokens));
    }

    // '(' designation (',' designation)+ ')'
    static List<Name> ReadDesignations(Tokens tokens)
    {
        var start = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        List<Name> names = [PatternParser.ReadDesignation(tokens)];
        while (tokens.Take(TokenKind.Comma)) names.Add(PatternParser.ReadDesignation(tokens));
        tokens.Expect(TokenKind.CloseParen);
        if (names.Count == 1) tokens.Refuse(tokens.Since(start), "a tuple has two parts or more");
        return names;
    }

    // ---- Assignments and calls

    // place assignment_operator expression | place ('++' | '--') | '_' '=' expression | call
    static StatementForm ReadAction(Tokens tokens)
    {
        var start = tokens.Position();
        var first = tokens.Now();
        if (tokens.Take(TokenKind.Underscore))
        {
            tokens.Expect(TokenKind.Equal);
            return new DiscardSyntax(ExpressionParser.ReadExpression(tokens));
        }
        if (tokens.Take(TokenKind.PlusPlus) || tokens.Take(TokenKind.MinusMinus))
            tokens.Refuse(tokens.Of(first), first.Kind == TokenKind.PlusPlus ? "the ++ stands behind: x++;" : "the -- stands behind: x--;");
        var value = ExpressionParser.ReadExpression(tokens);
        var isWhole = !tokens.IsParenthesized(start, value.At);
        if (Operators.AssignmentAhead(tokens) is { } assignment)
        {
            RefuseTarget(tokens, value, isWhole);
            for (var i = 0; i < assignment.Tokens; i++) _ = tokens.Next();
            return new AssignSyntax(value, assignment.Operator, ExpressionParser.ReadExpression(tokens));
        }
        var token = tokens.Now();
        if (tokens.Take(TokenKind.PlusPlus) || tokens.Take(TokenKind.MinusMinus))
        {
            RefuseTarget(tokens, value, isWhole);
            return new StepSyntax(value, token.Kind == TokenKind.PlusPlus ? BinaryOperator.Add : BinaryOperator.Subtract);
        }
        var isEnd = tokens.Is(TokenKind.Semicolon) || tokens.Is(TokenKind.CloseParen);
        if (isEnd && first.Kind != TokenKind.PlusPlus && first.Kind != TokenKind.MinusMinus && !(isWhole && value.Form is InvocationSyntax))
            tokens.Refuse(value.At, "a value alone is no statement; write a call or an assignment");
        return new CallSyntax(value);
    }

    // name | expression '.' name | expression '[' expression (',' expression)? ']'
    static void RefuseTarget(Tokens tokens, ExpressionSyntax target, bool isWhole)
    {
        if (target.Form is TupleSyntax) tokens.Refuse(target.At, "a tuple is taken apart into new variables: var (a, b) = ...;");
        else if (!isWhole || !(target.Form is NameSyntax or MemberSyntax or IndexSyntax))
            tokens.Refuse(target.At, "only a variable, a field or an element can get a value, and without ( ) around it");
    }

    // ---- if, switch, loops

    // '(' expression ')'
    static ExpressionSyntax ReadCondition(Tokens tokens)
    {
        var open = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        var condition = ExpressionParser.ReadExpression(tokens);
        tokens.Close(open);
        return condition;
    }

    static IfSyntax ReadIf(Tokens tokens)
    {
        tokens.Expect(TokenKind.If);
        var condition = ReadCondition(tokens);
        var then = ReadEmbedded(tokens);
        StatementSyntax? other = tokens.Take(TokenKind.Else) ? ReadEmbedded(tokens) : null;
        return new IfSyntax(condition, then, other);
    }

    // 'switch' '(' expression ')' '{' section+ '}'
    static SwitchSyntax ReadSwitch(Tokens tokens)
    {
        tokens.Expect(TokenKind.Switch);
        var open = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        var on = ExpressionParser.ReadExpression(tokens);
        if (tokens.Is(TokenKind.Comma)) tokens.Fail("a tuple has ( ) of its own: switch ((a, b))");
        tokens.Close(open);
        List<SectionSyntax> sections = [];
        tokens.Expect(TokenKind.OpenBrace);
        while (tokens.Is(TokenKind.Case) || tokens.Is(TokenKind.Default)) sections.Add(ReadSection(tokens));
        if (sections.Count == 0) tokens.Lack("case or default");
        for (var i = 0; i < sections.Count - 1; i++)
            if (IsRest(sections[i].Pattern)) tokens.Refuse(sections[i].Pattern.At, "default stands behind all the others");
        tokens.Expect(TokenKind.CloseBrace);
        return new SwitchSyntax(on, sections);
    }

    // ('case' pattern | 'default') ':' statement+
    static SectionSyntax ReadSection(Tokens tokens)
    {
        var start = tokens.Position();
        var pattern = new PatternSyntax(tokens.Of(tokens.Now()), new AnyPattern(null));
        if (!tokens.Take(TokenKind.Default))
        {
            tokens.Expect(TokenKind.Case);
            pattern = PatternParser.ReadPattern(tokens);
            if (IsRest(pattern)) tokens.Refuse(pattern.At, "in a switch with statements the rest is written default:");
        }
        tokens.Expect(TokenKind.Colon);
        var isWhole = !tokens.Failed();
        tokens.GoOn(start);
        List<StatementSyntax> statements = [];
        while (!EndsSection(tokens)) statements.Add(ReadOne(tokens));
        if (isWhole && statements.Count == 0) tokens.Refuse(tokens.Since(start), "a section of a switch has statements; one case can ask for several values: case 1 or 2:");
        return new SectionSyntax(pattern, statements);
    }

    static bool IsRest(PatternSyntax pattern) => pattern.Form is AnyPattern any && any.Gets == null;

    // Whether a loop with a name stands here, or what looks like one.
    static bool IsLabel(Tokens tokens) => tokens.Is(TokenKind.Name) && tokens.Ahead(1) == TokenKind.Colon;

    static StatementForm ReadLabeled(Tokens tokens)
    {
        var label = tokens.NewName("a name");
        tokens.Expect(TokenKind.Colon);
        if (tokens.Is(TokenKind.While) || tokens.Is(TokenKind.For) || tokens.Is(TokenKind.Foreach)) return ReadLoop(tokens, label);
        tokens.Refuse(label.At, "only a loop has a name");
        return ReadForm(tokens);
    }

    static StatementForm ReadLoop(Tokens tokens, Name? label)
    {
        if (tokens.Take(TokenKind.While))
        {
            var condition = ReadCondition(tokens);
            return new WhileSyntax(label, condition, ReadEmbedded(tokens));
        }
        return tokens.Is(TokenKind.For) ? ReadFor(tokens, label) : ReadForeach(tokens, label);
    }

    // 'for' '(' ('var' | type) name '=' expression ';' expression ';' step ')' embedded
    static ForSyntax ReadFor(Tokens tokens, Name? label)
    {
        tokens.Expect(TokenKind.For);
        var open = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        if (!IsDeclaration(tokens) && !tokens.IsCut(open + 2)) tokens.Fail($"{NoWord(tokens)}a for makes its own variable: for (var i = 0; i < 3; i++); all else is a while");
        var counter = ReadLocal(tokens);
        if (tokens.Is(TokenKind.Comma)) tokens.Fail(NoSecond);
        tokens.Expect(TokenKind.Semicolon);
        if (tokens.Is(TokenKind.Semicolon)) tokens.Fail("a for has a condition; a loop without one is a while (true)");
        var condition = ExpressionParser.ReadExpression(tokens);
        tokens.Expect(TokenKind.Semicolon);
        var start = tokens.Position();
        if (tokens.Is(TokenKind.CloseParen)) tokens.Fail("a for has a step; a loop without one is a while");
        var form = ReadAction(tokens);
        var step = new StatementSyntax(tokens.Since(start), form);
        if (tokens.Is(TokenKind.Comma)) tokens.Fail("a for has one step; write the others in its body");
        tokens.Close(open);
        return new ForSyntax(label, counter, condition, step, ReadEmbedded(tokens));
    }

    const string WithVar = "a foreach is written with var: foreach (var x in xs)";

    // What is said first about a word that only C# has.
    static string NoWord(Tokens tokens) => tokens.Is(TokenKind.Foreign) ? $"there is no {tokens.Now().Text}; " : "";

    // 'foreach' '(' 'var' (name | '(' designation (',' designation)+ ')') 'in' expression ')' embedded
    static ForeachSyntax ReadForeach(Tokens tokens, Name? label)
    {
        tokens.Expect(TokenKind.Foreach);
        var open = tokens.Position();
        tokens.Expect(TokenKind.OpenParen);
        List<Name> names = [];
        if (tokens.Is(TokenKind.Foreign)) tokens.Fail($"{NoWord(tokens)}{WithVar}");
        if (!tokens.Take(TokenKind.Var) && !tokens.Failed())
        {
            tokens.Refuse(tokens.Of(tokens.Now()), WithVar);
            if (tokens.Is(TokenKind.OpenParen)) tokens.SkipBrackets();
            else if (tokens.Ahead(1) != TokenKind.In) _ = TypeParser.ReadType(tokens);
            names.Add(tokens.Is(TokenKind.In) ? new Name(tokens.Here(), "") : tokens.NewName("the name of the variable"));
        }
        else if (tokens.Is(TokenKind.OpenParen)) names = ReadDesignations(tokens);
        else names.Add(tokens.NewName("the name of the variable"));
        tokens.Expect(TokenKind.In);
        var list = ExpressionParser.ReadExpression(tokens);
        tokens.Close(open);
        return new ForeachSyntax(label, names, list, ReadEmbedded(tokens));
    }

    // ---- Jumps

    // name? ';' behind break and continue
    static Name? ReadLabel(Tokens tokens)
    {
        Name? label = null;
        if (tokens.Is(TokenKind.Name)) label = tokens.NameHere();
        tokens.EndStatement();
        return label;
    }

    static ReturnSyntax ReadReturn(Tokens tokens)
    {
        tokens.Expect(TokenKind.Return);
        ExpressionSyntax? value = null;
        if (!tokens.Is(TokenKind.Semicolon) && !tokens.Is(TokenKind.CloseBrace)) value = ExpressionParser.ReadExpression(tokens);
        tokens.EndStatement();
        return new ReturnSyntax(value);
    }

    // ---- What only C# has

    // Words like try and lock with blocks behind them. What stands in the blocks is read, so that its mistakes are found as well.
    static BlockSyntax ReadForeign(Tokens tokens)
    {
        var token = tokens.Now();
        if (token.Text != "do" && tokens.Ahead(1) != TokenKind.OpenBrace && tokens.Ahead(1) != TokenKind.OpenParen) tokens.Fail(Words.Advice(token.Text));
        tokens.Refuse(tokens.Of(token), Words.Advice(token.Text));
        if (token.Text == "do" && tokens.Ahead(1) != TokenKind.OpenBrace)
        {
            _ = tokens.Next();
            _ = ReadOne(tokens);
        }
        else ReadForeignBlock(tokens);
        while (tokens.TextAhead(0) == "catch" || tokens.TextAhead(0) == "finally") ReadForeignBlock(tokens);
        if (token.Text == "do" && tokens.Is(TokenKind.While)) ReadForeignBlock(tokens);
        _ = tokens.Take(TokenKind.Semicolon);
        return new BlockSyntax([]);
    }

    static void ReadForeignBlock(Tokens tokens)
    {
        _ = tokens.Next();
        if (tokens.Is(TokenKind.OpenParen)) tokens.SkipBrackets();
        if (tokens.TextAhead(0) == "when")
        {
            _ = tokens.Next();
            if (tokens.Is(TokenKind.OpenParen)) tokens.SkipBrackets();
        }
        if (tokens.Is(TokenKind.OpenBrace)) _ = ReadBlock(tokens);
    }

    // type name '(' or void: a method in a method.
    static bool IsMethod(Tokens tokens)
    {
        if (tokens.Is(TokenKind.Void) || tokens.Is(TokenKind.Static)) return true;
        if (TypeParser.Behind(tokens, tokens.Position()) is not { } end || tokens.KindAt(end) != TokenKind.Name) return false;
        return tokens.KindAt(end + 1) == TokenKind.OpenParen || tokens.KindAt(end + 1) == TokenKind.Less;
    }

    static BlockSyntax RefuseMethod(Tokens tokens)
    {
        tokens.Refuse(tokens.Of(tokens.Now()), "a method stands in a type, not in another method");
        _ = tokens.Take(TokenKind.Static);
        if (!tokens.Take(TokenKind.Void)) _ = TypeParser.ReadType(tokens);
        _ = tokens.Take(TokenKind.Name);
        if (tokens.Is(TokenKind.Less)) _ = TypeParser.ReadArguments(tokens);
        if (!tokens.Is(TokenKind.OpenParen)) tokens.Lack("(");
        tokens.SkipBrackets();
        if (tokens.Is(TokenKind.OpenBrace)) return ReadBlock(tokens);
        tokens.Expect(TokenKind.Arrow);
        _ = ExpressionParser.ReadOutcome(tokens);
        tokens.EndStatement();
        return new BlockSyntax([]);
    }
}
