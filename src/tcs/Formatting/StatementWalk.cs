using Parse;
using Syntax;

namespace Formatting;

static class StatementWalk
{
    // { ... } in a method or a statement that begins with token number `from`.
    public static void Block(Sheet sheet, BlockSyntax block, int from)
    {
        var open = sheet.Position();
        var anchor = sheet.Hold(from);
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        foreach (var statement in block.Statements) Statement(sheet, statement, sheet.Position());
        sheet.End(inside);
        sheet.Take(TokenKind.CloseBrace).BreaksBehind = 1;
        sheet.Release(anchor);
        sheet.KeepLine(open);
    }

    // `from`: where what a block here belongs to begins.
    static void Statement(Sheet sheet, StatementSyntax statement, int from)
    {
        if (statement.Form is BlockSyntax block)
        {
            Block(sheet, block, from);
            return;
        }
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        Form(sheet, statement.Form);
        sheet.Release(anchor);
        sheet.KeepLine(first);
    }

    static void Form(Sheet sheet, StatementForm form)
    {
        switch (form)
        {
            case BlockSyntax: break; // Statement has written it
            case LocalSyntax x:
                Local(sheet, x);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case DeconstructSyntax x:
                _ = sheet.Take(TokenKind.Var);
                Names(sheet, x.Names);
                _ = sheet.Take(TokenKind.Equal);
                ValueWalk.Value(sheet, x.Value);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case AssignSyntax or StepSyntax or CallSyntax or DiscardSyntax:
                Action(sheet, form);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case IfSyntax x: If(sheet, x); break;
            case SwitchSyntax x: Switch(sheet, x); break;
            case WhileSyntax x: Loop(sheet, x.Label, form); break;
            case ForSyntax x: Loop(sheet, x.Label, form); break;
            case ForeachSyntax x: Loop(sheet, x.Label, form); break;
            case BreakSyntax or ContinueSyntax:
                _ = sheet.Step();
                if (!sheet.Is(TokenKind.Semicolon)) _ = sheet.Step();
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case ReturnSyntax x:
                _ = sheet.Take(TokenKind.Return);
                if (x.Value is { } value) ValueWalk.Value(sheet, value);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
            case ThrowSyntax x:
                ValueWalk.Throw(sheet, x);
                _ = sheet.Take(TokenKind.Semicolon);
                break;
        }
    }

    static void Local(Sheet sheet, LocalSyntax local)
    {
        if (local.Type is { } type) ValueWalk.Type(sheet, type);
        else _ = sheet.Take(TokenKind.Var);
        _ = sheet.Step();
        _ = sheet.Take(TokenKind.Equal);
        ValueWalk.Value(sheet, local.Value);
    }

    // The ( ) of names behind a var.
    static void Names(Sheet sheet, List<Name> names)
    {
        sheet.Take(TokenKind.OpenParen).IsTied = true;
        for (var i = 0; i < names.Count; i++)
        {
            _ = sheet.Step();
            ValueWalk.Comma(sheet);
        }
        _ = sheet.Take(TokenKind.CloseParen);
    }

    // What ends with a ;, and may stand in a for as well.
    static void Action(Sheet sheet, StatementForm form)
    {
        switch (form)
        {
            case AssignSyntax x:
                ValueWalk.Value(sheet, x.Target);
                ValueWalk.Sign(sheet);
                ValueWalk.Value(sheet, x.Value);
                break;
            case StepSyntax x:
                ValueWalk.Value(sheet, x.Target);
                _ = sheet.Step();
                break;
            case CallSyntax x: ValueWalk.Value(sheet, x.Call); break;
            case DiscardSyntax x:
                _ = sheet.Take(TokenKind.Underscore);
                _ = sheet.Take(TokenKind.Equal);
                ValueWalk.Value(sheet, x.Value);
                break;
            default: throw new Exception("the formatter expects an action");
        }
    }

    // The ( ) of an if or a while.
    static void Condition(Sheet sheet, ExpressionSyntax condition)
    {
        sheet.Condition = sheet.Position() - 1;
        _ = sheet.Take(TokenKind.OpenParen);
        ValueWalk.Value(sheet, condition);
        sheet.Condition = null;
        sheet.Take(TokenKind.CloseParen).BreaksBehind = 1;
    }

    // The statement of an if or a loop that begins with token number `from`.
    static void Embedded(Sheet sheet, StatementSyntax statement, int from)
    {
        var first = sheet.Position();
        if (statement.Form is BlockSyntax block)
        {
            Block(sheet, block, from);
            sheet.KeepLine(first - 1);
            return;
        }
        var goesOn = statement.Form is IfSyntax or WhileSyntax or ForSyntax or ForeachSyntax && !sheet.Now().IsBehindLineEnd;
        if (!goesOn)
        {
            var region = sheet.Add(new Region { Start = sheet.Last().LineEnd, Levels = 1, Base = null, First = first });
            Statement(sheet, statement, first);
            region.End = sheet.Last().LineEnd;
        }
        else Statement(sheet, statement, first);
        sheet.KeepLineTo(first - 1, first);
    }

