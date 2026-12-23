using Common;
using Il;
using Shapes;

namespace Bind;

// The code of one arm. Ends: whether its end can be reached.
record struct ArmCode(List<Statement> Code, bool Ends);

// The IL of a switch whose fits cover everything.
static class Switches
{
    public static List<Statement> Write(BodyReader body, Place at, Subject subject, List<Fit> fits, List<ArmCode> arms)
    {
        List<ArmCode> all = [];
        for (var i = 0; i < arms.Count; i++) all.Add(new ArmCode([.. Taken(at, fits[i], subject.Code, subject.Type, body.Contents), .. arms[i].Code], arms[i].Ends));
        return Choose(body, at, subject, fits, all);
    }

    static List<Statement> Choose(BodyReader body, Place at, Subject subject, List<Fit> fits, List<ArmCode> arms)
    {
        if (fits.Count == 0) return [];
        if (fits[0] is AnyFit) return arms[0].Code;
        if (fits.All(fit => IsFlat(fit)) && NumberOn(body.Contents, subject) is { } number) return ByNumber(body, at, subject, number, fits, arms);
        if (body.Table().InMaybe(subject.Type) is { } inside && ByMaybe(body, at, subject, inside, fits, arms) is { } split) return split;
        return OneByOne(body, at, subject, fits, arms);
    }

    // Whether a number decides it: no fit looks at what is behind the head.
    static bool IsFlat(Fit fit) => fit switch
    {
        AnyFit => true,
        OneFit one => one.Inside.All(inside => inside is AnyFit),
        EitherFit either => either.Ways.All(way => IsFlat(way)),
    };

    // What the IL switches on; null when the type has no numbers for its heads.
    static Expression? NumberOn(Contents contents, Subject subject)
    {
        if (subject.Type == Types.Int) return subject.Code;
        if (subject.Type == Types.Byte) return new Convert(NumberKind.Byte, NumberKind.Int, subject.Code);
        return contents.IsEnum(subject.Type) || contents.CasesOf(subject.Type) != null || contents.Table.InMaybe(subject.Type) != null ? subject.Code : null;
    }

    static List<Statement> ByNumber(BodyReader body, Place at, Subject subject, Expression on, List<Fit> fits, List<ArmCode> arms)
    {
        List<Arm> numbered = [];
        List<Statement>? rest = null;
        for (var i = 0; i < fits.Count && rest == null; i++)
            // To the IL a byte is an int, of which there are more than arms: so with all of them written, the last one takes the rest.
            if (fits[i] is AnyFit || i == fits.Count - 1 && subject.Type == Types.Byte) rest = arms[i].Code;
            else numbered.Add(new Arm(NumbersOf(fits[i]), arms[i].Code));
        // Of a T?, the line for everything may be there for null alone.
        var covering = new Covering { Contents = body.Contents, On = subject.Type };
        if (subject.Type != Types.Byte && covering.CountOf(subject.Type) is { } all && numbered.Sum(arm => arm.Numbers.Count) == all) rest = null;
        return [Writer.Make(at, new Switch(on, numbered, rest))];
    }

    static List<int> NumbersOf(Fit fit) => fit switch
    {
        AnyFit => [],
        OneFit one => [NumberOf(one.Head)],
        EitherFit either => either.Ways.Select(way => NumbersOf(way)[0]),
    };

    static int NumberOf(Head head) => head.Value is not { } value ? head.Case : value switch
    {
        int x => x,
        EnumConstant x => x.Number,
        _ => 0,
    };

    // A T? whose null has an arm of its own, or shares the last one: then only the content is left to look at.
    static List<Statement>? ByMaybe(BodyReader body, Place at, Subject subject, TypeId type, List<Fit> fits, List<ArmCode> arms)
    {
        var last = fits.Count - 1;
        var ofNull = fits.IndexOrNull(fit => fit is AnyFit || fit is OneFit one && one.Head.Case == 0);
        if (ofNull is not { } isNull) return null;
        List<Fit> insides = [];
        List<ArmCode> code = [];
        for (var i = 0; i < fits.Count; i++)
        {
            if (i == isNull && fits[i] is OneFit) continue;
            if (InsideOf(fits[i]) is not { } inside) return null;
            insides.Add(inside);
            code.Add(arms[i]);
        }
        var content = new Subject(at, type, new LoadCase(subject.Code, 1, type));
        var hasNothing = new IsCase(subject.Code, 0);
        if (fits[isNull] is OneFit) return [Writer.Make(at, new If(hasNothing, arms[isNull].Code, Choose(body, at, content, insides, code)))];

        // The last arm takes null as well: it stands behind, and all others leave before it.
        if (isNull != last) return null;
        var loop = body.NextLoop;
        body.NextLoop++;
        var leaving = code.Take(last).Select(arm => Leaving(at, loop, arm));
        var others = Choose(body, at, content, insides, [.. leaving, new ArmCode([], true)]);
        return [Writer.Make(at, new Loop(loop, [Writer.Make(at, new If(hasNothing, [], others)), .. Leaving(at, loop, arms[last]).Code], []))];
    }

