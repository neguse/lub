// Chapter 8: statements, the places that get a value, and what a condition knows behind it.
enum Kind { Bat, Slime }
record struct Cell(int X, int Y);
record struct Wide(Cell Low, Cell High, string Name = "");
class Enemy
{
    public Cell At = new Cell(1, 2);
    public Wide Wide = new Wide(new Cell(0, 0), new Cell(1, 1));
    public List<Cell> Way = [];
    public Enemy? Next = null;
    public List<List<int>> Rows = [];
    public byte Hp = 3;
    public long Score = 0;
    public float Speed = 1;
    public string? Name = null;
}

static class Statements
{
    static int count = 0;
    static Cell last = new Cell(0, 0);
    static int Next() => count > 3 ? 1 : 2;
    const long Far = 5_000_000_000L;
    const int Most = int.MaxValue;
    const byte Four = 4;

    static void Declared(bool isOpen, List<int> all, Enemy enemy)
    {
        var a = 3;
        int b = a;
        long c = b;
        double d = c;
        float e = 1.5f;
        List<int> f = [];
        List<string>? g = null;
        Kind h = isOpen ? Kind.Bat : Kind.Slime;
        (int Low, int High) j = (1, 2);
        var (k, l) = (1, "a");
        var (m, _) = j;
        (long Low, double? High) i = j;
        int? r = isOpen ? null : 3;
        byte s = 255;
        var t = Four;
        _ = (a, b, c, d, e, f, g, h, i);
        _ = $"{k}{l}{m}{j.High}{s}{t}";
        _ = r;
        _ = Next();
        _ = all;
        _ = enemy.At;
        _ = h;
        Next2();
        Add(3);
    }
    static void Next2() { }
    static void Add(int n) { count += n; }
    static void Twice(int n) => Add(n * 2);

    static void Places(Enemy enemy, Dictionary<string, int> map, Grid<Cell> grid)
    {
        count = 3;
        last = new Cell(1, 2);
        enemy.At = last with { X = 3 };
        enemy.Way = [last, enemy.At];
        enemy.Way[0] = new Cell(5, 6);
        enemy.Way[enemy.Way.Count - 1] = enemy.Way[0] with { Y = 7 };
        enemy.Next = enemy;
        enemy.Next = null;
        enemy.Rows = [[1, 2], []];
        enemy.Rows[0][1] = 3;
        enemy.Rows[Next()][Next() - 1] += 3;
        enemy.Name = "a";
        enemy.Name = null;
        map["a"] = 1;
        map["a"] += 2;
        map["b"]++;
        grid[1, 2] = last;
        grid[Next(), 2] = grid[0, 0] with { X = 4 };
        if (enemy.Next is { } next) next.At = last;
        // An assignment that also gives its value does not exist, one behind another does.
        count = Next();
    }

    static void Counting(Enemy enemy, List<long> longs, List<float> floats)
    {
        enemy.Hp += 5;
        enemy.Hp -= 1;
        enemy.Hp *= 2;
        enemy.Hp /= 2;
        enemy.Hp %= 7;
        enemy.Hp <<= 1;
        enemy.Hp >>= 1;
        enemy.Hp >>>= 1;
        enemy.Hp |= 3;
        enemy.Hp &= 3;
        enemy.Hp ^= 3;
        enemy.Hp++;
        enemy.Hp--;
        enemy.Score += count;
        enemy.Score <<= count;
        enemy.Speed += count;
        enemy.Speed += enemy.Score;
        enemy.Speed--;
        longs[Next()] += enemy.Hp;
        longs[0]++;
        floats[0] *= count;
        var isOpen = true;
        isOpen &= count > 3;
        isOpen |= count > 4;
        isOpen ^= true;
        count += isOpen ? 1 : 0;
    }

    static int Ways(int n)
    {
        if (n == 0) return 1;
        else if (n == 1) return 2;
        else
        {
            while (true)
            {
                n--;
                if (n == 3) return n;
            }
        }
    }

    static int Endless(int n)
    {
        while (true)
        {
            n++;
            if (n > 3) break;
        }
        for (var i = 0L; i < 3 && n > 0; i += 2) n--;
        while (n > 0) n--;
        while (true) n = Ways(n);
    }

    static int Stops(int n)
    {
        if (n > 3) throw new Exception("too much");
        {
            var inside = n;
            if (inside > 1) return inside;
        }
        throw new Exception($"no way {n}");
    }

    static int Known(Enemy? enemy, int? number, bool isOpen)
    {
        if (enemy is not { } there || number is not { } n) return 0;
        if (!(isOpen && there.Next is { } next)) return n;
        if (next.Next is { } far && far.Hp > 3 || isOpen) return next.Hp;
        while (there.Next is not { } last && n > 3)
        {
            if (isOpen) return 3;
        }
        if (there.Next is not { } again) return 4;
        return again.Hp + (there.Name is { } name && name == "a" ? name.Chars().Count : 0);
    }

    // What a pattern has not given has a value once it is set.
    static int Given(int? number, bool isOpen)
    {
        if (number is { } known || isOpen)
        {
            known = 1;
            known += known;
            known++;
            return known;
        }
        return 0;
    }

    static string Sections(Kind kind, int n, string word, bool isOpen, byte small, long big)
    {
        switch (kind)
        {
            case Kind.Bat: count++; break;
            default: break;
        }
        switch (n)
        {
            case 1 or 2 or 4:
                count++;
                break;
            case -3: throw new Exception("no");
            case Most: return "most";
            default: break;
        }
        switch (small) { case 0: return "0"; case 255: break; default: break; }
        switch (big) { case Far: return "big"; case 1: return "one"; default: break; }
        switch (word)
        {
            case "a": return "b";
            case "" or "b": break;
            default: return word;
        }
        switch ((kind, isOpen))
        {
            case (Kind.Bat, true): return "x";
            case (Kind.Bat, false) or (Kind.Slime, _):
                foreach (var one in Enum.GetValues<Kind>())
                {
                    if (one == kind) continue;
                    break;
                }
                return "y";
        }
        return "";
    }
}
