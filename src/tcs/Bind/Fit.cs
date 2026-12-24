using Common;
using Il;
using Shapes;

namespace Bind;

// What a pattern asks, without its syntax. A value of a type has one of several heads and more behind it: a union the case it holds, a T?
// nothing (0) or something (1), a tuple a single head with all its parts, everything else the value itself.
union Fit(AnyFit, OneFit, EitherFit);
record struct AnyFit(int? Gets); // everything; the local that takes it
record struct OneFit(Head Head, List<Fit> Inside);
record struct EitherFit(List<OneFit> Ways); // two or more
record struct Head(int Case, Constant? Value);

// What a switch looks at. The code can be read again and again: it is steady, or a tuple of what is steady.
record struct Subject(Place At, TypeId Type, Expression Code);

static class Fits
{
    public static Head Known(Constant value) => new Head(0, value);
    public static Head Case(int number) => new Head(number, null);

    // One fit for all sides of an `or`. A side that is an `or` itself gives its own.
    public static Fit Either(List<Fit> sides)
    {
        List<OneFit> ways = [];
        foreach (var side in sides)
            switch (side)
            {
                case AnyFit: return side;
                case OneFit one: ways.Add(one); break;
                case EitherFit either:
                    foreach (var way in either.Ways) ways.Add(way);
                    break;
            }
        return ways.Count == 1 ? ways[0] : new EitherFit(ways);
    }

    // Whether every value fits, whatever stands above. Only a tuple has more than one thing behind its head.
    public static bool IsEverything(Fit fit) => fit switch
    {
        AnyFit => true,
        OneFit one => one.Inside.Count > 1 && one.Inside.All(inside => IsEverything(inside)),
        EitherFit => false,
    };
}