    // What the fit asks of the content of a T?; null when it also takes null, unless it takes everything.
    static Fit? InsideOf(Fit fit)
    {
        switch (fit)
        {
            case AnyFit: return new AnyFit(null);
            case OneFit one: return one.Head.Case == 1 ? one.Inside[0] : null;
            case EitherFit either:
                List<Fit> ways = [];
                foreach (var way in either.Ways)
                {
                    if (InsideOf(way) is not { } inside) return null;
                    ways.Add(inside);
                }
                return new EitherFit(ways);
        }
        throw new Exception("a fit that is none of the three");
    }

    static ArmCode Leaving(Place at, int loop, ArmCode arm) =>
        arm.Ends ? new ArmCode([.. arm.Code, Writer.Make(at, new Break(loop))], false) : arm;

    // Each fit is asked in its turn. A loop that runs once stands around, so that an arm can leave it.
    static List<Statement> OneByOne(BodyReader body, Place at, Subject subject, List<Fit> fits, List<ArmCode> arms)
    {
        var loop = body.NextLoop;
        body.NextLoop++;
        List<Statement> all = [];
        for (var i = 0; i < fits.Count; i++)
        {
            var arm = Leaving(at, loop, arms[i]).Code;
            if (i < fits.Count - 1 && Asks(body.Contents, fits[i], subject.Code, subject.Type) is { } test) all.Add(Writer.Make(at, new If(test, arm, [])));
            else return [Writer.Make(at, new Loop(loop, [.. all, .. arm], []))];
        }
        return all;
    }

    // ---- One fit

    // Whether the value fits; null when every value does.
    public static Expression? Asks(Contents contents, Fit fit, Expression code, TypeId type) => fit switch
    {
        AnyFit => null,
        OneFit one => AsksOne(contents, one, code, type),
        EitherFit either => AsksEither(contents, either, code, type),
    };

    static Expression? AsksEither(Contents contents, EitherFit either, Expression code, TypeId type)
    {
        Expression? all = null;
        foreach (var way in either.Ways)
        {
            if (Asks(contents, way, code, type) is not { } test) return null;
            all = all is { } before ? new Or(before, test) : test;
        }
        return all;
    }

    static Expression? AsksOne(Contents contents, OneFit one, Expression code, TypeId type)
    {
        if (one.Head.Value is { } value) return IsConstant(code, value, type);
        var inside = InsidesOf(contents, one.Head, code, type);
        Expression? all = contents.Table.Of(type) is Tuple ? null : new IsCase(code, one.Head.Case);
        for (var i = 0; i < one.Inside.Count; i++)
            if (Asks(contents, one.Inside[i], inside[i].Code, inside[i].Type) is { } test) all = all is { } before ? new And(before, test) : test;
        return all;
    }

    static Expression IsConstant(Expression code, Constant value, TypeId type)
    {
        if (value is bool wanted) return wanted ? code : new Not(code);
        if (type == Types.Byte) return new Compare(Relation.Equal, NumberKind.Int, new Convert(NumberKind.Byte, NumberKind.Int, code), Numbers.Literal(value, Types.Int));
        return Numbers.KindOf(type) is { } kind
            ? new Compare(Relation.Equal, kind, code, Numbers.Literal(value, type))
            : new Equal(code, Numbers.Literal(value, type));
    }

    // What stands behind the head.
    static List<Subject> InsidesOf(Contents contents, Head head, Expression code, TypeId type)
    {
        var at = new Place(0, 0, 0);
        if (contents.Table.InMaybe(type) is { } content) return head.Case == 1 ? [new Subject(at, content, new LoadCase(code, 1, content))] : [];
        if (contents.CasesOf(type) is { } cases) return [new Subject(at, cases[head.Case], new LoadCase(code, head.Case, cases[head.Case]))];
        List<Subject> parts = [];
        if (contents.Table.Of(type) is Tuple tuple)
            for (var i = 0; i < tuple.Types.Count; i++) parts.Add(new Subject(at, tuple.Types[i], Conversions.Part(code, i, tuple.Types[i])));
        return parts;
    }

    // The names that the fit gives, set to what they stand for. Only where the value fits.
    public static List<Statement> Taken(Place at, Fit fit, Expression code, TypeId type, Contents contents)
    {
        switch (fit)
        {
            case AnyFit any: return any.Gets is { } local ? [Writer.Make(at, new StoreLocal(local, code))] : [];
            case OneFit one:
                List<Statement> all = [];
                var inside = InsidesOf(contents, one.Head, code, type);
                for (var i = 0; i < one.Inside.Count; i++)
                    foreach (var taken in Taken(at, one.Inside[i], inside[i].Code, inside[i].Type, contents)) all.Add(taken);
                return all;
            case EitherFit: return [];
        }
        throw new Exception("a fit that is none of the three");
    }

    // The locals of those names.
    public static List<int> LocalsOf(Fit fit)
    {
        if (fit is AnyFit any) return any.Gets is { } local ? [local] : [];
        List<int> all = [];
        if (fit is OneFit one)
            foreach (var inside in one.Inside)
                foreach (var local in LocalsOf(inside)) all.Add(local);
        return all;
    }
}
