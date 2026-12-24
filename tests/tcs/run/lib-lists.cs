// Lists, Find and the orders of Keys.
namespace LibLists;

enum Suit { Spade, Heart, Club }
record struct Card(Suit Suit, int Rank);
class Hero
{
    public required string Name;
    public int Level = 1;
}
union Prize(int, string, Card);
union Reward(Prize, Hero);
record struct Chest(Prize? Prize, int Coins);

static class Program
{
    static void Main()
    {
        Look();
        Ask();
        Given();
        Change();
        Maybe();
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

    static bool IsAbove(int number, int limit, List<int> asked)
    {
        asked.Add(number);
        return number > limit;
    }

    static int Of(int number, List<int> asked)
    {
        asked.Add(number);
        return number;
    }

    // A function gets the items from the first on, each of them once, and none behind the one that gives the answer.
    static void Ask()
    {
        List<int> numbers = [3, 1, 4, 1, 5];
        List<int> asked = [];
        var isAny = numbers.Any(n => IsAbove(n, 3, asked));
        asked.Add(0);
        var isAll = numbers.All(n => IsAbove(n, 2, asked));
        asked.Add(0);
        var first = numbers.FirstOrNull(n => IsAbove(n, 3, asked));
        asked.Add(0);
        var index = numbers.IndexOrNull(n => IsAbove(n, 3, asked));
        Console.WriteLine($"asked {isAny} {isAll} {Shown(first)} {Shown(index)}: {Row(asked)}");
        asked.Clear();
        var count = numbers.Where(n => IsAbove(n, 3, asked)).Count + numbers.Select(n => Of(n, asked)).Count + numbers.Count(n => IsAbove(n, 3, asked));
        asked.Add(0);
        var sum = numbers.Sum(n => Of(n, asked));
        asked.Add(0);
        var sorted = numbers.OrderBy(n => Of(n, asked))[0] + numbers.OrderByDescending(n => Of(n, asked))[0];
        asked.Add(0);
        Console.WriteLine($"asked {count} {sum} {sorted} {Shown(numbers.MinByOrNull(n => Of(n, asked)))} {Shown(numbers.MaxByOrNull(n => Of(n, asked)))}: {Row(asked)}");
    }

    // What comes out is what the function was asked about, whatever it does to the list.
    static List<int> numbers = [];
    static List<Hero> heroes = [];

    static void Given()
    {
        numbers = [3, 1, 2];
        Console.WriteLine($"given {numbers.Any(n => Removed(true))} {numbers.Count} {Shown(numbers.IndexOrNull(n => Removed(true)))} {numbers.Count}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Shown(numbers.FirstOrNull(n => Removed(true)))} {Shown(numbers.FirstOrNull(n => n == 2 && Removed(true)))} {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {numbers.All(n => !Removed(true))} {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Shown(numbers.MinByOrNull(n => Replaced(n)))} {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Shown(numbers.MaxByOrNull(n => Replaced(n)))} {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Row(numbers.OrderBy(n => Replaced(n)))}, {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Row(numbers.OrderByDescending(n => Replaced(n)))}, {Row(numbers)}");
        numbers = [3, 1, 2];
        Console.WriteLine($"given {Row(numbers.Where(n => Replaced(n) > 1))}, {Row(numbers)}");
        heroes = [new Hero { Name = "Ann", Level = 2 }, new Hero { Name = "Bob" }];
        Console.WriteLine($"given {Name(heroes.FirstOrNull(hero => Dismissed()))} {heroes.Count}");
        heroes = [new Hero { Name = "Ann", Level = 2 }, new Hero { Name = "Bob" }];
        Console.WriteLine($"given {Name(heroes.MinByOrNull(hero => Renamed(hero)))} {heroes.Select(hero => hero.Name).Join(" ")}");
        heroes = [new Hero { Name = "Ann", Level = 2 }, new Hero { Name = "Bob" }];
        Console.WriteLine($"given {Name(heroes.MaxByOrNull(hero => Renamed(hero)))} {heroes.Select(hero => hero.Name).Join(" ")}");
    }

    static bool Removed(bool answer)
    {
        numbers.RemoveAt(0);
        return answer;
    }

    // Another item stands in the place of the one that is asked about, and it has another key.
    static int Replaced(int n)
    {
        if (numbers.IndexOrNull(other => other == n) is { } at) numbers[at] = 10 - n;
        return n;
    }

    static bool Dismissed()
    {
        heroes.RemoveAt(0);
        return true;
    }

    static int Renamed(Hero hero)
    {
        if (heroes.IndexOrNull(other => other == hero) is { } at) heroes[at] = new Hero { Name = $"not {hero.Name}" };
        return hero.Level;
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
        List<float> reals = [1f, float.NaN, -0f, float.NaN];
        reals.Remove(float.NaN);
        Console.WriteLine($"reals {reals.Contains(float.NaN)} {reals.Contains(0f)} {reals.Select(x => $"{x}").Join(" ")}");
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

    // A union that can be missing, alone, in another one and as a part.
    static void Maybe()
    {
        Prize five = 5;
        Prize rope = "rope";
        Prize club = new Card(Suit.Club, 1);
        List<Prize?> prizes = [five, rope, club];
        Console.WriteLine($"maybe {prizes.Contains(null)} {prizes.Contains(five)} {prizes.Contains("rope")} {prizes.Contains(new Card(Suit.Club, 1))} {prizes.Contains(6)} {prizes.Contains("5")}");
        prizes.Remove(null);
        prizes.Remove("sword");
        prizes.Add(null);
        prizes.Add(null);
        Console.WriteLine($"maybe {prizes.Count} {prizes.Contains(null)}");
        prizes.Remove(null);
        prizes.Remove("rope");
        Console.WriteLine($"maybe {prizes.Count} {prizes[0] == null} {prizes[1] == null} {prizes[2] == null} {prizes.Contains(null)} {prizes.Contains("rope")}");
        Reward first = five;
        Reward second = new Hero { Name = "Ann" };
        List<Reward?> rewards = [first, second];
        Console.WriteLine($"maybe {rewards.Contains(null)} {rewards.Contains(first)} {rewards.Contains(second)}");
        rewards = [null, second];
        Console.WriteLine($"maybe {rewards.Contains(null)} {rewards.Contains(first)} {rewards.Contains(second)}");
        List<Chest> chests = [new Chest(five, 1), new Chest(null, 2)];
        Console.WriteLine($"maybe {chests.Contains(new Chest(null, 1))} {chests.Contains(new Chest(5, 1))} {chests.Contains(new Chest(5, 2))} {chests.Contains(new Chest(null, 2))} {chests[0] == chests[1]} {chests[1] == chests[0]}");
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
