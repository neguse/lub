using System.Text.RegularExpressions;
using Common;
using Il;
using Layers;
using Shapes;
using Split;

namespace TcsTests;

// What the functions that a game hands to the GPU become (src/tcs/Split), as the text that the shader is handed over in.
static partial class Stages
{
    // Each of its six stages reads something else.
    const string Game = """
        using Lub;
        class Game : IGame
        {
            int frame = 0;
            public void Init() { }
            public void Frame(float dt)
            {
                frame++;
                var texture = Gfx.UseTextureEmpty("picture", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
                var heights = Gpu.Fill("heights", frame, i => i / (1 + i));
                var some = Gpu.Collect<int>("some", frame, 8, i => heights.At(i) > 2 ? i : null);
                Gpu.Draw(3, i => new Corner<float>(new Vec4(i, 0, 0, 1), i), x => new Color(x, frame, 1), new DrawOptions { });
                Gpu.Draw(3, i => new Corner<float>(new Vec4(i, some.At(i), 0, 1), i), x => Gpu.Sample(texture, new Vec2(x, x)), new DrawOptions { });
            }
        }
        """;

    // What a function of C# is in WGSL. It is the item of a list: `a` is its number, and `b` and `x` are an int and a float that the CPU sends.
    static readonly (string Code, string Wgsl)[] spelled =
    [
        // Where C# stops, the function gives 0
        ("a / b", "quotient(a, b)"),
        ("a % b", "rest(a, b)"),
        ("a / -1", "quotient(a, (-1i))"),
        ("a / 0", "quotient(a, 0i)"),
        ("a / 7 % 5", "((a / 7i) % 5i)"),
        // The last five bits of the places
        ("a << b", "(a << u32(b & 31i))"),
        ("a >> 35", "(a >> 3u)"),
        ("a >>> b", "i32(u32(a) >> u32(b & 31i))"),
        // An int that the CPU sends never is a float, and a float comes from its bits
        ("a + b", "(a + b)"),
        ("a + x", "(f32(a) + bitcast<f32>(b))"),
        ("(int)(a + x)", "whole((f32(a) + bitcast<f32>(b)))"),
        ("a == 3 ? b : int.MinValue", "select(i32(-2147483648), b, "),
        ("Math.Atan2(a, x)", "atan2(f32(a), bitcast<f32>(b))"),
        ("(float)Math.Min(a, -b)", "f32(min(a, b))"),
        // The floats of the library are not sent. One that is no small whole number has all its bits
        ("MathUtil.Radians(a)", " * 0x1.1df46ap-6f)"),
    ];

    const string Loops = """
        static int Search(int to)
        {
            for (var i = 0; i < to; i++)
            {
                if (i == 7) continue;
                for (var k = 0; k < i; k += 2)
                    if (k * i == 48) return k;
            }
            return 1;
        }
        """;

    // Without the lines that only stand in it because C# says `for (...; k < i; ...)`.
    const string LoopsInWgsl = """
          loop {
            v3 = 0i;
            loop {
              if ((v3 < a)) {
              }
              else {
                break;
              }
              if ((v3 == 7i)) {
                v3 = (v3 + 1i);
                continue;
              }
              v4 = 0i;
              loop {
                if ((v4 < v3)) {
                }
                else {
                  break;
                }
                if (((v4 * v3) == 48i)) {
                  v5 = v4;
                  flag0 = true;
                  break;
                }
                v4 = (v4 + 2i);
              }
              if (flag0) {
                flag0 = false;
                flag1 = true;
                break;
              }
              v3 = (v3 + 1i);
            }
            if (flag1) {
              flag1 = false;
              break;
            }
            v5 = 1i;
            break;
          }
        """;

