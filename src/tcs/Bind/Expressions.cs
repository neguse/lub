using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Expressions as they are written, turned into operands: what they are before the place where they stand asks for a type. Each is read once,
// from left to right.
static class Expressions
{
    public const string OnlyCalled = "a Func is only called, and handed on to a method that takes one";

    public static Operand Read(BodyReader body, ExpressionSyntax syntax)
    {
        var operand = ReadHanded(body, syntax);
        // Only a name can stand for a Func.
        return syntax.Form is NameSyntax && operand.Form is Typed value && Inference.FuncIn(body.Table(), value.Type) != null
            ? body.Fail(syntax.At, OnlyCalled)
            : operand;
    }

    // Where a Func may stand: as an argument, in front of the name of an extension method, and where somebody asks whether there is one.
    public static Operand ReadHanded(BodyReader body, ExpressionSyntax syntax) => body.Note(ReadForm(body, syntax) with { Writing = WritingOf(syntax.Form, syntax.At.End) });

    static Writing WritingOf(ExpressionForm form, int end) => form switch
    {
        NumberSyntax => Writing.Number,
        UnarySyntax x => x.Operator == UnaryOperator.Minus && x.Of.Form is NumberSyntax && x.Of.At.End == end ? Writing.Number : Writing.Tight,
        BinarySyntax or CoalesceSyntax or ConditionalSyntax or SwitchExpressionSyntax or IsSyntax or WithSyntax => Writing.Loose,
        _ => Writing.Tight,
    };

    static Operand ReadForm(BodyReader body, ExpressionSyntax syntax)
    {
        var at = syntax.At;
        switch (syntax.Form)
        {
            case NumberSyntax x: return ReadNumber(body, at, x.Text, false);
            case CharacterSyntax x: return new Operand(at, new CharacterOperand(x.Code));
            case StringSyntax x: return Operands.Known(at, Types.String, x.Text);
            case BoolSyntax x: return Operands.Known(at, Types.Bool, x.Value);
            case NullSyntax: return new Operand(at, new NullOperand());
            case InterpolationSyntax x: return Texts.Read(body, at, x);
            case NameSyntax x: return Lookup.ReadName(body, at, x);
            case ThisSyntax: return body.LoadThis(at) is { } self ? Operands.Of(at, Types.Of(self), self) : body.Fail(at, "there is no `this` here");
            case MemberSyntax x: return Lookup.ReadOf(body, at, x);
            case IndexSyntax x: return Indexing.Read(body, at, x);
            case InvocationSyntax x: return Calls.Read(body, at, x);
            case NewValueSyntax x: return Making.ReadValue(body, at, x);
            case NewObjectSyntax x: return Making.ReadObject(body, at, x);
            case WithSyntax x: return Making.ReadWith(body, at, x);
            case ListSyntax x: return new Operand(at, new ListOperand(x.Items.Select(item => new ListPart(item.IsSpread, Read(body, item.Value)))));
            case TupleSyntax x: return ReadTuple(body, at, x);
            case UnarySyntax x: return x.Operator == UnaryOperator.Not ? ReadCondition(body, syntax) : ReadUnary(body, at, x);
            case BinarySyntax x: return x.Operator == BinaryOperator.AndAlso || x.Operator == BinaryOperator.OrElse ? ReadCondition(body, syntax) : ReadBinary(body, at, x);
            case CoalesceSyntax x: return ReadCoalesce(body, at, x);
            case ConditionalSyntax x: return ReadConditional(body, at, x);
            case SwitchExpressionSyntax x: return ReadSwitch(body, at, x);
            case IsSyntax: return ReadCondition(body, syntax);
            case CastSyntax x: return Operators.Cast(body, at, body.Reader.Read(x.Type, TypeUse.Argument), Read(body, x.Of));
        }
        throw new Exception("a form of expression that nobody reads");
    }

    // The value as the type that the place asks for.
    public static Expression ReadAs(BodyReader body, ExpressionSyntax syntax, TypeId type)
    {
        var operand = Read(body, syntax);
        return Conversions.To(body, operand, type);
    }

    static Operand ReadNumber(BodyReader body, Place at, string text, bool isNegative)
    {
        if (Literals.Read(text, isNegative) is not { } value) return body.Fail(at, WhyTooLarge(text));
        return Operands.Known(at, TypeOf(value), value);
    }

