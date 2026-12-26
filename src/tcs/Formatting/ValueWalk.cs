using Parse;
using Syntax;

namespace Formatting;

// Types, expressions and patterns.
static class ValueWalk
{
    // ---- Types

    public static void Type(Sheet sheet, TypeSyntax type)
    {
        switch (type.Form)
        {
            case NamedType x:
                _ = sheet.Step();
                Arguments(sheet, x.Arguments);
                break;
            case MaybeType x:
                Type(sheet, x.Of);
                sheet.TakeClose(TokenKind.Question);
                break;
            case TupleType x:
                _ = sheet.Take(TokenKind.OpenParen);
                foreach (var element in x.Elements)
                {
                    Type(sheet, element.Type);
                    _ = sheet.Step();
                    Comma(sheet);
                }
                _ = sheet.Take(TokenKind.CloseParen);
                break;
        }
    }

    static void Arguments(Sheet sheet, List<TypeSyntax> arguments)
    {
        if (arguments.Count == 0) return;
        OpenAngle(sheet);
        foreach (var argument in arguments)
        {
            Type(sheet, argument);
            Comma(sheet);
        }
        sheet.TakeClose(TokenKind.Greater);
    }

    public static void OpenAngle(Sheet sheet)
    {
        var sign = sheet.Take(TokenKind.Less);
        sign.IsCloseBefore = true;
        sign.IsCloseBehind = true;
    }

    // The one that may stand behind an element.
    public static void Comma(Sheet sheet)
    {
        if (sheet.Is(TokenKind.Comma)) _ = sheet.Take(TokenKind.Comma);
    }

    // The one behind which the next element stands on a line of its own.
    static void BreakingComma(Sheet sheet)
    {
        if (sheet.Is(TokenKind.Comma)) sheet.Take(TokenKind.Comma).BreaksBehind = 1;
    }

    // ---- Expressions

    public static void Outcome(Sheet sheet, Outcome outcome)
    {
        switch (outcome)
        {
            case ExpressionSyntax x: Value(sheet, x); break;
            case ThrowSyntax x: Throw(sheet, x); break;
        }
    }

    public static void Throw(Sheet sheet, ThrowSyntax thrown)
    {
        _ = sheet.Take(TokenKind.Throw);
        _ = sheet.Take(TokenKind.New);
        _ = sheet.Step();
        sheet.TakeClose(TokenKind.OpenParen);
        Value(sheet, thrown.Text);
        _ = sheet.Take(TokenKind.CloseParen);
    }

    public static void Value(Sheet sheet, ExpressionSyntax value)
    {
        // The place of (x) is that of x.
        var parentheses = 0;
        while (sheet.Now().Start < value.At.Start)
        {
            _ = sheet.Take(TokenKind.OpenParen);
            parentheses++;
        }
        Form(sheet, value.Form);
        for (var i = 0; i < parentheses; i++) _ = sheet.Take(TokenKind.CloseParen);
    }

