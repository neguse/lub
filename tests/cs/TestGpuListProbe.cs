// Throwaway. Ways to fill a list that a function made for itself, to find which of them a backend gets wrong.
// It goes through all three kinds of function and says every kind that differs.
using Lub;

class TestGpuListProbe : IGame
{
    const int Side = 32;
    const int Questions = Side * Side;
    const int Each = 64;

    static readonly List<string> names = ["pixels", "corners", "items"];
    static readonly List<string> kinds =
        ["base", "bound from n", "other place", "starts as 5", "set once before", "one less", "longer list", "while", "same value", "floats", "read in a loop", "read at known places", "backwards", "from a literal", "two loops", "by hand"];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    int frame = 0;
    int seen = 0;
    static readonly List<string> reports = [];

    static int Base(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int BoundFromN(int n)
    {
        var all = Lists.Repeat(0, 7);
        var most = Math.Min(7, n + 100);
        for (var i = 0; i < most; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int OtherPlace(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[(i + n) % 7] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int StartsAs5(int n)
    {
        var all = Lists.Repeat(5, 7);
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int SetOnceBefore(int n)
    {
        var all = Lists.Repeat(0, 7);
        all[n % 7] = 1;
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int OneLess(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 6; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int LongerList(int n)
    {
        var all = Lists.Repeat(0, 9);
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int While(int n)
    {
        var all = Lists.Repeat(0, 7);
        var i = 0;
        while (i < 7)
        {
            all[i] = (n + i) * (n + i);
            i++;
        }
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int SameValue(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[i] = 9;
        return all[n % 7] + all[(n + 3) % 7] * 2 + n;
    }

    static int Floats(int n)
    {
        var all = Lists.Repeat(0f, 7);
        for (var i = 0; i < 7; i++) all[i] = n + i * 0.5f;
        return (int)(all[n % 7] * 2) + (int)(all[(n + 3) % 7] * 2) * 100;
    }

    static int ReadInALoop(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[i] = n + i;
        var sum = 0;
        for (var i = 0; i < 7; i++) sum = sum * 3 + all[i];
        return sum;
    }

    static int ReadAtKnownPlaces(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[3] * 100 + all[6] + n;
    }

    static int Backwards(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 6; i >= 0; i--) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int FromALiteral(int n)
    {
        List<int> all = [1, 2, 3, 4, 5, 6, 7];
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int TwoLoops(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i += 2) all[i] = (n + i) * (n + i);
        for (var i = 1; i < 7; i += 2) all[i] = (n + i) * (n + i);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int ByHand(int n)
    {
        var all = Lists.Repeat(0, 7);
        all[0] = n * n;
        all[1] = (n + 1) * (n + 1);
        all[2] = (n + 2) * (n + 2);
        all[3] = (n + 3) * (n + 3);
        all[4] = (n + 4) * (n + 4);
        all[5] = (n + 5) * (n + 5);
        all[6] = (n + 6) * (n + 6);
        return all[n % 7] + all[(n + 3) % 7] * 2;
    }

    static int Answer(int question)
    {
        var n = question % Each;
        return (question / Each) switch
        {
            0 => Base(n),
            1 => BoundFromN(n),
            2 => OtherPlace(n),
            3 => StartsAs5(n),
            4 => SetOnceBefore(n),
            5 => OneLess(n),
            6 => LongerList(n),
            7 => While(n),
            8 => SameValue(n),
            9 => Floats(n),
            10 => ReadInALoop(n),
            11 => ReadAtKnownPlaces(n),
            12 => Backwards(n),
            13 => FromALiteral(n),
            14 => TwoLoops(n),
            _ => ByHand(n),
        };
    }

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
        var answers = Gpu.Fill("answers", Questions, i => Answer(i));

        Gfx.BeginPass(new PassOptions { Target = targets[0], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(Answer(QuestionAt(part))), flat);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[1], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<int>(CornerOf(i, k), Answer(k)), answer => Bytes(answer), flat, many: Questions);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[2], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(answers.At(QuestionAt(part))), flat);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("answers") is { } read && read.Id == seen)
        {
            var wrongOf = Lists.Repeat(0, kinds.Count);
            var first = "";
            for (var i = 0; i < Questions; i++)
            {
                var at = i / Side * read.Stride + i % Side * 4;
                var got = read.Pixels.At(at) | read.Pixels.At(at + 1) << 8 | read.Pixels.At(at + 2) << 16 | read.Pixels.At(at + 3) << 24;
                if (got == Answer(i)) continue;
                if (first == "") first = $"The first is number {i}: the GPU says {got}, the CPU {Answer(i)}";
                wrongOf[i / Each] = wrongOf[i / Each] + 1;
            }
            List<string> missed = [];
            for (var kind = 0; kind < kinds.Count; kind++)
                if (wrongOf[kind] > 0) missed.Add($"{kinds[kind]} {wrongOf[kind]}");
            Console.WriteLine($"PROBE {names[seen]}: {(missed.Count == 0 ? "all the same" : missed.Join(", "))}. {first}");
            if (missed.Count > 0) reports.Add($"{names[seen]}: {missed.Join(", ")}. {first}");
            seen++;
            if (seen == names.Count)
            {
                Check.That(reports.Count == 0, reports.Join(" | "));
                Check.Pass();
                return;
            }
        }
        if (seen < names.Count) Gfx.RequestRead("answers", targets[seen], seen);
    }
}
