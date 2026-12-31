// The GPU reads the same numbers out of the lists of the CPU as the CPU does: in a corner, in a pixel, and in an item of a list that it calculates.
// Each question takes one part of one item. The lists differ in how an item lies in memory: parts of one byte with room behind them, an enum, a value in a
// value, a value that may be missing, a matrix, and items that do not lie there as the GPU can read them, with a string, a long, a union or a reference.
// Two of the lists have no items, and others stand behind them.
// The GPU writes the four bytes of its answer into a pixel, and the CPU compares them with its own answer.
// A list that the GPU calculates keeps its version as long as the values that it reads are the same, also when they are made anew in each frame.
using Lub;

enum Tone { Warm, Cold, Odd }
union Way(int, Vec2);
record struct Small(byte Red, bool IsLit, byte Green);
record struct Thing(bool IsShown, Vec3? At, Small Look, Tone Tone, byte Level, float Size, int? Bonus, Small? Other);
record struct Named(string Name, float Size, byte Level, Tone Tone);
record struct Timed(int Count, long Time, float Size);
record struct Turning(Way Way, bool IsFast);

class Bat
{
    public required int Hp;
    public required Vec2 At;
    public required bool IsHurt;
    public Tone Tone = Tone.Odd;
}

class TestGpuLists : IGame
{
    const int Side = 32;
    const int Questions = Side * Side;
    const int Items = 48;
    const int Missing = 7777;

