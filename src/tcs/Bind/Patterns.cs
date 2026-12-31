using Common;
using Il;
using Shapes;
using Syntax;

namespace Bind;

// Directly behind `is` C# only looks for a type, unless an `or` follows. A name with a point stands only in a switch.
enum PatternPlace { Is, IsNot, Switch }

// Patterns as they are written, turned into fits.
static class Patterns
{
    // null when the pattern is wrong; that is said here.
    public static Fit? Read(BodyReader body, PatternSyntax pattern, TypeId on) => pattern.Form switch
    {
        Question question => ReadQuestion(body, pattern.At, question, on, PatternPlace.Switch),
        ConstantPattern constant => ReadConstant(body, constant.Value, on),
        OrPattern either => ReadOr(body, either, on),
        AnyPattern any => new AnyFit(any.Gets is { } name ? body.Declare(name, on, new LocalRule(HasValue.InPattern, false)) : null),
        TuplePattern tuple => ReadTuple(body, pattern.At, tuple, on),
    };

    static Fit? Wrong(BodyReader body, Place at, string text)
    {
        body.Wrong(at, text);
        return null;
    }

    public static Fit? ReadQuestion(BodyReader body, Place at, Question question, TypeId on, PatternPlace place) => question switch
    {
        CasePattern cases => ReadCases(body, at, cases, on, place),
        SomePattern some => ReadSome(body, some, on),
    };

    static Fit? ReadSome(BodyReader body, SomePattern some, TypeId on)
    {
        var local = body.Declare(some.Gets, body.Table().InMaybe(on) ?? TypeTable.Unknown, new LocalRule(HasValue.InPattern, false));
        if (on == TypeTable.Unknown) return null;
        if (body.Table().InMaybe(on) == null) return Wrong(body, some.Gets.At, $"{body.A(on)} is always there; only a type with a ? may be null");
        return new OneFit(Fits.Case(1), [new AnyFit(local)]);
    }

    // One that stands below others in a switch, or behind them with an `or` in between.
    public static Fit? ReadBelow(BodyReader body, List<Fit> above, PatternSyntax syntax, TypeId on)
    {
        if (body.Contents.Caret is not { } caret) return Read(body, syntax, on);
        var before = caret.Above;
        caret.Above = [.. before, .. above];
        var fit = Read(body, syntax, on);
        caret.Above = before;
        return fit;
    }

    static Fit? ReadCases(BodyReader body, Place at, CasePattern pattern, TypeId on, PatternPlace place)
    {
        var inside = body.Table().InMaybe(on) ?? on;
        var last = pattern.Cases[pattern.Cases.Count - 1];
        if (body.Contents.Caret is { } caret && last.Form is NamedType named && caret.Reach(new Name(last.At, named.Name), last.At))
        {
            var others = pattern.Cases.Take(pattern.Cases.Count - 1);
            if (others.Count > 0 && ReadCases(body, at, new CasePattern(others, null), on, place) is { } known) caret.Above = [.. caret.Above, known];
            Offers.OfCases(body, caret, on, place);
            return ReadLost(body, pattern);
        }
        if (inside == TypeTable.Unknown) return ReadLost(body, pattern);
        if (body.Contents.CasesOf(inside) is not { } cases) return ReadWithoutCases(body, at, pattern, on);
        List<Fit> fits = [];
        List<TypeId> before = [];
        foreach (var syntax in pattern.Cases)
        {
            if (pattern.Gets == null && !(place == PatternPlace.Is && pattern.Cases.Count == 1))
            {
                if (HiddenBy(body, syntax) is { } name) return Wrong(body, syntax.At, $"{name} is a member or a local here, and C# reads that; give it another name");
                if (WordOf(syntax) is { } word) body.UseElsewhere(word);
            }
            var type = body.Reader.Read(syntax, TypeUse.Argument);
            if (type == TypeTable.Unknown) return ReadLost(body, pattern);
            if (before.Contains(type)) return Wrong(body, syntax.At, $"{body.Show(type)} stands here twice");
            before.Add(type);
            if (cases.IndexOrNull(one => one == type) is not { } number)
            {
                _ = ReadLost(body, pattern);
                return Wrong(body, syntax.At, $"{body.Show(inside)} has no case {body.Show(type)}");
            }
            int? local = pattern.Gets is { } gets ? body.Declare(gets, type, new LocalRule(HasValue.InPattern, false)) : null;
            fits.Add(new OneFit(Fits.Case(number), [new AnyFit(local)]));
        }
        var fit = Fits.Either(fits);
        return on == inside ? fit : new OneFit(Fits.Case(1), [fit]);
    }

    // The name that the pattern gives is there, though nothing is known of it.
    static Fit? ReadLost(BodyReader body, CasePattern pattern)
    {
        if (pattern.Gets is { } gets) _ = body.Declare(gets, TypeTable.Unknown, new LocalRule(HasValue.InPattern, false));
        return null;
    }

    static string? HiddenBy(BodyReader body, TypeSyntax syntax)
    {
        if (WordOf(syntax) is { } word) return Lookup.IsMemberOrLocal(body, word) ? word : null;
        return syntax.Form is NamedType named && Lookup.IsMethodWith(body, named.Name, named.Arguments.Count) ? named.Name : null;
    }

    static string? WordOf(TypeSyntax syntax) => syntax.Form is NamedType named && named.Arguments.Count == 0 ? named.Name : null;

    static bool IsType(BodyReader body, string word) =>
        Known.IsKnown(word) || TypeReader.PlainNamed(word) != null || Lookup.IsVariable(body, word) || Lookup.TypeNamed(body, word) is not NoType;