    static string WhyTooLarge(string text) =>
        text.EndsWith("f") || text.EndsWith("F") || text.EndsWith("L") || text.Contains(".") || !text.StartsWith("0x") && !text.StartsWith("0X") && text.Contains("e")
            ? "this number is too large for its type"
            : "this number does not fit into an int; write L behind it for a long";

    static TypeId TypeOf(Constant value) => value switch
    {
        bool => Types.Bool,
        int => Types.Int,
        long => Types.Long,
        float => Types.Float,
        double => Types.Double,
        string => Types.String,
        EnumConstant x => x.Type,
    };

    static Operand ReadTuple(BodyReader body, Place at, TupleSyntax syntax)
    {
        var elements = syntax.Elements.Select(element => Read(body, element));
        return elements.Any(element => element.Form is Failed) ? Operands.Fail(at) : new Operand(at, new TupleOperand(elements));
    }

    // A minus directly in front of a number belongs to it: the smallest numbers can only be written so.
    static Operand ReadUnary(BodyReader body, Place at, UnarySyntax syntax) =>
        syntax.Operator == UnaryOperator.Minus && syntax.Of.Form is NumberSyntax number && syntax.Of.At.Start == at.Start + 1
            ? ReadNumber(body, at, number.Text, true)
            : Operators.Unary(body, at, syntax.Operator, Read(body, syntax.Of));

    static Operand ReadBinary(BodyReader body, Place at, BinarySyntax syntax)
    {
        var isEquality = syntax.Operator == BinaryOperator.Equal || syntax.Operator == BinaryOperator.Unequal;
        var left = isEquality ? ReadHanded(body, syntax.Left) : Read(body, syntax.Left);
        if (Lookup.IsFirstType(body, syntax, left)) return Lookup.ReadFirstType(body, at, syntax);
        var right = isEquality ? ReadHanded(body, syntax.Right) : Read(body, syntax.Right);
        return Operators.Binary(body, at, syntax.Operator, left, right);
    }

    // ---- Conditions, which know more on each of their two ways

    // Leaves on what is certain on either way. ReadBoth keeps the two apart.
    static Operand ReadCondition(BodyReader body, ExpressionSyntax syntax)
    {
        var condition = ReadBoth(body, syntax);
        body.Here = condition.WhenTrue.Join(condition.WhenFalse);
        return condition.Value;
    }

    // As the code of a bool, with what is certain when it is true and when it is false. Behind it stands the true way.
    public static Condition ReadTest(BodyReader body, ExpressionSyntax syntax)
    {
        var condition = ReadBoth(body, syntax);
        body.Here = condition.WhenTrue;
        return condition;
    }

    static Condition ReadBoth(BodyReader body, ExpressionSyntax syntax)
    {
        var condition = ReadWays(body, syntax);
        _ = body.Note(condition.Value);
        return condition;
    }

    static Condition ReadWays(BodyReader body, ExpressionSyntax syntax)
    {
        switch (syntax.Form)
        {
            case IsSyntax x: return ReadIs(body, syntax.At, x);
            case UnarySyntax x:
                if (x.Operator != UnaryOperator.Not) break;
                var of = ReadBoth(body, x.Of);
                if (body.Contents.Caret is { } caret) caret.Want(x.Of.At, Types.Bool);
                var turned = of.Value.Form is Typed value && value.Type == Types.Bool
                    ? value.Constant is bool known ? Operands.Known(syntax.At, Types.Bool, !known) : Operands.Of(syntax.At, Types.Bool, new Not(value.Code))
                    : Operators.Unary(body, syntax.At, UnaryOperator.Not, of.Value);
                return new Condition(turned, of.WhenFalse, of.WhenTrue);
            case BinarySyntax x:
                if (x.Operator == BinaryOperator.AndAlso) return ReadAnd(body, syntax.At, x);
                if (x.Operator == BinaryOperator.OrElse) return ReadOr(body, syntax.At, x);
                break;
            default: break;
        }
        var plain = Read(body, syntax);
        return new Condition(plain, body.Here, body.Here);
    }

    static Condition ReadAnd(BodyReader body, Place at, BinarySyntax syntax)
    {
        var left = ReadBoth(body, syntax.Left);
        body.Here = left.WhenTrue;
        var right = ReadBoth(body, syntax.Right);
        return new Condition(Both(body, at, true, left.Value, right.Value), right.WhenTrue, left.WhenFalse.Join(right.WhenFalse));
    }

