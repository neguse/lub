namespace Patterns;

record struct Hit(int Power);
record struct Miss();
record struct Late(string Why);
union Shot(Hit, Miss, Late);
union Tree<T>(Leaf<T>, Branch<T>);
record struct Leaf<T>(T Item);
class Branch<T>
{
    public required List<Tree<T>> Parts;
}
union Datum(long, string, bool);
enum Side { Left, Right, Up }
static class Limits
{
    public const int Most = int.MaxValue;
    public const int Least = int.MinValue;
}

static class Every
{
    const int Three = 3;

    static int Questions(Shot shot, Shot? maybe, Tree<int> tree, Datum value, int? number)
    {
        if (shot is Hit) return 1;
        if (shot is Hit hit) return hit.Power;
        if (shot is Miss or Late) return 2;
        if (shot is not Hit) return 3;
        if (shot is not Hit other) return 4;
        if (maybe is { } some && some is Late late && late.Why == "") return other.Power;
        if (maybe is not { } sure) return 5;
        if (tree is Leaf<int> leaf || sure is Miss == true) return 6;
        if (tree is Leaf<int> or Branch<int>) return 7;
        if (value is long || value is string text && text == "") return 8;
        if (value is bool or string) return 9;
        if (number is { } n && n > 1 && !(shot is Hit)) return 10;
        return maybe is Miss ? 11 : maybe is Hit ? 12 : 13;
    }

    static int OneOfAll(Shot? shot) => shot switch
    {
        null => 0,
        Hit hit => hit.Power,
        Miss or Late => 1,
    };

    static int OfTrees(Tree<int> tree) => tree switch
    {
        Leaf<int> leaf => leaf.Item,
        Branch<int> => 1,
    };

    static string OfValues(Datum value) => value switch
    {
        long number => $"{number}",
        string text => text,
        bool => "bool",
    };

    static int OfNumbers(int number) => number switch
    {
        0 => 0,
        -1 or 1 => 1,
        Three => 2,
        Limits.Most or Limits.Least => 3,
        0xFF or 1_000 => 4,
        'a' or 'z' => 5,
        var other => other,
    };

    static int BelowZero(int? number) => number switch
    {
        -1 or Three => 1,
        null or -2 or -3 => 2,
        5 or -5 or 'a' or -6 => 3,
        _ => 0,
    };

    static int OfTexts(string text, bool isLoud) => (text, isLoud) switch
    {
        ("a", true) => 1,
        ("b" or "c", _) => 2,
        (var other, false) => other.Chars().Count,
        _ => 3,
    };

    static int OfSides(Side a, Side b, Shot shot) => (a, b, shot) switch
    {
        (Side.Left, Side.Left or Side.Right, Hit hit) => hit.Power,
        (Side.Right, _, Miss or Late) => 1,
        _ => 2,
    };

    static int OfPairs(int? a, int? b)
    {
        switch ((a, b))
        {
            case (null, null): return 0;
            case (null, { } y): return y;
            case ({ } x, null): return x;
            case ({ } x, { } y): return x + y;
        }
        return 4;
    }

    static bool OfBools(bool a) => a switch { true => false, false => true };

    static int Cases(Shot shot, Tree<int> tree, Side side)
    {
        switch (tree)
        {
            case Leaf<int>: break;
            case Branch<int> branch: return branch.Parts.Count;
        }
        switch (side)
        {
            case Side.Left or Side.Right: break;
            case Side.Up: break;
        }
        switch (shot)
        {
            case Hit or Miss: return 1;
            case Late late: return late.Why.Chars().Count;
        }
        return 0;
    }
}
