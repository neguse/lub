using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Statements, and which of them can be reached.
static class Statements
{
    public static List<Statement> ReadBlock(BodyReader body, List<StatementSyntax> statements)
    {
        body.Scopes.Enter();
        var all = ReadAll(body, statements);
        body.Scopes.Leave();
        return all;
    }

    static List<Statement> ReadAll(BodyReader body, List<StatementSyntax> statements)
    {
        List<Statement> all = [];
        foreach (var statement in statements)
            foreach (var one in Read(body, statement)) all.Add(one);
        return all;
    }

    // The body of an if or a loop. The names that it declares end with it, with { } and without.
    static List<Statement> ReadInside(BodyReader body, StatementSyntax statement) =>
        statement.Form is BlockSyntax block ? ReadBlock(body, block.Statements) : ReadBlock(body, [statement]);

    static List<Statement> Read(BodyReader body, StatementSyntax statement)
    {
        var at = statement.At;
        body.Here = body.Here.Supposed();
        switch (statement.Form)
        {
            case BlockSyntax x: return ReadBlock(body, x.Statements);
            case LocalSyntax x: return ReadLocal(body, at, x);
            case DeconstructSyntax x: return ReadDeconstruct(body, at, x);
            case AssignSyntax x: return Assignments.Read(body, at, x);
            case StepSyntax x: return Assignments.ReadStep(body, at, x);
            case CallSyntax x:
                if (body.Contents.Caret is { } caret && caret.At == x.Call.At.Start) caret.IsStatement = true;
                return ReadCall(body, at, x.Call, "write _ = in front to throw it away");
            case DiscardSyntax x: return Conversions.Settle(body, Expressions.Read(body, x.Value)) is { } value ? [Writer.Make(at, new Evaluate(value.Code))] : [];
            case IfSyntax x: return ReadIf(body, at, x);
            case SwitchSyntax x: return ReadSwitch(body, at, x);
            case WhileSyntax x: return ReadWhile(body, at, x);
            case ForSyntax x: return ReadFor(body, at, x);
            case ForeachSyntax x: return ReadForeach(body, at, x);
            case BreakSyntax x: return ReadBreak(body, at, x.Label);
            case ContinueSyntax x: return ReadContinue(body, at, x.Label);
            case ReturnSyntax x: return ReadReturn(body, at, x.Value);
            case ThrowSyntax x: return ReadThrow(body, at, x);
        }
        throw new Exception("a form of statement that nobody reads");
    }

    // A call that gives nothing, as a statement. One that gives something says so.
    public static List<Statement> ReadCall(BodyReader body, Place at, ExpressionSyntax syntax, string help)
    {
        var operand = Expressions.Read(body, syntax);
        if (operand.Form is NoResult none) return none.Does.Select(statement => statement with { At = new Span(at.Start, at.End) });
        if (operand.Form is not Failed) body.Wrong(at, $"the result is not used; {help}");
        return [];
    }

    public static List<Statement> ReadThrow(BodyReader body, Place at, ThrowSyntax syntax)
    {
        var text = Expressions.ReadAs(body, syntax.Text, Types.String);
        body.Here = body.Here.Left();
        return [Writer.Make(at, new Stop(text))];
    }

    static List<Statement> ReadReturn(BodyReader body, Place at, ExpressionSyntax? syntax)
    {
        var code = Writer.Nothing;
        if (syntax is { } value)
        {
            var operand = Expressions.Read(body, value);
            if (body.Result == Types.None)
            {
                if (operand.Form is not Failed) body.Wrong(value.At, "this method gives nothing; void stands in front of it");
            }
            else code = Conversions.To(body, operand, body.Result);
        }
        else if (body.Result != Types.None && body.Result != TypeTable.Unknown) body.Wrong(at, $"return gives {body.A(body.Result)} here");
        body.Here = body.Here.Left();
        return [Writer.Make(at, new Return(code))];
    }

    // ---- Locals