    static readonly List<string> names = ["pixels", "corners", "items"];
    // A square of two triangles over the whole target, and the part of the target at each corner
    static readonly List<Vec4> places = [new Vec4(-1, 1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(-1, -1, 0, 1), new Vec4(1, 1, 0, 1), new Vec4(1, -1, 0, 1)];
    static readonly List<Vec2> parts = [new Vec2(0, 0), new Vec2(1, 0), new Vec2(0, 1), new Vec2(0, 1), new Vec2(1, 0), new Vec2(1, 1)];

    static readonly List<Thing> noThings = [];
    static readonly List<Bat> noBats = [];
    static readonly List<Thing> things = [];
    static readonly List<Mat4> turns = [];
    static readonly List<int> ints = [];
    static readonly List<Tone> tones = [];
    static readonly List<bool> flags = [];
    static readonly List<byte> levels = [];
    static readonly List<Small> looks = [];
    static readonly List<Vec2?> spots = [];
    static readonly List<Bat> bats = [];
    static readonly List<Named> named = [];
    static readonly List<Timed> timed = [];
    static readonly List<Turning> turning = [];

    int frame = 0;
    int seen = 0;
    int version = 0;

    static int OfBool(bool isSo) => isSo ? 1 : 0;
    static int OfTone(Tone tone) => tone switch { Tone.Warm => 10, Tone.Cold => 20, Tone.Odd => 30 };
    static int OfLook(Small look) => look.Red + look.Green * 256 + OfBool(look.IsLit) * 65536;
    static int OfPlace(Vec2 at) => Bits.OfFloat(at.X) + Bits.OfFloat(at.Y) * 3;

    // Of the things all parts are read one by one, of the others several together.
    static int Answer(int question)
    {
        var n = question % Items;
        return (question / Items) switch
        {
            0 => n < noThings.Count ? OfLook(noThings[n].Look) : Missing,
            1 => OfBool(things[n].IsShown),
            2 => things[n].At is { } at ? Bits.OfFloat(at.Y) + Bits.OfFloat(at.Z) * 3 : Missing,
            3 => OfLook(things[n].Look),
            4 => OfTone(things[n].Tone) + things[n].Level * 256,
            5 => Bits.OfFloat(things[n].Size),
            6 => things[n].Bonus ?? Missing,
            7 => things[n].Other is { } other ? OfLook(other) : Missing,
            8 => n < noBats.Count ? noBats[n].Hp : Missing,
            9 => (int)(turns[n] * new Vec4(1, 2, 3, 1)).Y,
            10 => ints[n],
            11 => OfTone(tones[n]),
            12 => OfBool(flags[n]),
            13 => levels[n],
            14 => OfLook(looks[n]),
            15 => (spots[n] is { } spot ? OfPlace(spot) : Missing) + OfBool(spots[n] == spots[(n + 3) % Items]),
            16 => bats[n].Hp + OfPlace(bats[n].At) + OfBool(bats[n].IsHurt) + OfTone(bats[n].Tone),
            17 => Bits.OfFloat(named[n].Size) + named[n].Level + OfTone(named[n].Tone),
            18 => timed[n].Count + Bits.OfFloat(timed[n].Size),
            19 => (turning[n].Way switch { int turns => turns, Vec2 way => OfPlace(way) }) + OfBool(turning[n].IsFast),
            // The items of one list say which ones of another are read
            _ => ints[ints[n] & 31] + levels[levels[n] % Items],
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

    static Tone ToneOf(int i) => i % 3 == 0 ? Tone.Warm : i % 3 == 1 ? Tone.Cold : Tone.Odd;
    static Small LookOf(int i) => new Small((byte)(i * 5), i % 2 == 0, (byte)(255 - i * 3));

    public void Init()
    {
        for (var i = 0; i < Items; i++)
        {
            Vec3? at = i % 5 == 0 ? null : new Vec3(9, i % 4 * 0.25f, i - 7.5f);
            int? bonus = i % 7 == 0 ? null : i * 1000003;
            Small? other = i % 4 == 0 ? null : LookOf(i + 1);
            things.Add(new Thing(i % 4 != 1, at, LookOf(i), ToneOf(i), (byte)(200 + i), 0.1f + i * 0.05f, bonus, other));
            turns.Add(Mat4.ScaleTrans(i, new Vec3(i * 2, i * 3 - 50, i)));
            ints.Add(i * -123456789);
            tones.Add(ToneOf(i));
            flags.Add(i % 3 == 0);
            levels.Add((byte)(i * 5));
            looks.Add(LookOf(i));
            spots.Add(i % 3 == 1 ? null : new Vec2(i, -i));
            bats.Add(new Bat { Hp = i * i, At = new Vec2(i * 0.5f, 3), IsHurt = i % 5 == 2 });
            named.Add(new Named($"thing {i}", i / 3f, (byte)(i * 4), ToneOf(i + 1)));
            timed.Add(new Timed(i * 7, i * 10000000000L, i / 7f));
            turning.Add(new Turning(i % 2 == 0 ? i * 11 : new Vec2(i, i * 2), i % 3 == 2));
        }
    }

    // The same things. Behind a bonus that is missing stands another number in each frame, which nobody can read.
    List<Thing> Remade()
    {
        List<Thing> remade = [];
        foreach (var thing in things)
        {
            int? bonus = frame;
            if (thing.Bonus is { } known) bonus = known;
            else bonus = null;
            remade.Add(thing with { Bonus = bonus });
        }
        return remade;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var remade = Remade();
        var now = Gpu.Fill("bonuses", Items, i => remade[i].Bonus ?? Missing).Buffer.Version;
        Check.That(frame == 1 || now == version, $"the same things give the version {now} in frame {frame}, and {version} before");
        version = now;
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
            List<string> kinds = [];
            for (var i = 0; i < Questions; i++)
            {
                var at = i / Side * read.Stride + i % Side * 4;
                var got = read.Pixels.At(at) | read.Pixels.At(at + 1) << 8 | read.Pixels.At(at + 2) << 16 | read.Pixels.At(at + 3) << 24;
                if (got == Answer(i)) continue;
                if (wrong == 0) first = $"The first is number {i}: the GPU says {got}, the CPU {Answer(i)}";
                wrong++;
                if (!kinds.Contains($"{i / Items}")) kinds.Add($"{i / Items}");
            }
            Check.That(wrong == 0, $"{names[seen]}: {wrong} of {Questions} answers differ, of the kinds {kinds.Join(", ")}. {first}");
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
