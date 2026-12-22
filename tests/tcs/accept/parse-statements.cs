namespace Statements;

class Counter
{
    public int Count = 0;
    public List<int> Items = [];

    public void Add(int by)
    {
        this.Count += by;
        Count = this.Count + 1;
    }
    public Counter Self() => this;
}

record struct Cell(int X, int Y);
union Shape(Dot, Line);
record struct Dot(Cell At);
record struct Line(Cell From, Cell To);

static class Every
{
    const int Most = int.MaxValue;
    static int total = 0;
    static readonly Grid<int> Board = Grid<int>.Make(3, 3, 0);

    static void Locals(List<int> list)
    {
        var a = 1;
        int b = 2;
        List<int> c = [];
        List<List<int>> d = [[1], []];
        Cell? e = null;
        Dictionary<string, List<int>> f = [("one", [1])];
        (int Low, int High) g = (1, 2);
        (int Low, int High)? h = null;
        var (i, j) = g;
        var (_, k) = (a, b);
        _ = i + j + k;
        _ = list.Count;
        c.Add(a);
    }

    static void Places(Counter counter, List<Cell> cells, Dictionary<string, int> map)
    {
        total = 1;
        counter.Count = 2;
        counter.Self().Count = 3;
        counter.Self().Items[0] = 4;
        cells[cells.Count - 1] = new Cell(1, 2);
        map["one"] = 1;
        Board[1, 2] = 3;
        Every.total = 4;
        total += 1;
        total -= 2;
        total *= 3;
        total /= 4;
        total %= 5;
        total &= 6;
        total |= 7;
        total ^= 8;
        total <<= 1;
        total >>= 2;
        total >>>= 3;
        total++;
        counter.Items[0]--;
        Board[0, 0]++;
        counter.Add(1);
        Every.Locals([1]);
        cells.Select(cell => cell.X).Add(3);
        {
            var inside = 1;
            total = inside;
        }
        { }
    }

    static int Ifs(int x)
    {
        if (x == 1) return 1;
        if (x == 2) total = 2;
        else total = 3;
        if (x == 3)
        {
            total = 4;
        }
        else if (x == 4) total = 5;
        else
        {
            total = 6;
        }
        if (x == 5)
            if (x == 6) total = 7;
            else total = 8;
        return 0;
    }

    static string Switches(int number, Shape shape, string? text)
    {
        switch (number)
        {
            case 1: return "one";
            case -2 or 3:
            {
                total = 1;
                break;
            }
            case Most:
                total = 2;
                total = 3;
                break;
            default:
                break;
        }
        switch (shape)
        {
            case Dot:
                break;
            case Line line:
                total = line.From.X;
                break;
        }
        switch (text)
        {
            case null: throw new Exception("no text");
            case { } some: return some;
            default: return "";
        }
    }

    static int Loops(List<List<int>> rows)
    {
        var i = 0;
        while (i < 3) i++;
        while (true)
        {
            i--;
            if (i < 0) break;
        }
        for (var j = 0; j < 3; j++) total += j;
        for (int j = 9; j >= 0; j -= 3)
        {
            if (j == 6) continue;
            total += j;
        }
        for (long j = 1; j < 100; j = j * 2) total++;
        for (var step = 0; step < 3; Step(step)) step++;
        foreach (var row in rows) total += row.Count;
        foreach (var (key, value) in new Dictionary<int, int> { }.Pairs()) total += key * value;
        foreach (var (_, value) in Pairs()) total += value;
        rows: foreach (var row in rows)
        {
            columns: foreach (var cell in row)
            {
                if (cell == 0) continue rows;
                if (cell == 1) continue columns;
                if (cell == 2) break rows;
                break columns;
            }
        }
        outer: while (true)
            for (var j = 0; j < 3; j++)
                break outer;
        again: for (var j = 0; j < 3; j++) continue again;
        return total;
    }

    static List<(int Key, int Value)> Pairs() => [];
    static void Step(int step) => Places(new Counter { }, [], []);

    static void Leave(bool isEarly)
    {
        if (isEarly) return;
        throw new Exception($"{isEarly}");
    }
}