    static List<Statement> ReadLocal(BodyReader body, Place at, LocalSyntax syntax)
    {
        if (syntax.Type is { } written) return ReadTypedLocal(body, at, body.Reader.Read(written, TypeUse.Local), syntax);
        var type = TypeTable.Unknown;
        var code = Writer.Broken;
        if (Conversions.Settle(body, Expressions.Read(body, syntax.Value), "write its type in place of var") is { } value)
        {
            type = value.Type;
            code = value.Code;
        }
        return [Writer.Make(at, new StoreLocal(body.Declare(syntax.Name, type, new LocalRule(HasValue.Always, false)), code))];
    }

    // With its type in front the local is there in its own value already, so that `Kind Kind = Kind.Bat;` can mean the type.
    static List<Statement> ReadTypedLocal(BodyReader body, Place at, TypeId type, LocalSyntax syntax)
    {
        var local = body.Declare(syntax.Name, type, new LocalRule(HasValue.NotYet, false));
        var code = Conversions.To(body, Expressions.Read(body, syntax.Value), type);
        body.Rules[local] = new LocalRule(HasValue.Always, false);
        return [Writer.Make(at, new StoreLocal(local, code))];
    }

    static List<Statement> ReadDeconstruct(BodyReader body, Place at, DeconstructSyntax syntax)
    {
        var value = Conversions.Settle(body, Expressions.Read(body, syntax.Value));
        List<Statement> code = [];
        var tuple = value is { } known ? TakeApart(body, at, syntax.Names.Count, known.Type) : null;
        var held = value is { } made ? made.Code is NewValue ? HoldParts(body, code, at, made.Code) : body.Hold(code, at, made.Code) : Writer.Broken;
        for (var i = 0; i < syntax.Names.Count; i++)
        {
            var type = tuple is { } parts ? parts[i] : TypeTable.Unknown;
            if (syntax.Names[i].Text == "_") continue;
            code.Add(Writer.Make(at, new StoreLocal(body.Declare(syntax.Names[i], type, new LocalRule(HasValue.Always, false)), tuple == null ? Writer.Broken : Conversions.Part(held, i, type))));
        }
        return code;
    }

    // All parts are evaluated before the first name gets one.
    static Expression HoldParts(BodyReader body, List<Statement> first, Place at, Expression made) =>
        made is NewValue value ? value with { Parts = value.Parts.Select(part => body.Hold(first, at, part)) } : made;

    static List<TypeId>? TakeApart(BodyReader body, Place at, int count, TypeId type)
    {
        if (type == TypeTable.Unknown) return null;
        if (body.Table().Of(type) is not Tuple tuple) body.Wrong(at, $"only a tuple is taken apart, not {body.A(type)}");
        else if (tuple.Types.Count != count) body.Wrong(at, $"{count} names for the {tuple.Types.Count} parts of {body.Show(type)}");
        else return tuple.Types;
        return null;
    }

    // ---- if and loops

    static List<Statement> ReadIf(BodyReader body, Place at, IfSyntax syntax)
    {
        var condition = Expressions.ReadTest(body, syntax.Condition);
        var code = Conversions.To(body, condition.Value, Types.Bool);
        var then = ReadInside(body, syntax.Then);
        var behindThen = body.Here;
        body.Here = condition.WhenFalse;
        List<Statement> other = syntax.Else is { } written ? ReadInside(body, written) : [];
        body.Here = behindThen.Join(body.Here);
        return [Writer.Make(at, new If(code, then, other))];
    }

    static Exit Begin(BodyReader body, Name? label, bool isLoop)
    {
        if (label is { } name && !body.Scopes.DeclareLabel(name.Text)) body.Wrong(name.At, $"another loop in this block is named {name.Text} already");
        var exit = new Exit { Label = label, IsLoop = isLoop, Number = body.NextLoop, Behind = body.Here.Left(), AtStep = body.Here.Left() };
        body.NextLoop++;
        body.Exits.Add(exit);
        return exit;
    }

    static void End(BodyReader body)
    {
        body.Exits.RemoveAt(body.Exits.Count - 1);
    }

    static Statement LeaveUnless(Place at, Expression condition, int loop) => Writer.Make(at, new If(condition, [], [Writer.Make(at, new Break(loop))]));

