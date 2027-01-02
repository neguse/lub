// A function makes a list for itself, sets its items at places that only the GPU knows, and reads them again. It gives the same answer where the CPU runs
// it and where the GPU runs it: for a pixel, for a corner, and for an item of a list that the GPU calculates.
// The questions are what such a list is used for (a stack, a table to sort or to cross out in), and what a list of C# does that an array of a shader does
// not do by itself: it is new in each turn of a loop, two names mean the same one, and its items can be records.
// The GPU writes the four bytes of its answer into a pixel, and the CPU compares them with its own answer.
using Lub;

enum Mood { Calm, Wild }
record struct Bird(Vec2 At, bool IsLoud, int? Ring, Mood Mood);

class TestGpuLocalLists : IGame
{
    const int Side = 32;
    const int Questions = Side * Side;
    const int Each = 64;

    static readonly List<string> names = ["pixels", "corners", "items"];
    static readonly List<string> kinds =
        ["stack", "twice in one sum", "sorted", "crossed out", "new in each turn", "two names", "records", "given to a function", "got from a function", "the old item", "left early", "floats", "one of two items", "two in step", "first items", "only read"];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    int frame = 0;
    int seen = 0;

    // Goes through a tree of 63 nodes, the left side first, until it finds one. The children of n are 2n and 2n + 1.
    static int Walk(int wanted)
    {
        var (waiting, count, passed) = (Lists.Repeat(0, 8), 1, 0);
        waiting[0] = 1;
        for (var step = 0; step < 100 && count > 0; step++)
        {
            count--;
            var at = waiting[count];
            passed = passed * 31 + at;
            if (at == wanted) break;
            if (at >= 32) continue;
            waiting[count] = at * 2 + 1;
            waiting[count + 1] = at * 2;
            count += 2;
        }
        return passed;
    }

    // The items are known only here, and so is the place where each of them goes.
    static int Sorted(int n)
    {
        List<int> all = [n * 7 % 13, n * 5 % 11, n, 40 - n, n * n % 17, 3];
        for (var i = 1; i < all.Count; i++)
        {
            var one = all[i];
            var to = i;
            while (to > 0 && all[to - 1] > one)
            {
                all[to] = all[to - 1];
                to--;
            }
            all[to] = one;
        }
        var digits = 0;
        foreach (var one in all) digits = digits * 41 + one;
        return digits;
    }

    static int NextPrime(int n)
    {
        var isLeft = Lists.Repeat(true, 80);
        for (var i = 2; i < 9; i++)
            for (var k = i * i; k < 80; k += i) isLeft[k] = false;
        for (var i = Math.Max(n, 2); i < 80; i++)
            if (isLeft[i]) return i;
        return -1;
    }

    // What one turn sets is gone in the next one.
    static int Turns(int n)
    {
        var sum = 0;
        for (var i = 0; i < 4; i++)
        {
            var marks = Lists.Repeat(i, 3);
            sum = sum * 10 + marks[n % 3];
            marks[n % 3] = 100;
            sum += marks[(n + 1) % 3] + marks[n % 3];
        }
        return sum;
    }

    static int TwoNames(int n)
    {
        var one = Lists.Repeat(1, 4);
        var other = one;
        one[n % 4] = n;
        var before = other[n % 4];
        other[n % 4] = 7;
        return before * 100 + one[n % 4] * 10 + other[(n + 1) % 4];
    }

    static int Birds(int n)
    {
        var birds = Lists.Repeat(new Bird(new Vec2(1, 2), false, null, Mood.Calm), 5);
        for (var i = 0; i < 5; i += 2) birds[(i + n) % 5] = new Bird(new Vec2(i, n), i == 2, i == 4 ? null : n * i, Mood.Wild);
        birds[n % 5] = birds[n % 5] with { At = birds[(n + 2) % 5].At };
        var sum = 0;
        foreach (var bird in birds) sum = sum * 7 + (int)bird.At.X + (int)bird.At.Y * 2 + (bird.IsLoud ? 1 : 0) + (bird.Ring ?? 50) + (bird.Mood == Mood.Wild ? 3 : 0);
        return sum;
    }

    static int SumOf(List<int> all, int from)
    {
        var sum = all.Count;
        for (var i = from; i < all.Count; i++) sum = sum * 3 + all[i];
        return sum;
    }