    static void Form(Sheet sheet, ExpressionForm form)
    {
        var first = sheet.Position();
        switch (form)
        {
            case NumberSyntax or CharacterSyntax or StringSyntax or BoolSyntax or NullSyntax or ThisSyntax: _ = sheet.Step(); break;
            case InterpolationSyntax x: Interpolation(sheet, x); break;
            case NameSyntax x:
                _ = sheet.Step();
                Arguments(sheet, x.TypeArguments);
                break;
            case MemberSyntax x:
                Value(sheet, x.Of);
                _ = sheet.Take(TokenKind.Dot);
                _ = sheet.Step();
                Arguments(sheet, x.TypeArguments);
                break;
            case IndexSyntax x:
                Value(sheet, x.Of);
                sheet.TakeClose(TokenKind.OpenBracket);
                foreach (var at in x.At)
                {
                    Value(sheet, at);
                    Comma(sheet);
                }
                _ = sheet.Take(TokenKind.CloseBracket);
                break;
            case InvocationSyntax x:
                Value(sheet, x.Method);
                Given(sheet, x.Arguments);
                break;
            case NewValueSyntax x:
                _ = sheet.Take(TokenKind.New);
                Type(sheet, x.Type);
                Given(sheet, x.Arguments);
                break;
            case NewObjectSyntax x:
                _ = sheet.Take(TokenKind.New);
                Type(sheet, x.Type);
                Settings(sheet, x.Settings, first, true);
                sheet.KeepLine(first);
                break;
            case WithSyntax x:
                Value(sheet, x.Of);
                _ = sheet.Take(TokenKind.With);
                Settings(sheet, x.Settings, first, false);
                sheet.KeepLine(first);
                break;
            case ListSyntax x: Items(sheet, x); break;
            case TupleSyntax x:
                _ = sheet.Take(TokenKind.OpenParen);
                foreach (var element in x.Elements)
                {
                    Value(sheet, element);
                    Comma(sheet);
                }
                _ = sheet.Take(TokenKind.CloseParen);
                break;
            case UnarySyntax x:
                var sign = sheet.Step();
                // Two of them would become one --.
                sign.IsCloseBehind = sign.Kind != TokenKind.Minus || !sheet.Is(TokenKind.Minus);
                Value(sheet, x.Of);
                break;
            case BinarySyntax x:
                Value(sheet, x.Left);
                Sign(sheet);
                Value(sheet, x.Right);
                break;
            case CoalesceSyntax x:
                Value(sheet, x.Of);
                _ = sheet.Take(TokenKind.QuestionQuestion);
                Outcome(sheet, x.Else);
                break;
            case ConditionalSyntax x:
                Value(sheet, x.Condition);
                _ = sheet.Take(TokenKind.Question);
                Outcome(sheet, x.Then);
                _ = sheet.Take(TokenKind.Colon);
                Outcome(sheet, x.Else);
                break;
            case SwitchExpressionSyntax x: _ = Switch(sheet, x); break;
            case IsSyntax x:
                Value(sheet, x.Of);
                _ = sheet.Take(TokenKind.Is);
                var pattern = sheet.Position();
                if (x.IsNot) _ = sheet.Take(TokenKind.Not);
                Question(sheet, x.Question, x.IsNot ? pattern : first);
                sheet.KeepLine(first);
                break;
            case CastSyntax x:
                _ = sheet.Take(TokenKind.OpenParen);
                Type(sheet, x.Type);
                sheet.Take(TokenKind.CloseParen).IsCloseBehind = true;
                Value(sheet, x.Of);
                break;
        }
    }

    // The operator between two values, or the one of an assignment: >> and >>= are more than one token.
    public static void Sign(Sheet sheet)
    {
        var sign = sheet.Step();
        while (sign.Kind == TokenKind.Greater && sheet.Now().Start == sign.End && (sheet.Is(TokenKind.Greater) || sheet.Is(TokenKind.GreaterEqual)))
        {
            sign.IsCloseBehind = true;
            sign = sheet.Step();
        }
    }

    static void Interpolation(Sheet sheet, InterpolationSyntax text)
    {
        var first = sheet.Position();
        _ = sheet.Take(TokenKind.InterpolationStart);
        foreach (var piece in text.Pieces)
        {
            switch (piece)
            {
                case string: _ = sheet.Take(TokenKind.InterpolationText); break;
                case Hole hole:
                    _ = sheet.Take(TokenKind.HoleStart);
                    Value(sheet, hole.Value);
                    if (sheet.Is(TokenKind.HoleFormat)) _ = sheet.Take(TokenKind.HoleFormat);
                    _ = sheet.Take(TokenKind.HoleEnd);
                    break;
            }
        }
        _ = sheet.Take(TokenKind.InterpolationEnd);
        sheet.KeepLine(first);
        sheet.KeepText(first);
    }

    // The arguments of a call.
    static void Given(Sheet sheet, List<ArgumentSyntax> arguments)
    {
        sheet.TakeClose(TokenKind.OpenParen);
        foreach (var argument in arguments)
        {
            if (argument.Name != null)
            {
                _ = sheet.Step();
                sheet.TakeClose(TokenKind.Colon);
            }
            switch (argument.Value)
            {
                case ExpressionSyntax x: Value(sheet, x); break;
                case LambdaSyntax x: Lambda(sheet, x); break;
            }
            Comma(sheet);
        }
        _ = sheet.Take(TokenKind.CloseParen);
    }

    static void Lambda(Sheet sheet, LambdaSyntax lambda)
    {
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        while (!sheet.Is(TokenKind.Arrow)) _ = sheet.Step();
        _ = sheet.Take(TokenKind.Arrow);
        var body = sheet.Align(first);
        // Where the { of a switch that is all of a lambda begins a line, it stays.
        if (lambda.Value.Form is SwitchExpressionSyntax choice && lambda.Value.At.Start == sheet.Now().Start) Switch(sheet, choice).StaysOnLine = true;
        else Value(sheet, lambda.Value);
        sheet.End(body);
        sheet.Release(anchor);
        sheet.KeepLine(first);
    }