    static List<Statement> ReadWhile(BodyReader body, Place at, WhileSyntax syntax)
    {
        var exit = Begin(body, syntax.Label, true);
        body.Scopes.Enter();
        var condition = Expressions.ReadTest(body, syntax.Condition);
        var code = Conversions.To(body, condition.Value, Types.Bool);
        var inside = ReadInside(body, syntax.Body);
        body.Scopes.Leave();
        End(body);
        var isEndless = syntax.Condition.Form is BoolSyntax always && always.Value;
        body.Here = isEndless ? exit.Behind : exit.Behind.Join(condition.WhenFalse);
        return [Writer.Make(at, new Loop(exit.Number, isEndless ? inside : [LeaveUnless(syntax.Condition.At, code, exit.Number), .. inside], []))];
    }

    static List<Statement> ReadFor(BodyReader body, Place at, ForSyntax syntax)
    {
        var exit = Begin(body, syntax.Label, true);
        body.Scopes.Enter();
        var counter = ReadLocal(body, syntax.Counter.Name.At, syntax.Counter);
        var condition = Expressions.ReadTest(body, syntax.Condition);
        var code = Conversions.To(body, condition.Value, Types.Bool);
        var inside = ReadInside(body, syntax.Body);
        body.Here = body.Here.Join(exit.AtStep);
        var step = ReadInside(body, syntax.Step);
        body.Scopes.Leave();
        End(body);
        body.Here = exit.Behind.Join(condition.WhenFalse);
        return [.. counter, Writer.Make(at, new Loop(exit.Number, [LeaveUnless(syntax.Condition.At, code, exit.Number), .. inside], step))];
    }

    static List<Statement> ReadForeach(BodyReader body, Place at, ForeachSyntax syntax)
    {
        var exit = Begin(body, syntax.Label, true);
        body.Scopes.Enter();
        List<Statement> first = [];
        var operand = Expressions.Read(body, syntax.List);
        var list = Conversions.Settle(body, Operands.NumberOf(operand));
        var item = list is { } known ? ItemOf(body, syntax.List.At, known.Type) : TypeTable.Unknown;
        var held = list is { } value ? body.Hold(first, syntax.List.At, value.Code) : Writer.Broken;
        var before = body.Here;
        var assigned = body.Assigned.Count;
        List<Statement> inside = [];
        var each = syntax.Names.Count == 1 ? body.Declare(syntax.Names[0], item, new LocalRule(HasValue.Always, true)) : body.AddTemporary(item);
        if (syntax.Names.Count > 1)
        {
            var parts = TakeApart(body, at, syntax.Names.Count, item);
            for (var i = 0; i < syntax.Names.Count; i++)
            {
                if (syntax.Names[i].Text == "_") continue;
                var type = parts is { } types ? types[i] : TypeTable.Unknown;
                inside.Add(Writer.Make(at, new StoreLocal(body.Declare(syntax.Names[i], type, new LocalRule(HasValue.Always, true)), new LoadPart(body.Load(each), i, type))));
            }
        }
        foreach (var statement in ReadInside(body, syntax.Body)) inside.Add(statement);
        body.Scopes.Leave();
        End(body);
        body.Here = before.Join(exit.Behind);
        // It walks the list that was there at the start, also when the variable gets another one on the way.
        if (held is LoadLocal variable && body.Assigned.Skip(assigned).Contains(variable.Local))
        {
            var kept = body.AddTemporary(variable.Type);
            first.Add(Writer.Make(syntax.List.At, new StoreLocal(kept, held)));
            held = body.Load(kept);
        }
        return [.. first, .. Listing.WalkIn(body, at, exit.Number, held, each, item, inside)];
    }

    static TypeId ItemOf(BodyReader body, Place at, TypeId type)
    {
        if (body.Table().InList(type) is { } item) return item;
        if (type == TypeTable.Unknown) return type;
        if (body.Table().InMaybe(type) is { } inside)
        {
            body.Wrong(at, Lookup.WhyMaybe(body, inside));
            return TypeTable.Unknown;
        }
        body.Wrong(at, $"foreach walks a List, not {body.A(type)}{Listing.HintFor(body, type)}");
        return TypeTable.Unknown;
    }

    // ---- Leaving

