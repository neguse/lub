// The GPU calculates lists whose items are lists, and every function for the GPU reads them as the CPU reads the same list: an item at a place that only the
// GPU knows, how many there are, and all of them in a loop. So does a function that makes the next list out of such an item.
// The GPU writes the four bytes of its answer into a pixel, and the CPU compares them with its own answer.
using Lub;

enum Tide { Low, High }
record struct Boat(Vec2 At, bool IsLit, int? Number, Tide Tide);

class TestGpuFilledLists : IGame
{
    const int Side = 32;
    const int Questions = Side * Side;
    const int Each = 128;
    const int Rows = 16;
    const int Room = 8;

    static readonly List<string> names = ["pixels", "corners", "items"];
    static readonly List<string> kinds = ["an item", "outside", "how many", "all of them", "a record", "how many records", "made from two lists", "all records"];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    int frame = 0;
    int seen = 0;

    // The numbers below 100 that the row divides, as many as there is room for. The first item says how many.
    static List<int> Divided(int row)
    {
        var all = Lists.Repeat(0, Room);
        var count = 0;
        for (var i = 1; i < 100 && count < Room - 1; i++)
        {
            if (i % (row * 3 + 1) != 0) continue;
            count++;
            all[count] = i;
        }
        all[0] = count;
        return all;
    }

    static List<Boat> Boats(int row)
    {
        var all = Lists.Repeat(new Boat(new Vec2(row, 1), false, null, Tide.Low), 5);
        all[row % 5] = new Boat(new Vec2(1, row), true, row * 2, Tide.High);
        return all;
    }

    static List<int> Turned(List<int> from, List<int> more)
    {
        var all = Lists.Repeat(0, Room);
        for (var i = 0; i < from.Count; i++) all[from.Count - 1 - i] = from[i] + more[i % more.Count];
        return all;
    }

    static int Sum(List<int> all)
    {
        var sum = 0;
        foreach (var one in all) sum = sum * 3 + one;
        return sum;
    }

    static int OfBoat(Boat boat) => (int)(boat.At.X * 100 + boat.At.Y) * 100 + (boat.Number ?? 77) + (boat.IsLit ? 100000 : 0) + (boat.Tide == Tide.High ? 1000000 : 0);

    static int SumOf(List<Boat> all)
    {
        var sum = 0;
        foreach (var boat in all) sum = sum * 5 + OfBoat(boat);
        return sum;
    }

    // The same question, to the lists of the GPU or to those of the CPU.
    static int Answer(int question, Func<int, List<int>> divided, Func<int, List<Boat>> boats, Func<int, List<int>> turned)
    {
        var (row, place) = (question % Each % Rows, question % Each / Rows);
        return (question / Each) switch
        {
            0 => divided(row)[place],
            1 => divided(row)[Math.Min(place * 3, Room - 1)],
            2 => divided(row).Count,
            3 => Sum(divided(row)),
            4 => OfBoat(boats(row)[place % 5]),
            5 => boats(row).Count,
            6 => turned(row)[place],
            _ => SumOf(boats(row)) + place,
        };
    }

    static int Expected(int question) => Answer(question, row => Divided(row), row => Boats(row), row => Turned(Divided(row), [5, 6, 7]));

    static Color Bytes(int answer) => new Color((answer & 255) / 255f, (answer >>> 8 & 255) / 255f, (answer >>> 16 & 255) / 255f, (answer >>> 24) / 255f);

    // The question of the pixel that lies at this part of the target.
    static int QuestionAt(Vec2 part) => (int)(part.X * Side) + (int)(part.Y * Side) * Side;

    // A corner of the pixel of a question: the two triangles of its square.
    static Vec4 CornerOf(int corner, int question)
    {
        var which = corner < 3 ? corner : corner == 3 ? 2 : corner == 4 ? 1 : 3;
        var x = question % Side + (which & 1);
        var y = question / Side + (which >> 1);
        return new Vec4(x * 2f / Side - 1, 1 - y * 2f / Side, 0, 1);
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var targets = names.Select(name => BindingsTestUtil.Target(name, Side, Side));
        var flat = BindingsTestUtil.Flat();
        var divided = Gpu.Fill("divided", Rows, row => Divided(row));
        var boats = Gpu.Fill("boats", Rows, row => Boats(row));
        // The CPU knows all items of this one
        var same = Gpu.Fill<List<int>>("same", Rows, row => [5, 6, 7]);
        var turned = Gpu.Fill("turned", Rows, row => Turned(divided.At(row), same.At(row)));
        // A shader has room for two lists beside the one that it fills
        var answers = Gpu.Fill("answers", Questions, i => Answer(i, row => divided.At(row), row => boats.At(row), row => Turned(divided.At(row), [5, 6, 7])));

        Gfx.BeginPass(new PassOptions { Target = targets[0], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(Answer(QuestionAt(part), row => divided.At(row), row => boats.At(row), row => turned.At(row))), flat);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[1], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<int>(CornerOf(i, k), Answer(k, row => divided.At(row), row => boats.At(row), row => turned.At(row))), answer => Bytes(answer), flat, many: Questions);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[2], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(answers.At(QuestionAt(part))), flat);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("answers") is { } read && read.Id == seen)
        {
            var wrong = 0;
            var first = "";
            List<string> missed = [];
            for (var i = 0; i < Questions; i++)
            {
                var at = i / Side * read.Stride + i % Side * 4;
                var got = read.Pixels.At(at) | read.Pixels.At(at + 1) << 8 | read.Pixels.At(at + 2) << 16 | read.Pixels.At(at + 3) << 24;
                if (got == Expected(i)) continue;
                if (wrong == 0) first = $"The first is number {i}: the GPU says {got}, the CPU {Expected(i)}";
                wrong++;
                if (!missed.Contains(kinds[i / Each])) missed.Add(kinds[i / Each]);
            }
            Check.That(wrong == 0, $"{names[seen]}: {wrong} of {Questions} answers differ, of the kinds {missed.Join(", ")}. {first}");
            seen++;
            if (seen == names.Count)
            {
                Check.Pass();
                return;
            }
        }
        if (seen < names.Count) Gfx.RequestRead("answers", targets[seen], seen);
    }
}