    // A word alone may be a const. Which type an object has, nobody can ask.
    static Fit? ReadWithoutCases(BodyReader body, Place at, CasePattern pattern, TypeId on)
    {
        if (pattern.Gets != null) _ = ReadLost(body, pattern);
        List<Fit> fits = [];
        foreach (var syntax in pattern.Cases)
        {
            if (pattern.Gets != null || HiddenBy(body, syntax) is not { } name) return Wrong(body, at, WordOf(syntax) is { } word && !IsType(body, word) ? $"there is no {word} here" : WhyNoCases(body, on));
            if (ReadConstant(body, new ExpressionSyntax(syntax.At, new NameSyntax(name, [])), on) is not { } fit) return null;
            fits.Add(fit);
        }
        return Fits.Either(fits);
    }

    public static string WhyNoCases(BodyReader body, TypeId on) => $"{body.A(on)} does not hold one of several types; only a union does";

    static Fit? ReadConstant(BodyReader body, ExpressionSyntax value, TypeId on)
    {
        var operand = Expressions.Read(body, value);
        if (operand.Form is Failed || on == TypeTable.Unknown) return null;
        if (operand.Form is NullOperand)
            return body.Table().InMaybe(on) == null ? Wrong(body, value.At, $"{body.A(on)} is never null") : new OneFit(Fits.Case(0), []);
        var inside = body.Table().InMaybe(on) ?? on;
        if (!IsSwitchable(body.Contents, inside)) return Wrong(body, value.At, $"{body.A(on)} is asked for its cases, not for a value");
        if (OtherNumber(body, operand, inside) is { } other)
            return Wrong(body, value.At, $"{(operand.Form is CharacterOperand ? "a character" : body.A(other))} is no {body.Show(inside)} by itself, and a pattern has no cast; write the number, or the name of a const {body.Show(inside)}");
        if (Constants.Of(body, operand, inside) is not { } constant) return null;
        var fit = new OneFit(Fits.Known(constant), []);
        return on == inside ? fit : new OneFit(Fits.Case(1), [fit]);
    }

    // The type of a number of which a cast makes one of the other type.
    static TypeId? OtherNumber(BodyReader body, Operand operand, TypeId to) =>
        Operands.NumberOf(operand).Form is Typed typed && typed.Constant is { } value && Numbers.KindOf(typed.Type) != null && Numbers.KindOf(to) is { } kind
        && Numbers.Fits(value, kind) && !Conversions.Can(body, operand, to) ? typed.Type : null;

    // Whether there are constants of the type that a pattern can name.
    static bool IsSwitchable(Contents contents, TypeId type) =>
        Numbers.KindOf(type) is { } kind && Numbers.IsWhole(kind) || type == Types.Bool || type == Types.String || contents.IsEnum(type);

    static Fit? ReadOr(BodyReader body, OrPattern pattern, TypeId on)
    {
        List<PatternSyntax> ways = [];
        AddWays(ways, pattern.Left);
        AddWays(ways, pattern.Right);
        List<Fit> fits = [];
        var isRight = true;
        foreach (var way in ways)
        {
            if (ReadBelow(body, fits, way, on) is not { } fit) isRight = false;
            else if (isRight && Fits.IsEverything(fit))
            {
                _ = Wrong(body, way.At, "this takes everything, so nothing stands beside it");
                isRight = false;
            }
            else fits.Add(fit);
        }
        return isRight ? Fits.Either(fits) : null;
    }

    static void AddWays(List<PatternSyntax> ways, PatternSyntax pattern)
    {
        if (pattern.Form is OrPattern either)
        {
            AddWays(ways, either.Left);
            AddWays(ways, either.Right);
        }
        else ways.Add(pattern);
    }

    static Fit? ReadTuple(BodyReader body, Place at, TuplePattern pattern, TypeId on)
    {
        var types = body.Table().Of(on) is Tuple tuple ? tuple.Types : [];
        var count = pattern.Elements.Count;
        // All are read, so that their names are there also when something is wrong.
        List<Fit> fits = [];
        // Behind a caret more can follow.
        var isKnown = types.Count == count || types.Count > count && body.Contents.Caret != null;
        for (var i = 0; i < count; i++)
            if (Read(body, pattern.Elements[i], isKnown ? types[i] : TypeTable.Unknown) is { } fit) fits.Add(fit);
        if (on == TypeTable.Unknown) return null;
        if (types.Count == 0) return Wrong(body, at, $"{body.A(on)} is no tuple");
        if (types.Count != count) return Wrong(body, at, $"{count} patterns for {types.Count} values");
        return fits.Count == count ? new OneFit(Fits.Case(0), fits) : null;
    }

    // Why a switch can not look at this type; null when it can.
    public static string? NoSwitch(BodyReader body, TypeId on)
    {
        var contents = body.Contents;
        if (contents.Table.Of(on) is Tuple tuple)
        {
            foreach (var type in tuple.Types)
                if (NoSwitch(body, type) is { } why) return why;
            return null;
        }
        var inside = contents.Table.InMaybe(on) ?? on;
        return inside == TypeTable.Unknown || IsSwitchable(contents, inside) || contents.CasesOf(inside) != null
            ? null
            : $"a switch looks at whole numbers, bool, strings, enums and unions, not at {body.A(on)}";
    }

    // Reads the patterns of a switch, says which lines are never reached and what is left out.
    public static void AskCovering(BodyReader body, Place at, List<Fit> fits, List<Place> places, TypeId on, string rest)
    {
        var covering = new Covering { Contents = body.Contents, On = on };
        for (var i = 0; i < fits.Count; i++)
            if (!covering.Add(fits[i])) body.Wrong(places[i], "the lines above take all of this already");
        if (covering.Missing() is { } missing) body.Wrong(at, $"the switch leaves out {(missing == "_" ? rest : missing)}");
    }
}