    static Condition ReadOr(BodyReader body, Place at, BinarySyntax syntax)
    {
        var left = ReadBoth(body, syntax.Left);
        body.Here = left.WhenFalse;
        var right = ReadBoth(body, syntax.Right);
        return new Condition(Both(body, at, false, left.Value, right.Value), left.WhenTrue.Join(right.WhenTrue), right.WhenFalse);
    }

    static Operand Both(BodyReader body, Place at, bool isAnd, Operand left, Operand right)
    {
        if (left.Form is Typed a && a.Constant is bool x && right.Form is Typed b && b.Constant is bool y) return Operands.Known(at, Types.Bool, isAnd ? x && y : x || y);
        var first = Conversions.To(body, left, Types.Bool);
        var second = Conversions.To(body, right, Types.Bool);
        return left.Form is Failed || right.Form is Failed ? Operands.Fail(at) : Operands.Of(at, Types.Bool, isAnd ? new And(first, second) : new Or(first, second));
    }

    static Condition ReadIs(BodyReader body, Place at, IsSyntax syntax)
    {
        var operand = ReadHanded(body, syntax.Of);
        if (operand.Form is NullOperand) operand = body.Fail(operand.At, "null is nothing that could be asked");
        var of = Conversions.Settle(body, operand);
        var before = body.Here;
        // The names are there also when something is wrong, so that they are not missing further down.
        var lost = before with { Set = null };
        var fit = Patterns.ReadQuestion(body, at, syntax.Question, of is { } known ? known.Type : TypeTable.Unknown, syntax.IsNot ? PatternPlace.IsNot : PatternPlace.Is);
        if (body.Purpose != Purpose.Run) return new Condition(body.Fail(at, "an initial value asks nothing with is"), lost, lost);
        if (of is not { } value || fit is not { } right) return new Condition(Operands.Fail(at), lost, lost);
        List<Statement> first = [];
        var held = body.Hold(first, at, value.Code);
        var taken = Switches.Taken(at, right, held, value.Type, body.Contents);
        var test = Switches.Asks(body.Contents, right, held, value.Type) ?? new BoolLiteral(true);
        var fits = taken.Count == 0 ? test : new And(test, new Sequence(taken, new BoolLiteral(true)));
        var set = before;
        foreach (var local in Switches.LocalsOf(right)) set = set.With(local);
        var answer = Operands.Of(at, Types.Bool, Writer.After(first, syntax.IsNot ? new Not(fits) : fits));
        return syntax.IsNot ? new Condition(answer, before, set) : new Condition(answer, set, before);
    }

    // ---- What takes one way or the other

    // Its value is that of the `whole`.
    static Branch ReadOutcome(BodyReader body, Outcome outcome, Place whole)
    {
        switch (outcome)
        {
            case ExpressionSyntax value:
                var operand = Read(body, value);
                if (body.Contents.Caret is { } caret) caret.GoOn(value.At, whole);
                return operand;
            case ThrowSyntax stop:
                if (body.Purpose != Purpose.Run) return body.Fail(stop.At, "throw stands only in a method");
                var text = ReadAs(body, stop.Text, Types.String);
                body.Here = body.Here.Left();
                return new StopBranch(stop.At, text);
        }
        throw new Exception("neither a value nor a throw");
    }

    static Operand ReadCoalesce(BodyReader body, Place at, CoalesceSyntax syntax)
    {
        var left = Conversions.Settle(body, Operands.NumberOf(Read(body, syntax.Of)));
        var before = body.Here;
        var other = ReadOutcome(body, syntax.Else, at);
        body.Here = before.Join(body.Here);
        if (left is not { } value) return Operands.Fail(at);
        if (body.Table().InMaybe(value.Type) is not { } inside) return body.Fail(syntax.Of.At, $"{body.A(value.Type)} is always there, so nothing stands behind a ??");
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value has no ??");
        List<Statement> first = [];
        var held = body.Hold(first, at, value.Code);
        var content = new LoadCase(held, 1, inside);
        switch (other)
        {
            case StopBranch:
                first.Add(Writer.Make(at, new If(new IsCase(held, 1), [], Choices.StopOf(other))));
                return Operands.Of(at, inside, Writer.After(first, content));
            case Operand right:
                if (right.Form is Failed) return Operands.Fail(at);
                if (right.Form is NullOperand) return body.Fail(right.At, "?? null changes nothing; leave it out");
                if (!Conversions.Can(body, right, inside) && Conversions.Can(body, right, value.Type))
                    return Operands.Of(at, value.Type, Writer.After(first, new Conditional(new IsCase(held, 1), held, Conversions.To(body, right, value.Type))));
                if (!Conversions.Can(body, right, inside) && right.Form is Typed typed && Conversions.CanChange(body.Contents, inside, typed.Type))
                    return Operands.Of(at, typed.Type, Writer.After(first, new Conditional(new IsCase(held, 1), Conversions.Change(body, at, content, inside, typed.Type), typed.Code)), [right]);
                var rest = Conversions.To(body, right, inside);
                if (!Conversions.Can(body, right, inside)) return Operands.Fail(at);
                return Operands.Of(at, inside, Writer.After(first, new Conditional(new IsCase(held, 1), content, rest)));
        }
        throw new Exception("neither a value nor a throw");
    }

