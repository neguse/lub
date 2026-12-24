// Dictionary, HashSet and the hashes of Keys.
namespace LibDictionary;

enum Suit { Spade, Heart, Club }
record struct Card(Suit Suit, int Rank);
record struct Place(int X, int Y);
record struct Entry(int Key, int Value);
record struct Spot(string Room, Card? Card, float Height);
record struct Gone();
union Target(Card, string, Gone);
class Hero
{
    public required string Name;
}

static class Program
{
    static void Main()
    {
        Use();
        Kinds();
        Order();
        Sets();
        AgainstPairs(3, 1);
        AgainstPairs(40, 2);
        AgainstPairs(3000, 3);
        Grow();
        Shrink();
    }

    static string Row(Dictionary<string, int> map) => map.Pairs().Select(pair => $"{pair.Key}={pair.Value}").Join(" ");
    static string Shown(int? number) => number is { } n ? $"{n}" : "none";

    static void Use()
    {
        Dictionary<string, int> map = [("a", 1), ("b", 2), ("a", 3)];
        Console.WriteLine($"{map.Count}: {Row(map)}");
        map["c"] = 4;
        map["b"] += 10;
        Console.WriteLine($"{map.Count}: {Row(map)}");
        Console.WriteLine($"{map["b"]} {Shown(map.GetOrNull("c"))} {Shown(map.GetOrNull("d"))} {map.ContainsKey("a")} {map.ContainsKey("A")}");
        map.Remove("a");
        map.Remove("a");
        map["a"] = 5;
        Console.WriteLine($"{map.Count}: {Row(map)}");
        map.Clear();
        Console.WriteLine($"{map.Count}: {Row(map)}{map.ContainsKey("a")}");
        map["z"] = 6;
        Console.WriteLine($"{map.Count}: {Row(map)}");
        Dictionary<int, Hero> heroes = [];
        heroes[7] = new Hero { Name = "Ann" };
        Console.WriteLine($"{(heroes.GetOrNull(7) is { } hero ? hero.Name : "none")} {(heroes.GetOrNull(8) is { } other ? other.Name : "none")}");
    }

    // Every kind of key: the same value finds the entry again, another one does not.
    static void Kinds()
    {
        Dictionary<Card, int> cards = [(new Card(Suit.Heart, 3), 1), (new Card(Suit.Club, 3), 2)];
        Console.WriteLine($"cards {Shown(cards.GetOrNull(new Card(Suit.Club, 3)))} {Shown(cards.GetOrNull(new Card(Suit.Club, 4)))}");
        Dictionary<Suit, int> suits = [(Suit.Spade, 1), (Suit.Club, 2)];
        Console.WriteLine($"suits {Shown(suits.GetOrNull(Suit.Club))} {Shown(suits.GetOrNull(Suit.Heart))}");
        Dictionary<Place, int> places = [(new Place(1, 2), 1), (new Place(2, 1), 2), (new Place(-1, 2), 3)];
        Console.WriteLine($"places {Shown(places.GetOrNull(new Place(2, 1)))} {Shown(places.GetOrNull(new Place(-1, 2)))} {Shown(places.GetOrNull(new Place(2, 2)))}");
        Dictionary<Spot, int> spots = [];
        spots[new Spot("hall", null, 0f)] = 1;
        spots[new Spot("hall", new Card(Suit.Heart, 1), 1.5f)] = 2;
        Console.WriteLine($"spots {Shown(spots.GetOrNull(new Spot("hall", null, 0f)))} {Shown(spots.GetOrNull(new Spot("hall", null, -0f)))} {Shown(spots.GetOrNull(new Spot("hall", new Card(Suit.Heart, 1), 1.5f)))} {Shown(spots.GetOrNull(new Spot("yard", null, 0f)))}");
        Dictionary<Target, int> targets = [];
        targets[new Card(Suit.Heart, 3)] = 1;
        targets["door"] = 2;
        targets[new Gone()] = 3;
        Console.WriteLine($"targets {Shown(targets.GetOrNull(new Card(Suit.Heart, 3)))} {Shown(targets.GetOrNull("door"))} {Shown(targets.GetOrNull(new Gone()))} {Shown(targets.GetOrNull("wall"))} {Shown(targets.GetOrNull(new Card(Suit.Heart, 4)))}");
        Target door = "door";
        Dictionary<Target?, int> some = [(door, 1), (null, 2), (new Gone(), 3)];
        Console.WriteLine($"some {some.Count} {Shown(some.GetOrNull("door"))} {Shown(some.GetOrNull(null))} {Shown(some.GetOrNull(new Gone()))} {Shown(some.GetOrNull("wall"))}");
        some.Remove(null);
        Console.WriteLine($"some {some.Count} {Shown(some.GetOrNull(null))} {some.ContainsKey("door")}");
        HashSet<Target?> any = [null, door, null, "door"];
        Console.WriteLine($"any {any.Count} {any.Contains(null)} {any.Contains("door")} {any.Contains("wall")}");
        var ann = new Hero { Name = "Ann" };
        var other = new Hero { Name = "Ann" };
        Dictionary<Hero, int> heroes = [(ann, 1)];
        Console.WriteLine($"heroes {Shown(heroes.GetOrNull(ann))} {Shown(heroes.GetOrNull(other))}");
        Dictionary<float, int> reals = [(0f, 1), (float.NaN, 2), (0.1f, 3)];
        Console.WriteLine($"reals {Shown(reals.GetOrNull(-0f))} {Shown(reals.GetOrNull(float.NaN))} {Shown(reals.GetOrNull(0.1f))} {Shown(reals.GetOrNull(0.2f))}");
        Dictionary<long, int> longs = [(1L << 40, 1), (1L << 41, 2), (-1L, 3)];
        Console.WriteLine($"longs {Shown(longs.GetOrNull(1L << 41))} {Shown(longs.GetOrNull(-1L))} {Shown(longs.GetOrNull(0L))}");
    }

