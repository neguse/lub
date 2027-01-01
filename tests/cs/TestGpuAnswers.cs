// The same function gives the same answer where the CPU runs it and where the GPU runs it: for a pixel, for a corner, and for an item of a list that the
// GPU calculates. Each question takes two ints and two floats from lists and does one thing with them, at the ends of an int and of a float among
// others. The GPU writes the four bytes of its answer into a pixel, and the CPU compares them with its own answer.
// What a GPU calculates with floats is only near to what the CPU calculates, so those answers are compared with room between them. A pixel also says
// how its place grows to the right and downwards, reads a texture, and is left out.
using Lub;

class TestGpuAnswers : IGame
{
    const int Side = 64;
    const int Questions = Side * Side;
    const int Finite = 13;
    const float Grown = 11; // what a pixel says about how its place grows: 1 to the right and 10 downwards
    const int Cleared = 255 << 24; // a pixel that nothing was drawn into

    static readonly List<string> names = ["pixels", "corners", "items", "some items", "floats", "texture", "dropped"];
    static readonly List<int> ints = [0, 1, -1, 2, 3, -3, 7, 31, 32, 33, 255, 65537, 123456789, -987654321, int.MaxValue, int.MinValue];
    // The last three are no number and the two without an end
    static readonly List<float> floats = [0f, 0.5f, 1.5f, 2.5f, -0.5f, -1.5f, 3.25f, -7.75f, 1000000f, 2147483648f, -2147483648f, 1e10f, -1e10f,
        0f / 0f, 1f / 0f, -1f / 0f];
    // None is 0, and a tenth more than one of them is never near a whole multiple of another
    static readonly List<float> tame = [0.5f, 1.5f, 2.5f, -0.5f, -1.5f, 3.25f, -7.75f, 0.25f, 0.75f, -2.25f, 1.25f, -0.125f, 5.5f, -3.5f, 0.875f, -1.75f];
    // The four pixels of the texture, the upper row first: red, green, blue, yellow
    static readonly List<int> texels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 0, 255];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    int frame = 0;
    int seen = 0;

    // C# stops where there is no quotient, so the question is only asked where there is one.
    static bool HasQuotient(int a, int b) => b != 0 && !(a == int.MinValue && b == -1);

    // A loop with a step, and a `continue` that has to take the step.
    static int Sum(int count)
    {
        var sum = 0;
        for (var k = 0; k < count; k++)
        {
            if (k % 3 == 1) continue;
            sum += k * k * 1000003;
        }
        return sum;
    }

    // Which of the floats x is: what is no number, one of the two without an end, or any other. What is no number has no one way to be written in
    // bits, so its bits are not asked.
    static int Sort(float x) => float.IsNaN(x) ? 1 : float.IsFinite(x) ? 0 : x > 0 ? 2 : 3;

    // Leaves two loops at once.
    static int Find(int wanted)
    {
        for (var i = 1; i < 16; i++)
            for (var k = 1; k < 16; k++)
                if (i * k == wanted) return i * 16 + k;
        return -1;
    }

    static int Answer(int question, List<int> ints, List<float> floats)
    {
        var a = ints[question / 16 % 16];
        var b = ints[question % 16];
        var f = floats[question / 16 % 16];
        var g = floats[question % 16];
        // A float that is a number with an end
        var p = floats[question / 16 % Finite];
        var q = floats[question % Finite];
        return (question / 256) switch
        {
            0 => a + b,
            1 => a - b,
            2 => a * b,
            3 => HasQuotient(a, b) ? a / b : 0,
            4 => HasQuotient(a, b) ? a % b : 0,
            5 => a << b,
            6 => a >> b,
            7 => a >>> b,
            8 => (a & b) + (a | b) * 3 + (a ^ b) * 5,
            9 => Math.Min(a, b) - Math.Max(a, b) * 7,
            10 => (a < b ? 1 : 0) + (a == b ? 2 : 0) + (a >= b ? 4 : 0) - a,
            11 => (int)f + (int)g * 3,
            12 => (int)Math.Floor(p) + (int)Math.Ceiling(q) * 3,
            13 => (int)Math.Round(f) * 16 + (f < g ? 1 : 0) + (f == g ? 2 : 0) + (f >= g ? 4 : 0) + (f != g ? 8 : 0),
            14 => Sum(a & 15) ^ Sort(f) ^ (float.IsNaN(g) ? 0 : Bits.OfFloat(g)),
            _ => Find(question % 256),
        };
    }

    // The last kind is how the place of a pixel grows, which only a pixel knows.
    static float FloatAnswer(int question, List<float> tame)
    {
        var p = tame[question / 16 % 16];
        var q = tame[question % 16];
        return (question / 256) switch
        {
            0 => p + q,
            1 => p - q,
            2 => p * q,
            3 => p / q,
            4 => (p + 0.1f) % q,
            5 => Math.Sin(p),
            6 => Math.Cos(p),
            7 => Math.Tan(p / 8),
            8 => Math.Atan2(q, p) * 2 - Math.Atan2(p, 1),
            9 => Math.Floor(p * 3.3f) + Math.Ceiling(q * 3.3f) * 8 + Math.Round(p * q) * 64,
            10 => Math.Atan2(p, q),
            11 => Math.Pow(Math.Abs(p) + 0.5f, q / 2),
            12 => Math.Exp(p / 2),
            13 => Math.Log(Math.Abs(p) + 0.5f) + Math.Sqrt(Math.Abs(q)) * 4,
            14 => Math.Min(p, q) - Math.Max(p, q) * 3 + Math.Abs(p) * 16,
            _ => Grown,
        };
    }

    static Color FloatPixel(Vec2 part, List<float> tame)
    {
        var grown = (Gpu.Ddx(part.X) + Gpu.Ddy(part.Y) * 10) * Side;
        return Bytes(Bits.OfFloat(QuestionAt(part) / 256 == 15 ? grown : FloatAnswer(QuestionAt(part), tame)));
    }

    static bool IsNear(float one, float other) => Math.Abs(one - other) <= 0.002f * Math.Max(1, Math.Abs(other));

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
        var answers = Gpu.Fill("answers", Questions, i => Answer(i, ints, floats));
        var some = Gpu.Collect<int>("some answers", Questions, Questions, i => Answer(i, ints, floats) % 3 == 0 ? Answer(i, ints, floats) : null);

        Gfx.BeginPass(new PassOptions { Target = targets[0], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(Answer(QuestionAt(part), ints, floats)), flat);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[1], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<int>(CornerOf(i, k), Answer(k, ints, floats)), answer => Bytes(answer), flat, many: Questions);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[2], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(answers.At(QuestionAt(part))), flat);
        Gfx.EndPass();
        // Behind the items that were found stands -1, which is never among them
        Gfx.BeginPass(new PassOptions { Target = targets[3], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Bytes(QuestionAt(part) < some.Count() ? some.At(QuestionAt(part)) : -1), flat);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[4], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => FloatPixel(part, tame), flat);
        Gfx.EndPass();
        var quarters = Gfx.UseTexture("quarters", 2, 2, GfxPixelFormat.Rgba8, texels.Select(part => (byte)part), 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        Gfx.BeginPass(new PassOptions { Target = targets[5], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => Gpu.Sample(quarters, part), flat);
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = targets[6], ClearColor = new Color(0, 0, 0) });
        Gpu.Draw(6, (i, k) => new Corner<Vec2>(places[i], parts[i]), part => QuestionAt(part) % 2 == 0 ? null : Bytes(QuestionAt(part)), flat);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("answers") is { } read && read.Id == seen)
        {
            List<int> got = [];
            for (var i = 0; i < Questions; i++)
            {
                var at = i / Side * read.Stride + i % Side * 4;
                got.Add(read.Pixels.At(at) | read.Pixels.At(at + 1) << 8 | read.Pixels.At(at + 2) << 16 | read.Pixels.At(at + 3) << 24);
            }
            List<int> want = [];
            for (var i = 0; i < Questions; i++)
            {
                var texel = (i / Side / (Side / 2) * 2 + i % Side / (Side / 2)) * 4;
                want.Add(seen switch
                {
                    4 => Bits.OfFloat(FloatAnswer(i, tame)),
                    5 => texels[texel] | texels[texel + 1] << 8 | texels[texel + 2] << 16 | texels[texel + 3] << 24,
                    6 => i % 2 == 0 ? Cleared : i,
                    _ => Answer(i, ints, floats),
                });
            }
            if (seen == 3)
            {
                // They come in no order
                want = want.Where(answer => answer % 3 == 0).OrderBy(answer => answer);
                var found = got.Take(want.Count).OrderBy(answer => answer);
                got = [.. found, .. got.Skip(want.Count)];
                while (want.Count < Questions) want.Add(-1);
            }
            var wrong = 0;
            var first = -1;
            List<string> kinds = [];
            for (var i = 0; i < Questions; i++)
            {
                if (seen == 4 ? IsNear(Bits.ToFloat(got[i]), Bits.ToFloat(want[i])) : got[i] == want[i]) continue;
                wrong++;
                if (first < 0) first = i;
                if (!kinds.Contains($"{i / 256}")) kinds.Add($"{i / 256}");
            }
            var said = Math.Max(first, 0);
            var both = seen == 4 ? $"the GPU says {Bits.ToFloat(got[said])}, the CPU {Bits.ToFloat(want[said])}" : $"the GPU says {got[said]}, the CPU {want[said]}";
            Check.That(wrong == 0, $"{names[seen]}: {wrong} of {Questions} answers differ, of the kinds {kinds.Join(", ")}. The first is number {first}: {both}");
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