    static int Given(int n)
    {
        var all = Lists.Repeat(n, 6);
        all[n % 6] = -5;
        return SumOf(all, n % 3) * 2 + SumOf(all, 4);
    }

    static List<int> Squares(int n)
    {
        var all = Lists.Repeat(0, 7);
        for (var i = 0; i < 7; i++) all[i] = (n + i) * (n + i);
        return all;
    }

    static int Got(int n)
    {
        var all = Squares(n);
        return all[n % 7] + all[(n + 3) % 7] * 2 + Squares(n + 1)[n % 7] * 3 + all.Count * 100000;
    }

    // What was read stays as it was, also when its place is set afterwards.
    static int Old(int n)
    {
        var all = Lists.Repeat(n, 3);
        var old = all[n % 3];
        all[n % 3] = old * 2 + 1;
        var (a, b) = (all[0], all[2]);
        all[0] = b;
        all[2] = a + 1;
        return old + all[0] * 100 + all[1] * 10000 + all[2] * 1000000;
    }

    static int Early(int n)
    {
        var all = Lists.Repeat(2, 4);
        for (var i = 0; i < 12; i++)
        {
            var at = (i + n) % 4;
            all[at] = all[at] * 3 - i;
            if (all[at] > n) return i * 1000 + all[at] + all[(at + 1) % 4];
        }
        return all[n % 4];
    }

    static int Halves(int n)
    {
        var all = Lists.Repeat(0.5f, 6);
        for (var i = 1; i < 6; i++) all[i] = all[i - 1] * 1.5f + n;
        return Bits.OfFloat(all[n % 6]);
    }

    static int OneOfTwo(int n)
    {
        var all = Lists.Repeat(5, 4);
        all[n % 4] = n;
        return (n > 30 ? all[n % 4] : all[(n + 1) % 4]) + (n % 2 == 0 && all[n / 2 % 4] == 5 ? 1000 : 0);
    }

    // The one says where the other is read.
    static int InStep(int n)
    {
        var next = Lists.Repeat(0, 8);
        var seen = Lists.Repeat(false, 8);
        for (var i = 0; i < 8; i++) next[i] = (i * 3 + n) % 8;
        var (at, count) = (n % 8, 0);
        for (var i = 0; i < 8 && !seen[at]; i++)
        {
            seen[at] = true;
            at = next[at];
            count++;
        }
        return count * 10 + at;
    }

    static int First(int n)
    {
        List<int> all = [3, 1, 4, 1, 5];
        all[n % 5] += n;
        List<int> others = [n, n + 1];
        // Changed through the second name alone
        List<int> made = [8, 9];
        var same = made;
        same[n % 2] = 6;
        return made[0] * 7 + made[1] * 70 + all[0] + all[1] * 100 + all[(n + 2) % 5] * 10000 + others[n % 2] * 1000000;
    }

    // Nobody sets an item of it, so the CPU makes it and sends it.
    static int Read(int n)
    {
        var all = Lists.Repeat(6, 9);
        List<int> others = [2, 7, 1, 8];
        return all[n % 9] + others[n % 4] * 10 + all.Count * 1000;
    }

    static int Answer(int question)
    {
        var n = question % Each;
        return (question / Each) switch
        {
            0 => Walk(n),
            1 => Walk(n) - Walk(n / 2) * 3,
            2 => Sorted(n),
            3 => NextPrime(n),
            4 => Turns(n),
            5 => TwoNames(n),
            6 => Birds(n),
            7 => Given(n),
            8 => Got(n),
            9 => Old(n),
            10 => Early(n),
            11 => Halves(n),
            12 => OneOfTwo(n),
            13 => InStep(n),
            14 => First(n),
            _ => Read(n),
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
            var wrong = 0;
            var first = "";
            List<string> missed = [];
            for (var i = 0; i < Questions; i++)
            {
                var at = i / Side * read.Stride + i % Side * 4;
                var got = read.Pixels.At(at) | read.Pixels.At(at + 1) << 8 | read.Pixels.At(at + 2) << 16 | read.Pixels.At(at + 3) << 24;
                if (got == Answer(i)) continue;
                if (wrong == 0) first = $"The first is number {i}: the GPU says {got}, the CPU {Answer(i)}";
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