    // What WGSL refuses as a constant, each with what stands for it: an operation on literals alone, and what is no number.
    static readonly (Expression Of, string Wgsl)[] literals =
    [
        (new Arithmetic(ArithmeticOperator.Divide, NumberKind.Float, new FloatLiteral(1), new FloatLiteral(0)), "(k0 / 0.0f)"),
        (new Il.Convert(NumberKind.Int, NumberKind.Float, new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, new IntLiteral(int.MaxValue), new IntLiteral(1))), "f32((k1 + 1i))"),
        (new FloatLiteral(float.NegativeInfinity), "bitcast<f32>(k2)"),
        (new FloatLiteral(-0.1f), "(-0x1.99999ap-4f)"),
    ];

    const string Kept = """
          var k0 : f32 = 1.0f;
          var k1 : i32 = 2147483647i;
          var k2 : i32 = (-8388608i);
        """;

    [GeneratedRegex("\"(//tcs [^\"]*)\"")]
    private static partial Regex Text();

    // The texts of the stages of the program, in their order.
    static string[] Of(Tcs tcs, Form[] forms, string game)
    {
        var files = tcs.With(new SourceText("Game.cs", game, false));
        var bound = new Bind.Binder { }.Bind(files);
        if (bound is Il.Program whole) bound = new Splitter { Forms = [.. forms] }.Split(whole, files);
        if (bound is Refused refused) throw new Exception($"tcs refuses the game: {refused.Errors[0].Text}");
        if (bound is not Il.Program program) throw new Exception("neither a program nor refused");
        return [.. program.Functions.SelectMany(function => Text().Matches(string.Join("\n", IlText.Lines(program, function))).Select(match => match.Groups[1].Value))];
    }

    // The WGSL of an item of a list, with the names of `spelled`.
    static string ItemInWgsl(Tcs tcs, string code, string beside = "")
    {
        var game = $$"""
            using Lub;
            class Game : IGame
            {
                int frame = 0;
                {{beside}}
                public void Init() { }
                public void Frame(float dt)
                {
                    var (b, x) = (frame, dt);
                    _ = Gpu.Fill("items", 8, a => {{code}});
                }
            }
            """;
        var text = Of(tcs, [Form.Wgsl], game)[0];
        return Regex.Replace(Regex.Replace(text, @"\bv1\b", "a"), @"\bv\d+\.[xyzw]", "b");
    }

    // The first line, and a section for each of the forms in this order.
    static string? Unlike(string text, params Form[] forms)
    {
        var sections = forms.Select(form => form == Form.Spirv ? @"//spirv\n07230203([0-9a-f]{8})+\n" : @"//wgsl\n(?!//)([^\n]+\n(?!//(?!wgsl|spirv)))+");
        return Regex.IsMatch(text, $@"\A//tcs [01] \d \d\n{string.Join("", sections)}\z") ? null : text;
    }

    // Whether the WGSL declares what the first line says, and nothing else, on lines as lub changes them (wgsl_place_resources in src/shader.cpp).
    static string? Undeclared(string text)
    {
        var said = Regex.Match(text, @"^//tcs (\d) (\d) (\d)").Groups;
        var whose = text.Contains("@vertex") ? "corner" : text.Contains("@fragment") ? "pixel" : "item";
        List<string> wanted = [];
        for (var i = 0; i < int.Parse(said[2].Value); i++) wanted.AddRange([$"var {whose}_texture_{i}_texture : texture_2d<f32>;", $"var {whose}_texture_{i}_sampler : sampler;"]);
        if (said[1].Value == "1") wanted.Add($"var<storage, read> {whose}_words : array<vec4<i32>>;");
        for (var i = 0; i < int.Parse(said[3].Value); i++) wanted.Add($"var<storage, read> {whose}_list_{i} : array<i32>;");
        if (whose == "item") wanted.Add($"var<storage, read_write> items : array<{(text.Contains("atomicAdd") ? "atomic<i32>" : "i32")}>;");
        return Differs(text.Split('\n').Where(line => line.Contains("@binding")), wanted.Select((line, i) => $"@binding({i}) @group(0) {line}"));
    }

    static string? First(IEnumerable<string?> wrongs) => wrongs.FirstOrDefault(wrong => wrong != null);

    // The tests, each with what is wrong, or null. `tcs` has the engine in its library.
    public static readonly (string Title, Func<Tcs, string?> Wrong)[] All =
    [
        ("the first line says what a stage reads", tcs => Differs(
            Of(tcs, [Form.Spirv], Game).Select(text => text.Split('\n')[0]).Order(),
            ["//tcs 0 0 0", "//tcs 0 1 0", "//tcs 1 0 0", "//tcs 1 0 0", "//tcs 1 0 1", "//tcs 1 0 1"])),
        ("a section for each form, in their order", tcs => First(
        [
            .. Of(tcs, [Form.Spirv], Game).Select(text => Unlike(text, Form.Spirv)),
            .. Of(tcs, [Form.Wgsl], Game).Select(text => Unlike(text, Form.Wgsl)),
            .. Of(tcs, [Form.Wgsl, Form.Spirv], Game).Select(text => Unlike(text, Form.Wgsl, Form.Spirv)),
        ])),
        ("WGSL declares what the stage reads", tcs => First(Of(tcs, [Form.Wgsl], Game).Select(Undeclared))),
        ("C# in WGSL", tcs => First(spelled.Select(one => ItemInWgsl(tcs, one.Code) is var text && text.Contains(one.Wgsl) ? null : $"{one.Code} is not {one.Wgsl} in\n{text}"))),
        ("a loop in WGSL", tcs => ItemInWgsl(tcs, "Search(a)", Loops) is var text && text.Contains(LoopsInWgsl) ? null : text),
        ("no constant operation in WGSL", _ => StageText.Write(new Stage { Kind = StageKind.Corners, Locals = [new(Types.None, true)], Result = [.. literals.Select(one => one.Of)] }, null!, [Form.Wgsl]) is var text
            && text.Contains($"given.at = vec4<f32>({string.Join(", ", literals.Select(one => one.Wgsl))});") && text.Contains(Kept) ? null : text),
        ("the forms of the command line", _ => Asked([], ["a.cs"], [Form.Spirv]) ?? Asked(["--gpu", "wgsl", "--gpu", "spirv", "--gpu", "wgsl"], ["--lib", "a.cs"], [Form.Wgsl, Form.Spirv])),
        ("a form that there is none of", _ => Cli.Gpu.ReadOrNull(["--gpu", "glsl", "a.cs"]) == null && Cli.Gpu.ReadOrNull(["--gpu"]) == null ? null : "it is taken"),
    ];

    static string? Asked(string[] options, string[] files, Form[] forms) =>
        Cli.Gpu.ReadOrNull([.. options, .. files]) is not { } read ? "it is refused" : Differs(read.Files, files) ?? Differs(read.Splitter.Forms.Select(form => $"{form}"), forms.Select(form => $"{form}"));

    static string? Differs(IEnumerable<string> ones, IEnumerable<string> others) => ones.SequenceEqual(others) ? null : $"{string.Join(" | ", ones)}\n  and not {string.Join(" | ", others)}";
}