    // The { } of a `new`, or of a `with`, whose expression begins with token number `from`.
    static void Settings(Sheet sheet, List<Setting> settings, int from, bool isNew)
    {
        var open = sheet.Position();
        var whole = sheet.Align(from);
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        foreach (var setting in settings)
        {
            var first = sheet.Position();
            _ = sheet.Step();
            _ = sheet.Take(TokenKind.Equal);
            Value(sheet, setting.Value);
            if (isNew) sheet.KeepLine(first);
            BreakingComma(sheet);
        }
        sheet.End(inside);
        _ = sheet.Take(TokenKind.CloseBrace);
        sheet.End(whole);
        sheet.KeepLine(open);
    }

    static void Items(Sheet sheet, ListSyntax list)
    {
        var open = sheet.Position();
        var before = sheet.Last();
        // -[1], which no program means, but C# writes a space here.
        if (before.Kind == TokenKind.Minus || before.Kind == TokenKind.Exclamation || before.Kind == TokenKind.Tilde) before.IsCloseBehind = false;
        var whole = sheet.Align(open - 1);
        _ = sheet.Take(TokenKind.OpenBracket);
        var inside = sheet.Indent();
        foreach (var item in list.Items)
        {
            if (item.IsSpread) _ = sheet.Take(TokenKind.DotDot);
            Value(sheet, item.Value);
            BreakingComma(sheet);
        }
        sheet.End(inside);
        _ = sheet.Take(TokenKind.CloseBracket);
        sheet.End(whole);
        sheet.KeepAll(open);
    }

    // Returns its {.
    static Spot Switch(Sheet sheet, SwitchExpressionSyntax choice)
    {
        var first = sheet.Position();
        Value(sheet, choice.On);
        _ = sheet.Take(TokenKind.Switch);
        var open = sheet.Position();
        var whole = sheet.Align(first);
        _ = sheet.Take(TokenKind.OpenBrace);
        var behind = sheet.Align(open);
        var inside = sheet.Indent();
        foreach (var arm in choice.Arms)
        {
            var start = sheet.Position();
            var anchor = sheet.Hold(start);
            Pattern(sheet, arm.Pattern, start);
            _ = sheet.Take(TokenKind.Arrow);
            Outcome(sheet, arm.Value);
            sheet.Release(anchor);
            sheet.KeepLine(start);
            BreakingComma(sheet);
        }
        sheet.End(inside);
        _ = sheet.Take(TokenKind.CloseBrace);
        sheet.End(behind);
        sheet.End(whole);
        sheet.KeepLine(first);
        sheet.KeepLine(open);
        return sheet.Spots[open];
    }

    // ---- Patterns

    // `from`: the first token of what the pattern is a part of.
    public static void Pattern(Sheet sheet, PatternSyntax pattern, int from)
    {
        switch (pattern.Form)
        {
            case Question x: Question(sheet, x, from); break;
            case ConstantPattern x: Value(sheet, x.Value); break;
            case OrPattern x:
                Pattern(sheet, x.Left, sheet.Position());
                _ = sheet.Take(TokenKind.Or);
                Pattern(sheet, x.Right, sheet.Position());
                break;
            case AnyPattern x:
                _ = sheet.Step();
                if (x.Gets != null) _ = sheet.Step();
                break;
            case TuplePattern x:
                var open = sheet.Position();
                _ = sheet.Take(TokenKind.OpenParen);
                var inside = sheet.Indent();
                foreach (var element in x.Elements)
                {
                    Pattern(sheet, element, sheet.Position());
                    Comma(sheet);
                }
                sheet.End(inside);
                _ = sheet.Take(TokenKind.CloseParen);
                sheet.KeepLine(open);
                break;
        }
    }

    static void Question(Sheet sheet, Question question, int from)
    {
        switch (question)
        {
            case CasePattern x:
                for (var i = 0; i < x.Cases.Count; i++)
                {
                    if (i > 0) _ = sheet.Take(TokenKind.Or);
                    Type(sheet, x.Cases[i]);
                }
                if (x.Gets != null) _ = sheet.Step();
                break;
            case SomePattern:
                Something(sheet, from);
                _ = sheet.Step();
                break;
        }
    }

    // { }
    static void Something(Sheet sheet, int from)
    {
        var open = sheet.Position();
        var whole = sheet.Align(from);
        whole.If = sheet.Condition;
        _ = sheet.Take(TokenKind.OpenBrace);
        var behind = sheet.Align(open);
        var inside = sheet.Indent();
        sheet.End(inside);
        _ = sheet.Take(TokenKind.CloseBrace);
        sheet.End(behind);
        // A region that would begin with its own base is none.
        if (from != open) sheet.End(whole);
        sheet.KeepLine(open);
        sheet.KeepLine(open - 1);
    }
}