    static void If(Sheet sheet, IfSyntax choice)
    {
        var first = sheet.Position();
        _ = sheet.Take(TokenKind.If);
        Condition(sheet, choice.Condition);
        Embedded(sheet, choice.Then, first);
        sheet.KeepLine(first);
        if (choice.Else is not { } other) return;
        var second = sheet.Position();
        var word = sheet.Take(TokenKind.Else);
        if (!sheet.Is(TokenKind.If) || sheet.Now().IsBehindLineEnd) word.BreaksBehind = 1;
        Embedded(sheet, other, second);
        sheet.KeepLine(second);
    }

    // ---- Loops

    static void Loop(Sheet sheet, Name? label, StatementForm loop)
    {
        if (label != null) Label(sheet);
        // To C# the loop behind a name is a statement in another one.
        var first = sheet.Position();
        var anchor = sheet.Hold(first);
        switch (loop)
        {
            case WhileSyntax x:
                // It may stand on the line of the } in front of it, like the one behind a `do`.
                if (first > 0 && sheet.Last().Kind == TokenKind.CloseBrace) sheet.Last().BreaksBehind = 0;
                _ = sheet.Take(TokenKind.While);
                Condition(sheet, x.Condition);
                Embedded(sheet, x.Body, first);
                break;
            case ForSyntax x:
                _ = sheet.Take(TokenKind.For);
                _ = sheet.Take(TokenKind.OpenParen);
                Local(sheet, x.Counter);
                sheet.Take(TokenKind.Semicolon).BreaksBehind = null;
                ValueWalk.Value(sheet, x.Condition);
                sheet.Take(TokenKind.Semicolon).BreaksBehind = null;
                Action(sheet, x.Step.Form);
                sheet.Take(TokenKind.CloseParen).BreaksBehind = 1;
                Embedded(sheet, x.Body, first);
                break;
            case ForeachSyntax x:
                _ = sheet.Take(TokenKind.Foreach);
                _ = sheet.Take(TokenKind.OpenParen);
                _ = sheet.Take(TokenKind.Var);
                if (sheet.Is(TokenKind.OpenParen)) Names(sheet, x.Names);
                else _ = sheet.Step();
                _ = sheet.Take(TokenKind.In);
                ValueWalk.Value(sheet, x.List);
                sheet.Take(TokenKind.CloseParen).BreaksBehind = 1;
                Embedded(sheet, x.Body, first);
                break;
            default: throw new Exception("the formatter expects a loop");
        }
        sheet.Release(anchor);
        if (label == null) return;
        sheet.KeepLine(first);
        sheet.KeepLineTo(first - 1, first);
    }

    // The name of a loop stands one level to the left.
    static void Label(Sheet sheet)
    {
        var region = sheet.Add(new Region { Start = sheet.Now().Start, Levels = -1, Base = null, First = sheet.Position() });
        _ = sheet.Step();
        region.End = sheet.Now().End;
        sheet.TakeClose(TokenKind.Colon);
        sheet.Last().BreaksBehind = 1;
    }

    // ---- switch

    static void Switch(Sheet sheet, SwitchSyntax choice)
    {
        _ = sheet.Take(TokenKind.Switch);
        _ = sheet.Take(TokenKind.OpenParen);
        ValueWalk.Value(sheet, choice.On);
        _ = sheet.Take(TokenKind.CloseParen);
        var open = sheet.Position();
        _ = sheet.Take(TokenKind.OpenBrace);
        var inside = sheet.Indent();
        foreach (var section in choice.Sections) Section(sheet, section);
        sheet.End(inside);
        sheet.Take(TokenKind.CloseBrace).BreaksBehind = 1;
        sheet.KeepLine(open);
    }

    static void Section(Sheet sheet, SectionSyntax section)
    {
        var first = sheet.Position();
        if (sheet.Is(TokenKind.Default)) _ = sheet.Take(TokenKind.Default);
        else
        {
            _ = sheet.Take(TokenKind.Case);
            ValueWalk.Pattern(sheet, section.Pattern, first);
        }
        sheet.TakeClose(TokenKind.Colon);
        sheet.Last().BreaksBehind = 1;
        sheet.KeepLine(first);
        var inside = sheet.Indent();
        foreach (var statement in section.Statements) Statement(sheet, statement, first);
        sheet.End(inside);
        // The comments in front of the next case stand where the case stands.
        if (!sheet.Is(TokenKind.CloseBrace)) inside.End = sheet.Last().LineEnd;
        sheet.KeepLine(first);
    }
}