    static List<Statement> ReadBreak(BodyReader body, Place at, Name? label)
    {
        var exit = label is { } name ? Named(body, name) : LastOf(body, false);
        if (exit is not { } found) return NoExit(body, at, label, "break");
        found.Behind = found.Behind.Join(body.Here);
        found.IsLeft = true;
        body.Here = body.Here.Left();
        return [Writer.Make(at, new Break(found.Number))];
    }

    static List<Statement> ReadContinue(BodyReader body, Place at, Name? label)
    {
        var exit = label is { } name ? Named(body, name) : LastOf(body, true);
        if (exit is not { } found) return NoExit(body, at, label, "continue");
        found.AtStep = found.AtStep.Join(body.Here);
        body.Here = body.Here.Left();
        return [Writer.Make(at, new Continue(found.Number))];
    }

    static Exit? Named(BodyReader body, Name name)
    {
        if (body.Contents.Caret is { } caret && caret.Reach(name, name.At)) Offers.OfLoops(body, caret);
        return body.Exits.FirstOrNull(one => one.Label is { } label && label.Text == name.Text);
    }

    static Exit? LastOf(BodyReader body, bool onlyLoops)
    {
        for (var i = body.Exits.Count - 1; i >= 0; i--)
            if (body.Exits[i].IsLoop || !onlyLoops) return body.Exits[i];
        return null;
    }

    static List<Statement> NoExit(BodyReader body, Place at, Name? label, string word)
    {
        if (label is { } name) body.Wrong(name.At, $"no loop around this {word} is named {name.Text}");
        else body.Wrong(at, word == "break" ? "break stands only in a loop or a switch" : "continue stands only in a loop");
        body.Here = body.Here.Left();
        return [];
    }

    // ---- switch

    static List<Statement> ReadSwitch(BodyReader body, Place at, SwitchSyntax syntax)
    {
        List<Statement> code = [];
        var subject = Expressions.ReadSubject(body, syntax.On, code);
        var before = body.Here;
        var exit = Begin(body, null, false);
        body.Scopes.Enter();
        List<Fit> fits = [];
        List<ArmCode> arms = [];
        var isRight = subject.Type != TypeTable.Unknown;
        foreach (var section in syntax.Sections)
        {
            body.Here = before;
            body.Scopes.Enter();
            if (Patterns.ReadBelow(body, fits, section.Pattern, subject.Type) is { } fit)
            {
                fits.Add(fit);
                foreach (var local in Switches.LocalsOf(fit)) body.Here = body.Here.With(local);
            }
            else
            {
                isRight = false;
                body.Here = before with { Set = null };
            }
            body.Scopes.Pass();
            arms.Add(ReadSection(body, section, exit, isRight));
            body.Scopes.Leave();
        }
        body.Scopes.Leave();
        End(body);
        // Without a section for everything C# sees a way around them, also where all names of an enum have one.
        body.Here = fits.Any(fit => Fits.IsEverything(fit)) ? exit.Behind : before.Join(exit.Behind);
        if (!isRight) return [];
        Patterns.AskCovering(body, at, fits, syntax.Sections.Select(section => section.Pattern.At), subject.Type, "default");
        var chosen = Switches.Write(body, at, subject, fits, arms);
        if (!exit.IsLeft) return [.. code, .. chosen];
        return [.. code, Writer.Make(at, new Loop(exit.Number, [.. chosen, Writer.Make(at, new Break(exit.Number))], []))];
    }

    static ArmCode ReadSection(BodyReader body, SectionSyntax section, Exit exit, bool isRight)
    {
        var count = section.Statements.Count;
        List<Statement> all = [];
        for (var i = 0; i < count; i++)
        {
            var statement = section.Statements[i];
            if (i == count - 1 && statement.Form is BreakSyntax last && last.Label == null)
            {
                // Behind the last statement the switch is left anyway.
                exit.Behind = exit.Behind.Join(body.Here);
                return new ArmCode(all, true);
            }
            foreach (var one in Read(body, statement)) all.Add(one);
        }
        if (body.Here.IsReached() && isRight) body.Wrong(section.Pattern.At, "a section ends with break, return, throw or continue");
        return new ArmCode(all, false);
    }
}
