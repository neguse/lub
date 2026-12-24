// Chapter 8: every statement.
namespace Harvest;

record struct Seed(string Name, int Days);

class Field
{
    public List<Seed> Seeds = [];
    public int Water = 0;
}

static class Work
{
    static int days = 0;

    static void Grow(Field field, Grid<int> soil, Dictionary<string, int> store)
    {
        var x = 1;
        int y = 2;
        Seed? best = null;
        List<int> found = [];
        x = y;
        x += 2;
        x -= y;
        x *= 3;
        x /= 2;
        x %= 5;
        x &= 0xFF;
        x |= 1;
        x ^= y;
        x <<= 2;
        x >>= 1;
        x >>>= 1;
        x++;
        y--;
        field.Water += x;
        days++;
        soil[0, 1] = field.Water;
        soil[0, 1] += 2;
        store["corn"] = 3;
        store["corn"]--;
        found.Add(y);
        found[0]++;
        _ = field.Seeds.Any(seed => seed.Days > 3);
        if (best == null) best = new Seed("corn", 1);
        {
            var inside = best;
            x = inside == null ? 0 : 1;
        }
        Wait(x);
    }

    static void Wait(int count)
    {
        if (count < 0) return;
        else if (count == 0) days++;
        else
        {
            while (count > 0) count--;
        }
        for (var i = 0; i < 3; i++) days += i;
        for (int i = 10; i > 0; i -= 3)
        {
            if (i == 4) continue;
            if (i == 1) break;
        }
        for (var i = 0; i < 2; Step()) i++;
    }

    static void Step()
    {
        days++;
    }

    static string Best(Dictionary<string, int> store)
    {
        var best = "";
        foreach (var (name, count) in store.Pairs())
        {
            if (best == "" || count > (store.GetOrNull(best) ?? 0)) best = name;
        }
        foreach (var (name, _) in store.Pairs()) if (name == "gold") return name;
        return best;
    }

    static (int X, int Y)? Find(Grid<int> soil, int wanted)
    {
    rows: for (var y = 0; y < soil.Height(); y++)
        {
            for (var x = 0; x < soil.Width(); x++)
            {
                if (soil[x, y] < 0) continue rows;
                if (soil[x, y] == wanted) return (x, y);
                if (soil[x, y] > 100) break rows;
            }
        }
        return null;
    }

    static int Price(string name, int day)
    {
        var price = 0;
        switch (name)
        {
            case "corn":
                price = 10;
                break;
            case "rice" or "bean":
                price = 20;
                if (day > 3) break;
                price++;
                break;
            case "gold":
                throw new Exception("nobody sells gold");
            default:
                return 1;
        }
        return price * day;
    }

    static int Forever(int start)
    {
        while (true)
        {
            start *= 2;
            if (start > 100) return start;
        }
    }

    static int Last(List<int> numbers) => numbers.Count > 0 ? numbers[numbers.Count - 1] : throw new Exception("there is no number");
}
