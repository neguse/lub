// Chapter 13: is, switch, and the paths on which a name can be read (chapter 12).
namespace Garden;

enum Season { Spring, Summer, Autumn, Winter }

record struct Rose(int Petals);

record struct Oak(int Age, bool IsOld);

record struct Weed();

union Plant(Rose, Oak, Weed);

static class Watching
{
    const int Lucky = 7;
    const int Most = int.MaxValue;

    static string Name(Plant plant) => plant switch
    {
        Rose rose => $"a rose with {rose.Petals}",
        Oak oak => oak.IsOld ? "an old oak" : "an oak",
        Weed => "a weed",
    };

    static bool IsTree(Plant plant) => plant is Oak;
    static bool IsNice(Plant plant) => plant is Rose or Oak;
    static bool IsNoWeed(Plant? plant) => plant is not Weed;

    static int Water(Season season, bool isDry) => (season, isDry) switch
    {
        (Season.Summer, true) => 3,
        (Season.Summer, false) => 2,
        (Season.Winter, _) => 0,
        (Season.Spring or Season.Autumn, var dry) => dry ? 2 : 1,
    };

    static int Score(int number) => number switch
    {
        Lucky => 100,
        -1 or 0 => 0,
        Most => 1,
        var other => other * 2,
    };

    static int Count(string? word) => word switch
    {
        "one" => 1,
        """two""" => 2,
        null => 0,
        _ => throw new Exception("too many"),
    };

    static int Sum(int? a, Plant? plant)
    {
        var sum = a switch { null => 0, { } number => number };
        sum += plant switch { null => 0, Rose rose => rose.Petals, Oak or Weed => 1 };
        if (a is not { } value) return sum;
        sum += value;
        if (plant is Oak oak && oak.Age > value || sum > 100) return sum;
        while (plant is Rose rose && rose.Petals > sum) sum += rose.Petals;
        if (!(plant is Rose last)) return sum;
        return sum + last.Petals;
    }

    static string Describe(Plant plant, bool isWet)
    {
        switch (plant)
        {
            case Rose rose:
                return $"{rose.Petals}";
            case Oak oak:
                var age = oak.Age;
                return $"{age}";
            case Weed:
                break;
        }
        switch ((plant, isWet))
        {
            case (Weed, true):
                return "a wet weed";
            case (_, false):
                return "dry";
            default:
                break;
        }
        switch (isWet)
        {
            case true:
                return "wet";
            case false:
                break;
        }
        return "dry";
    }
}

static class Doors
{
    static int NumberOf(Door? door, bool? isWet) => (door, isWet) switch
    {
        (null, null) => 0,
        (null, true or false) => 1,
        (Door.Open or Door.Shut, _) => 2,
    };

    static string NameOf(Door? door) => door switch { null => "none", Door.Open => "open", Door.Shut => "shut" };
}

enum Door { Open, Shut }