    static Operand ReadConditional(BodyReader body, Place at, ConditionalSyntax syntax)
    {
        var condition = ReadTest(body, syntax.Condition);
        var then = ReadOutcome(body, syntax.Then, at);
        var behindThen = body.Here;
        body.Here = condition.WhenFalse;
        var other = ReadOutcome(body, syntax.Else, at);
        body.Here = behindThen.Join(body.Here);
        var code = Conversions.To(body, condition.Value, Types.Bool);
        if (condition.Value.Form is Failed) return Operands.Fail(at);
        if (condition.Value.Form is Typed test && test.Constant is bool known && Choices.Known(body, at, known, then, other) is { } value) return value;
        return Choices.Settle(body, at, new ChoiceOperand(code, then, other));
    }

    static Operand ReadSwitch(BodyReader body, Place at, SwitchExpressionSyntax syntax)
    {
        List<Statement> first = [];
        var subject = ReadSubject(body, syntax.On, first);
        var before = body.Here;
        var behind = before.Left();
        List<Fit> fits = [];
        List<Branch> branches = [];
        var isRight = subject.Type != TypeTable.Unknown;
        foreach (var arm in syntax.Arms)
        {
            body.Here = before;
            body.Scopes.Enter();
            if (Patterns.ReadBelow(body, fits, arm.Pattern, subject.Type) is { } fit)
            {
                fits.Add(fit);
                foreach (var local in Switches.LocalsOf(fit)) body.Here = body.Here.With(local);
            }
            else
            {
                isRight = false;
                body.Here = before with { Set = null }; // the names of the pattern are there, but what they stand for is not known
            }
            branches.Add(ReadOutcome(body, arm.Value, at));
            body.Scopes.Leave();
            behind = behind.Join(body.Here);
        }
        body.Here = isRight ? behind : before;
        if (!isRight) return Operands.Fail(at);
        if (body.Purpose != Purpose.Run) return body.Fail(at, "an initial value has no switch");
        Patterns.AskCovering(body, at, fits, syntax.Arms.Select(arm => arm.Pattern.At), subject.Type, "_");
        if (branches.All(branch => branch is StopBranch)) return body.Fail(at, "no arm gives a value; write throw as a statement");
        return Choices.SettleSwitch(body, at, new SwitchOperand(first, subject, fits, branches));
    }

    // What a switch looks at, kept in locals by `first`. Of the type Unknown when it can not be looked at.
    public static Subject ReadSubject(BodyReader body, ExpressionSyntax syntax, List<Statement> first)
    {
        var lost = new Subject(syntax.At, TypeTable.Unknown, Writer.Broken);
        var operand = Read(body, syntax);
        if (operand.Form is TupleOperand tuple)
        {
            List<Expression> parts = [];
            List<TypeId> types = [];
            foreach (var element in tuple.Elements)
            {
                if (Conversions.Settle(body, element) is not { } part) return lost;
                parts.Add(body.Hold(first, element.At, part.Code));
                types.Add(part.Type);
            }
            var type = body.Table().MakeTuple(types, types.Select(one => ""));
            return AskSubject(body, new Subject(syntax.At, type, new NewValue(parts, type)));
        }
        return Conversions.Settle(body, operand) is { } value ? AskSubject(body, new Subject(syntax.At, value.Type, body.Hold(first, syntax.At, value.Code))) : lost;
    }

    static Subject AskSubject(BodyReader body, Subject subject)
    {
        if (Patterns.NoSwitch(body, subject.Type) is not { } why) return subject;
        body.Wrong(subject.At, why);
        return subject with { Type = TypeTable.Unknown };
    }
}

// A bool, with what is certain when it is true and when it is false.
record struct Condition(Operand Value, Certain WhenTrue, Certain WhenFalse);
