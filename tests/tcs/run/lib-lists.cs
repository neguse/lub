// Lists, Find and the orders of Keys.
namespace LibLists;

enum Suit { Spade, Heart, Club }
record struct Card(Suit Suit, int Rank);
class Hero
{
    public required string Name;
    public int Level = 1;
}

static class Program
{
    static void Main()
    {
        Look();
        Change();
        Sort();
        SortMuch();
        Find();
        Orders();
    }

    static string Row(List<int> numbers) => numbers.Select(n => $"{n}").Join(" ");

    static void Look()
    {
        List<int> numbers = [3, 1, 4, 1, 5, 9, 2, 6];
        Console.WriteLine($"where {Row(numbers.Where(n => n > 3))}");
        Console.WriteLine($"select {Row(numbers.Select(n => n * 2))}");
        Console.WriteLine($"any {numbers.Any(n => n > 8)} {numbers.Any(n => n > 9)}, all {numbers.All(n => n > 0)} {numbers.All(n => n > 1)}");
        Console.WriteLine($"count {numbers.Count} {numbers.Count(n => n == 1)}, sum {numbers.Sum(n => n)}");
        List<int> edges = [int.MinValue, 0, int.MaxValue, 1, int.MaxValue, -1];
        Console.WriteLine($"sum to the edges {edges.Sum(n => n)} {edges.Take(2).Sum(n => n)} {edges.Sum(n => n == 0 ? long.MinValue : n > 1 ? long.MaxValue : n == 1 ? 1L : 0L)}");
        Console.WriteLine($"contains {numbers.Contains(9)} {numbers.Contains(7)}");
        Console.WriteLine($"take [{Row(numbers.Take(3))}] [{Row(numbers.Take(0))}] [{Row(numbers.Take(-1))}] [{Row(numbers.Take(99))}]");
        Console.WriteLine($"skip [{Row(numbers.Skip(6))}] [{Row(numbers.Skip(99))}] [{Row(numbers.Skip(-1))}]");
        Console.WriteLine($"repeat [{Row(Lists.Repeat(7, 3))}] [{Row(Lists.Repeat(7, 0))}]");
        List<int> none = [];
        Console.WriteLine($"none {none.Any(n => true)} {none.All(n => false)} {none.Sum(n => n)} {none.Count(n => true)}");
        // One rounding at the end, not one for each item.
        List<float> tenths = Lists.Repeat(0.1f, 10);
        Console.WriteLine($"sum of tenths {tenths.Sum(x => x)}");
        Console.WriteLine($"spread {Row([0, .. numbers.Take(2), .. none, 8])}");
    }

    static void Change()
    {
        List<string> words = ["b", "a", "c", "a"];
        words.Remove("a");
        words.Remove("z");
        Console.WriteLine($"remove {words.Join("")}");
        words.Insert(0, "x");
        words.Insert(words.Count, "y");
        words.Insert(2, "z");
        words.RemoveAt(1);
        Console.WriteLine($"insert {words.Join("")}");
        words[0] = "w";
        words.Clear();
        words.Add("n");
        Console.WriteLine($"clear {words.Join("")} {words.Count}");
        // An object goes by itself, a value by its parts.
        var ann = new Hero { Name = "Ann" };
        var other = new Hero { Name = "Ann" };
        List<Hero> heroes = [ann, other];
        heroes.Remove(other);
        Console.WriteLine($"heroes {heroes.Count} {heroes[0] == ann} {heroes.Contains(other)}");
        List<Card> cards = [new Card(Suit.Heart, 3), new Card(Suit.Club, 3)];
        cards.Remove(new Card(Suit.Heart, 3));
        Console.WriteLine($"cards {cards.Count} {cards[0].Suit == Suit.Club}");
    }

    static void Sort()
    {
        List<Card> cards = [new Card(Suit.Club, 2), new Card(Suit.Spade, 9), new Card(Suit.Heart, 2), new Card(Suit.Spade, 2), new Card(Suit.Heart, 9)];
        Console.WriteLine($"by rank {Hand(cards.OrderBy(card => card.Rank))}");
        Console.WriteLine($"by rank down {Hand(cards.OrderByDescending(card => card.Rank))}");
        Console.WriteLine($"by suit, then rank {Hand(cards.OrderBy(card => card.Rank).OrderBy(card => card.Suit))}");
        Console.WriteLine($"as it was {Hand(cards)}");
    }