    static void Order()
    {
        Dictionary<int, string> map = [];
        for (var i = 0; i < 9; i++) map[i * 7 % 9] = $"{i}";
        map.Remove(7);
        map.Remove(0);
        map[0] = "new";
        map[5] = "changed";
        Console.WriteLine(map.Pairs().Select(pair => $"{pair.Key}:{pair.Value}").Join(" "));
        // What Pairs gives does not change with the dictionary.
        foreach (var pair in map.Pairs())
            if (pair.Key % 2 == 0) map.Remove(pair.Key);
        Console.WriteLine(map.Pairs().Select(pair => $"{pair.Key}:{pair.Value}").Join(" "));
    }

    static void Sets()
    {
        HashSet<string> words = [];
        foreach (var word in "the cat and the dog and the bird".SplitBy(" ")) words.Add(word);
        Console.WriteLine($"{words.Count}: {words.Items().Join(" ")}");
        words.Remove("cat");
        words.Remove("cow");
        Console.WriteLine($"{words.Count} {words.Contains("cat")} {words.Contains("dog")}: {words.Items().Join(" ")}");
        words.Clear();
        Console.WriteLine($"{words.Count} {words.Contains("dog")} {words.Items().Count}");
        HashSet<int> numbers = [3, 1, 3];
        Console.WriteLine($"{numbers.Count}: {numbers.Items().Select(n => $"{n}").Join(" ")}");
    }

    // The same steps on a dictionary and on a plain list of pairs.
    static void AgainstPairs(int keys, long seed)
    {
        var random = new Random { Seed = seed };
        Dictionary<int, int> map = [];
        List<Entry> pairs = [];
        var wrong = 0;
        for (var step = 0; step < 20000; step++)
        {
            // Now more is added and now more is removed.
            var adds = step / 2500 % 2 == 0 ? 7 : 2;
            var key = random.Next(keys) * 1024 - 5;
            var at = pairs.IndexOrNull(pair => pair.Key == key);
            if (Shown(map.GetOrNull(key)) != (at is { } found ? $"{pairs[found].Value}" : "none")) wrong++;
            if (random.Next(10) < adds)
            {
                map[key] = step;
                if (at is { } place) pairs[place] = new Entry(key, step);
                else pairs.Add(new Entry(key, step));
            }
            else
            {
                map.Remove(key);
                if (at is { } place) pairs.RemoveAt(place);
            }
            if (map.Count != pairs.Count) wrong++;
            if (step % 100 == 0 && !Same(map.Pairs().Select(pair => new Entry(pair.Key, pair.Value)), pairs)) wrong++;
            if (random.Next(5000) == 0)
            {
                map.Clear();
                pairs.Clear();
            }
        }
        Console.WriteLine($"{keys} keys, wrong {wrong}");
    }

    static bool Same(List<Entry> a, List<Entry> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    static void Grow()
    {
        Dictionary<string, int> map = [];
        for (var i = 0; i < 50000; i++) map[$"key {i}"] = i;
        var sum = 0L;
        for (var i = 0; i < 50000; i++) sum += map[$"key {i}"];
        for (var i = 0; i < 50000; i++)
            if (i % 100 != 0) map.Remove($"key {i}");
        Console.WriteLine($"{sum} {map.Count} {map["key 4900"]} {map.Pairs()[1].Key}");
    }

    // What it takes to remove an entry goes by how many there are, and not by how many there were once: otherwise this takes minutes.
    static void Shrink()
    {
        Dictionary<int, int> map = [];
        for (var i = 0; i < 300000; i++) map[i] = i;
        for (var i = 0; i < 300000; i++) map.Remove(i);
        for (var i = 0; i < 300000; i++)
        {
            map[i] = i;
            map.Remove(i - 2);
        }
        Console.WriteLine(map.Pairs().Select(pair => $"{pair.Key}").Join(" "));
    }
}