    static string Hand(List<Card> cards) => cards.Select(card => $"{Letter(card.Suit)}{card.Rank}").Join(" ");

    static string Letter(Suit suit) => suit switch
    {
        Suit.Spade => "S",
        Suit.Heart => "H",
        Suit.Club => "C",
    };

    // Every length around the powers of two, in every kind of order: sorted, and equal keys as they stood.
    static void SortMuch()
    {
        var random = new Random { Seed = 7 };
        var wrong = 0;
        for (var count = 0; count < 140; count++)
        {
            for (var keys = 1; keys < 200; keys *= 5)
            {
                List<(int Key, int Place)> list = [];
                for (var i = 0; i < count; i++) list.Add((random.Next(keys), i));
                var up = list.OrderBy(one => one.Key);
                var down = list.OrderByDescending(one => one.Key);
                var again = up.OrderBy(one => one.Key);
                if (up.Count != count || down.Count != count) wrong++;
                for (var i = 0; i < count; i++)
                {
                    if (again[i].Place != up[i].Place) wrong++;
                    if (i == 0) continue;
                    if (up[i - 1].Key > up[i].Key || up[i - 1].Key == up[i].Key && up[i - 1].Place > up[i].Place) wrong++;
                    if (down[i - 1].Key < down[i].Key || down[i - 1].Key == down[i].Key && down[i - 1].Place > down[i].Place) wrong++;
                }
            }
        }
        Console.WriteLine($"sorted wrongly {wrong}");
    }

    static void Find()
    {
        List<int> numbers = [30, 10, 20, 10, 30];
        Console.WriteLine($"index {Shown(numbers.IndexOrNull(n => n == 10))} {Shown(numbers.IndexOrNull(n => n == 11))}");
        Console.WriteLine($"first {Shown(numbers.FirstOrNull(n => n < 30))} {Shown(numbers.FirstOrNull(n => n < 0))}");
        List<Hero> heroes = [new Hero { Name = "Ann", Level = 3 }, new Hero { Name = "Bob", Level = 1 }, new Hero { Name = "Cid", Level = 3 }, new Hero { Name = "Dan" }];
        Console.WriteLine($"first hero {Name(heroes.FirstOrNull(hero => hero.Level == 1))} {Name(heroes.FirstOrNull(hero => hero.Level == 9))}");
        // Of equal ones the first.
        Console.WriteLine($"least {Name(heroes.MinByOrNull(hero => hero.Level))}, most {Name(heroes.MaxByOrNull(hero => hero.Level))}");
        Console.WriteLine($"least {Shown(numbers.MinByOrNull(n => n))}, most {Shown(numbers.MaxByOrNull(n => n))}");
        List<int> none = [];
        List<Hero> nobody = [];
        Console.WriteLine($"none {Shown(none.MinByOrNull(n => n))} {Shown(none.MaxByOrNull(n => n))} {Name(nobody.MinByOrNull(hero => hero.Name))} {Name(nobody.MaxByOrNull(hero => hero.Name))}");
    }

    static string Shown(int? number) => number is { } n ? $"{n}" : "none";
    static string Name(Hero? hero) => hero is { } h ? h.Name : "none";

    static void Orders()
    {
        // By the numbers of the characters: U+FFFD before U+1F600, which UTF-16 has the other way round.
        List<string> words = ["b", "ab", "", "a", "\U0001F600", "\uFFFD", "B", "\u3042", "aa"];
        Console.WriteLine($"words {words.OrderBy(word => word).Select(word => $"<{word}>").Join("")}");
        List<bool> flags = [true, false, true];
        Console.WriteLine($"flags {flags.OrderBy(flag => flag).Select(flag => $"{flag}").Join(" ")}");
        List<float> reals = [1f, float.NaN, -0f, float.NegativeInfinity, 0f, float.PositiveInfinity, -1f];
        Console.WriteLine($"reals {reals.OrderBy(x => x).Select(x => $"{x}").Join(" ")}");
        List<long> longs = [long.MaxValue, 0L, long.MinValue, -1L];
        Console.WriteLine($"longs {longs.OrderBy(x => x).Select(x => $"{x}").Join(" ")}");
        List<byte> bytes = [200, 3, 127];
        Console.WriteLine($"bytes {bytes.OrderByDescending(x => x).Select(x => $"{x}").Join(" ")}");
    }
}
