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
                Gpu.Draw(3, (i, k) => new Corner<float>(new Vec4(i, 0, 0, 1), i), x => new Color(x, frame, 1), new DrawOptions { });
                Gpu.Draw(3, (i, k) => new Corner<float>(new Vec4(i, some.At(i), 0, 1), i), x => Gpu.Sample(texture, new Vec2(x, x)), new DrawOptions { });
            }
        }
        """;

    // A draw whose corners, pixels and list have one of everything that a stage gets and gives.
    const string Draw = """
        using Lub;
        record struct Passed(float X, int Which);
        class Game : IGame
        {
            int frame = 0;
            public void Init() { }
            public void Frame(float dt)
            {
                frame++;
                var texture = Gfx.UseTextureEmpty("picture", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
                var all = Gpu.Fill("all", 8, i => i + frame);
                var some = Gpu.Collect<int>("some", 8, 8, i => all.At(i) > 2 ? i : null);
                Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<Passed>(new Vec4(i, some.At(i), 0, 1), new Passed(i, i))),
                    Gpu.Pixels<Passed, Pixel>(passed => new Pixel(Gpu.Sample(texture, new Vec2(passed.X, all.At(passed.Which))), Gpu.Ddx(passed.X))), new DrawOptions { });
            }
        }
        """;

    // What stands in front of the statements of its stages, in their order: the lists, the corners, the pixels.
    static readonly string[] drawInMsl =
    [
        """
        #include <metal_stdlib>
        using namespace metal;
        [[kernel]] void cs_main(
          const device int* item_words [[buffer(0)]],
          device int* items [[buffer(1)]],
          uint3 item [[thread_position_in_grid]]) {

        """,
        """
        #include <metal_stdlib>
        using namespace metal;
        [[kernel]] void cs_main(
          const device int* item_words [[buffer(0)]],
          const device int* item_list_0 [[buffer(1)]],
          device int* items [[buffer(2)]],
          uint3 item [[thread_position_in_grid]]) {

        """,
        """
        #include <metal_stdlib>
        using namespace metal;
        struct Given {
          float4 at [[position]];
          float4 mixed0 [[user(mixed0)]];
          int4 whole0 [[user(whole0)]];
        };
        [[vertex]] Given vs_main(
          const device int* corner_list_0 [[buffer(0)]],
          const device int4* corner_slots [[buffer(1)]],
          uint corner [[vertex_id]],
          uint which [[instance_id]]) {

        """,
        """
        #include <metal_stdlib>
        using namespace metal;
        struct Passed {
          float4 mixed0 [[user(mixed0)]];
          int4 whole0 [[user(whole0), flat]];
        };
        struct Given {
          float4 color0 [[color(0)]];
          float depth [[depth(any)]];
        };
        [[fragment]] Given fs_main(
          texture2d<float> pixel_texture_0_texture [[texture(0)]],
          sampler pixel_texture_0_sampler [[sampler(0)]],
          const device int* pixel_list_0 [[buffer(0)]],
          const device int4* pixel_slots [[buffer(1)]],
          Passed passed [[stage_in]]) {

        """,
    ];

    // Corners and pixels see the same registers, so the pixels count from behind all that corners may have.
    static readonly string[] drawInHlsl =
    [
        """
        StructuredBuffer<int> item_words : register(t0);
        RWStructuredBuffer<int> items : register(u0);
        [numthreads(64, 1, 1)] void cs_main(
          uint3 item : SV_DispatchThreadID) {

        """,
        """
        StructuredBuffer<int> item_words : register(t0);
        StructuredBuffer<int> item_list_0 : register(t1);
        RWStructuredBuffer<int> items : register(u0);
        [numthreads(64, 1, 1)] void cs_main(
          uint3 item : SV_DispatchThreadID) {

        """,
        """
        StructuredBuffer<int> corner_list_0 : register(t0);
        cbuffer corner_slots_block : register(b1) { int4 corner_slots[1]; };
        struct Given {
          float4 mixed0 : mixed0;
          nointerpolation int4 whole0 : whole0;
          float4 at : SV_Position;
        };
        Given vs_main(
          uint corner : SV_VertexID,
          uint which : SV_InstanceID) {

        """,
        """
        Texture2D<float4> pixel_texture_0_texture : register(t12);
        SamplerState pixel_texture_0_sampler : register(s8);
        StructuredBuffer<int> pixel_list_0 : register(t13);
        cbuffer pixel_slots_block : register(b0) { int4 pixel_slots[1]; };
        struct Passed {
          float4 mixed0 : mixed0;
          nointerpolation int4 whole0 : whole0;
        };
        struct Given {
          float4 color0 : SV_Target0;
          float depth : SV_Depth;
        };
        Given fs_main(
          Passed passed) {

        """,
    ];

    // What a pixel answers, what the program declares for it, and what its stage gives the pass, in WGSL. The answer says all of it: a Color or a Vec4 is
    // the colour of the next target, a float is the depth.
    static readonly (string Type, string Declared, string Answer, string[] Given)[] answers =
    [
        ("Color", "", "new Color(x, 0, 0)", ["@location(0) color0 : vec4<f32>"]),
        ("Vec4", "", "new Vec4(x, 0, 0, 1)", ["@location(0) color0 : vec4<f32>"]),
        ("Pixel", "", "new Pixel(new Color(x, 0, 0), x)", ["@location(0) color0 : vec4<f32>", "@builtin(frag_depth) depth : f32"]),
        ("One", "record struct One(Vec4 Place);", "new One(new Vec4(x, 0, 0, 1))", ["@location(0) color0 : vec4<f32>"]),
        ("Four", "record struct Four(Color A, Vec4 B, Vec4 C, Color D);", "new Four(new Color(x, 0, 0), new Vec4(x, 0, 0, 1), new Vec4(0, x, 0, 1), new Color(0, x, 0))",
            ["@location(0) color0 : vec4<f32>", "@location(1) color1 : vec4<f32>", "@location(2) color2 : vec4<f32>", "@location(3) color3 : vec4<f32>"]),
        ("Deep", "record struct Deep(Color A, float Far, Vec4 B);", "new Deep(new Color(x, 0, 0), x, new Vec4(x, 0, 0, 1))",
            ["@location(0) color0 : vec4<f32>", "@location(1) color1 : vec4<f32>", "@builtin(frag_depth) depth : f32"]),
        ("Far", "record struct Far(float Depth);", "new Far(x)", ["@builtin(frag_depth) depth : f32"]),
        ("Nothing", "record struct Nothing();", "new Nothing()", []),
    ];

    // What a pixel can not answer, and what the error says of it.
    static readonly (string Type, string Declared, string Answer, string Error)[] refused =
    [
        ("Mixed", "record struct Mixed(Color Light, Vec3 Normal);", "new Mixed(new Color(x, 0, 0), new Vec3(x, 0, 0))",
            "Normal of Mixed has the type Lub.Vec3, which is neither a color (Color or Vec4) nor a depth (float)"),
        ("Counted", "record struct Counted(Color Light, int Count);", "new Counted(new Color(x, 0, 0), 1)",
            "Count of Counted has the type int, which is neither a color (Color or Vec4) nor a depth (float)"),
        ("Inner", "record struct Inner(Pixel First, Color Second);", "new Inner(new Pixel(new Color(x, 0, 0), x), new Color(x, 0, 0))",
            "First of Inner has the type Lub.Pixel, which is neither a color (Color or Vec4) nor a depth (float)"),
        ("Listed", "record struct Listed(Color Light, List<int> Places);", "new Listed(new Color(x, 0, 0), [])",
            "Places of Listed has the type TinySystem.List<int>, which is neither a color (Color or Vec4) nor a depth (float)"),
        ("Twice", "record struct Twice(float Near, Color Light, float Far);", "new Twice(x, new Color(x, 0, 0), x)", "Far of Twice is a second depth, and a pixel has one"),
        ("Five", "record struct Five(Color A, Color B, Color C, Color D, Vec4 E);", "new Five(new Color(x, 0, 0), new Color(x, 0, 0), new Color(x, 0, 0), new Color(x, 0, 0), new Vec4(x, 0, 0, 1))",
            "E of Five is a color for a fifth target, and a pass has at most 4"),
        ("float", "", "x", "a pixel answers a Color or a record of what it writes, and float is neither"),
    ];

    // The same draw with its functions, and with these functions as values.
    static readonly (string WithFunctions, string WithValues) draws = (
        "Gpu.Draw(3, (i, k) => new Corner<float>(new Vec4(i, k, dt, 1), i), x => new Color(x, dt, 1), new DrawOptions { }, many: 8);",
        "Gpu.DrawWith(3, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i, k, dt, 1), i)), Gpu.Pixels<float, Color>(x => new Color(x, dt, 1)), new DrawOptions { }, many: 8);");

    // What a function of C# is in each form. It is the item of a list: `a` is its number, and `b` and `x` are an int and a float that the CPU sends.
    static readonly (string Code, string Wgsl, string Msl, string Hlsl)[] spelled =
    [
        // Where C# stops, the function gives 0. Only WGSL has a rest of an int below 0
        ("a / b", "quotient(a, b)", "quotient(a, b)", "quotient(a, b)"),
        ("a % b", "rest(a, b)", "rest(a, b)", "rest(a, b)"),
        ("a / -1", "quotient(a, (-1i))", "quotient(a, (-1))", "quotient(a, (-1))"),
        ("a / 0", "quotient(a, 0i)", "quotient(a, 0)", "quotient(a, 0)"),
        ("a / 7 % 5", "((a / 7i) % 5i)", "rest((a / 7), 5)", "rest((a / 7), 5)"),
        // An int that gets too large goes on from the lowest one, which only a uint does in MSL and HLSL
        ("a + b", "(a + b)", "as_type<int>(as_type<uint>(a) + as_type<uint>(b))", "asint(asuint(a) + asuint(b))"),
        ("a - b", "(a - b)", "as_type<int>(as_type<uint>(a) - as_type<uint>(b))", "asint(asuint(a) - asuint(b))"),
        ("a * b", "(a * b)", "as_type<int>(as_type<uint>(a) * as_type<uint>(b))", "asint(asuint(a) * asuint(b))"),
        ("-a", "(-a)", "as_type<int>(as_type<uint>(0) - as_type<uint>(a))", "asint(asuint(0) - asuint(a))"),
        ("a & b ^ 3", "((a & b) ^ 3i)", "((a & b) ^ 3)", "((a & b) ^ 3)"),
        // The last five bits of the places
        ("a << b", "(a << u32(b & 31i))", "as_type<int>(as_type<uint>(a) << as_type<uint>(b & 31))", "asint(asuint(a) << asuint(b & 31))"),
        ("a >> 35", "(a >> 3u)", "(a >> 3u)", "(a >> 3u)"),
        ("a >>> b", "i32(u32(a) >> u32(b & 31i))", "as_type<int>(as_type<uint>(a) >> as_type<uint>(b & 31))", "asint(asuint(a) >> asuint(b & 31))"),
        ("a + x", "(f32(a) + b)", "(float(a) + b)", "(float(a) + b)"),
        ("(int)(a + x)", "whole((f32(a) + b))", "whole((float(a) + b))", "whole((float(a) + b))"),
        ("a % x", "(f32(a) % b)", "fmod(float(a), b)", "fmod(float(a), b)"),
        // Both numbers are calculated, and so are both sides
        ("a == 3 ? b : int.MinValue", "select(i32(-2147483648), b, ", "select((-2147483647 - 1), b, ", ", b, (-2147483647 - 1))"),
        ("a > 3 && a != b ? 1 : 0", "((a > 3i) & (a != b))", "(bool((a > 3) & (a != b)))", "(and((a > 3), (a != b)))"),
        ("Math.Atan2(a, x)", "atan2(f32(a), b)", "atan2(float(a), b)", "atan2(float(a), b)"),
        ("(float)Math.Min(a, -b)", "f32(min(a, b))", "float(min(a, b))", "float(min(a, b))"),
        // To the even one of two that are equally near
        ("Math.Round(a + x)", "round((f32(a) + b))", "rint((float(a) + b))", "round((float(a) + b))"),
        // The floats of the library are not sent. One that is no small whole number has all its bits
        ("MathUtil.Radians(a)", " * 0x1.1df46ap-6f)", " * as_type<float>(0x3c8efa35u))", " * asfloat(0x3c8efa35u))"),
    ];

    // A name of an enum that the GPU changes.
    const string Choosing = "var format = GfxPixelFormat.Rgba8; for (var i = 0; i < 3; i++) if (a > i) format = GfxPixelFormat.R8; return format == GfxPixelFormat.R8 ? 1 : 0;";

    // A list that the function makes for itself: what it says about one, and what stands for that in each form. `v3` is the list, or the first number of its items.
    static readonly (string Body, string Wgsl, string Msl, string Hlsl)[] made =
    [
        ("var all = Lists.Repeat(0, 30); all[a] = 7; return all[2];", "  var v3 : array<i32, 30>;\n", "  struct { int at[30]; } v3 = {};\n", "  int v3[30];\n"),
        ("var all = Lists.Repeat(false, 3); all[a] = a > 7; return all[2] ? 1 : 0;", "  var v3 : array<bool, 3>;\n", "  struct { bool at[3]; } v3 = {};\n", "  bool v3[3];\n"),
        ("List<Vec2> all = [new Vec2(a, 1), new Vec2(2, 3)]; return (int)all[a].X;", "  var v3 : array<f32, 2>;\n  var v4 : array<f32, 2>;\n", "  struct { float at[2]; } v3 = {};\n  struct { float at[2]; } v4 = {};\n", "  float v3[2];\n  float v4[2];\n"),
        // C# stops where there is no item. Here it is the nearest one
        ("var all = Lists.Repeat(0, 30); all[a] = 7; return all[2];", "= max(min(a, 29i), 0i);\n", "= max(min(a, 29), 0);\n", "= max(min(a, 29), 0);\n"),
        ("var all = Lists.Repeat(0, 30); all[2] = a; return all[2];", "  v3[2i] = a;\n", "  v3.at[2] = a;\n", "  v3[2] = a;\n"),
    ];

    const string WithRoom = "Lists.Repeat(0, 30) makes a list of 30 at once, and its items can be set";

    // What a function can not do with such a list, and what the error says of it.
    static readonly (string Body, string Error)[] unmade =
    [
        ("List<int> all = []; all.Add(a); return all[0];", $"this list has no room for an item. {WithRoom}"),
        ("List<int> all = [a]; all.Add(a); return all[0];", $"this changes how many items a list has. {WithRoom}"),
        ("var all = Lists.Repeat(0, b); all[a] = 7; return all[2];", $"how many items this list has is not known when the shader is made. {WithRoom}"),
        ("var all = Lists.Repeat(0, a); all[a] = 7; return all[2];", $"how many items this list has is not known when the shader is made. {WithRoom}"),
        ("var all = Lists.Repeat(0, 3); if (b > 3) all = Lists.Repeat(1, 3); all[a] = 7; return all[2];", "a TinySystem.List<int> can not change there"),
        ("return Changed(all, a);", "Game.Of changes something"),
        ("var mine = all; mine[a] = 7; return mine[2];", "Game.Of changes something"),
    ];

    // The same for a function that answers a list, as an item of a list of the GPU.
    static readonly (string Body, string Wgsl)[] answered =
    [
        ("var all = Lists.Repeat(0, 3); all[a] = 7; return all;", "    var start : i32 = a * 3i;\n"),
        ("return [a, 2];", "    var start : i32 = a * 2i;\n"),
        ("return [4, 5, 6, 7];", "    var start : i32 = a * 4i;\n"),
    ];

    static readonly string Inner = """
        using Lub;
        class Game : IGame
        {
            int frame = 0;
            public void Init() { }
            public void Frame(float dt)
            {
                frame++;
                var near = Gpu.Fill("near", frame, i => Lists.Repeat(i, 5));
                _ = Gpu.Fill("sums", frame, i => Sum(near.At(i)));
            }

            static int Sum(List<int> all)
            {
                var sum = 0;
                foreach (var one in all) sum += one;
                return sum;
            }
        }
        """;

    static readonly (string Body, string Error)[] unanswered =
    [
        ("return Lists.Repeat(a, b);", $"how many items this list has is not known when the shader is made. {WithRoom}"),
        ("return all;", $"how many items this list has is not known when the shader is made. {WithRoom}"),
        ("if (a > 3) return [a]; return [b];", "a TinySystem.List<int> can not go there"),
    ];

    // The words that the CPU sends, where the function reads an int and a float of it: an int never is a float, and a float comes from its bits.
    static readonly (Form Form, string Int, string Float)[] words =
    [
        (Form.Wgsl, @"  v\d+ = item_words\[\d+i\];\n", @"  v\d+ = bitcast<f32>\(item_words\[\d+i\]\);\n"),
        (Form.Msl, @"  v\d+ = item_words\[\d+\];\n", @"  v\d+ = as_type<float>\(item_words\[\d+\]\);\n"),
        (Form.Hlsl, @"  v\d+ = item_words\[\d+\];\n", @"  v\d+ = asfloat\(item_words\[\d+\]\);\n"),
    ];

    // Lists whose items lie in memory in the same way on every machine, and lists whose items do not, or are no whole words.
    const string Lists = """
        List<Thing> things = [];
        List<Mat4> turns = [];
        List<int?> sizes = [];
        List<Named> named = [];
        List<Timed> timed = [];
        List<Lamp> lamps = [];
        List<bool> flags = [];
        List<Look> looks = [];
        List<Place> places = [];
        List<Paint> paints = [];
        List<End> ends = [];
        """;

    const string ListTypes = """
        record struct Look(byte Red, bool IsLit, byte Green);
        record struct Thing(bool IsShown, Vec3? At, Look Look, byte Level, Tone Tone, float Size);
        record struct Place(Vec2 At, int Which);
        record struct Paint(byte Red, byte Green, byte Blue, bool IsWet);
        record struct End(float Size, bool IsLast);
        record struct Named(string Name, int Size);
        record struct Timed(int Size, long Time);
        class Lamp { public required int Size; }
        enum Tone { Warm, Cold }
        """;

    // Where a corner and a pixel read a part of the item of `Lists` that starts at the word `at`.
    static readonly (string Code, string Wgsl)[] lying =
    [
        ("things[a].IsShown ? 1 : 0", "((words[at] & 255i) != 0i)"),
        ("things[a].Look.IsLit ? 1 : 0", "((i32(u32(words[(at + 5i)]) >> 8u) & 255i) != 0i)"),
        ("things[a].Look.Green", "f32((i32(u32(words[(at + 5i)]) >> 16u) & 255i))"),
        ("things[a].Level", "f32((i32(u32(words[(at + 5i)]) >> 24u) & 255i))"),
        ("things[a].Tone == Tone.Cold ? 1 : 0", "(words[(at + 6i)] == 1i)"),
        ("things[a].Size", "bitcast<f32>(words[(at + 7i)])"),
        ("turns[a].M21", "bitcast<f32>(words[(at + 9i)])"),
        ("things[a].At == null ? 1 : 0", "(words[(at + 1i)] == 0i)"),
        ("things[a].At is { } p ? p.Z : 5", "select(b, bitcast<f32>(words[(at + 4i)]), "),
        ("sizes[a] ?? 5", "select(5i, words[(at + 1i)], "),
    ];

    // The lists that a function reads, and how the CPU sends them where it is one of a corner or a pixel, and where it is an item of a list that the GPU
    // calculates: how many of them with one copy of the memory, and how many with a loop that sends one number after the other.
    static readonly (string Code, (int Copies, int Loops) Drawn, (int Copies, int Loops) Calculated)[] sent =
    [
        ("things[a].Size + turns[a].M00", (2, 0), (1, 1)),
        // Both kinds in the same words
        ("things[a].Size + lamps[a].Size", (1, 1), (0, 2)),
        // Every byte of an item is one of a number that is always there
        ("turns[a].M00", (1, 0), (1, 0)),
        ("places[a].At.Y + places[a].Which", (1, 0), (1, 0)),
        ("paints[a].Green", (1, 0), (1, 0)),
        // Beside a byte, behind the last part, and in a T? that is missing
        ("things[a].Size", (1, 0), (0, 1)),
        ("ends[a].Size", (1, 0), (0, 1)),
        ("sizes[a] ?? 5", (1, 0), (0, 1)),
        ("named[a].Size", (0, 1), (0, 1)),
        ("timed[a].Size", (0, 1), (0, 1)),
        ("lamps[a].Size", (0, 1), (0, 1)),
        ("flags[a] ? 1 : 0", (0, 1), (0, 1)),
        ("looks[a].Red", (0, 1), (0, 1)),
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

    // The same in MSL and HLSL, which differ in how they take the bits of an int as those of a uint and back.
    static string LoopsLikeC(string toInt, string toUint) =>
        Regex.Replace(Regex.Replace(LoopsInWgsl.Replace("loop {", "while (true) {"), @"(\d)i\b", "$1"), @"\((v\d) ([+*]) (\w+)\)", $"{toInt}({toUint}($1) $2 {toUint}($3))");

    // What WGSL refuses as a constant, each with what stands for it: an operation on literals alone, and what is no number. No other form needs to
    // know what a constant is.
    static readonly (Expression Of, string Wgsl, string Msl, string Hlsl)[] literals =
    [
        (new Arithmetic(ArithmeticOperator.Divide, NumberKind.Float, new FloatLiteral(1), new FloatLiteral(0)), "(k0 / 0.0f)", "(k0 / 0.0f)", "(k0 / 0.0f)"),
        (new Il.Convert(NumberKind.Int, NumberKind.Float, new Arithmetic(ArithmeticOperator.Add, NumberKind.Int, new IntLiteral(int.MaxValue), new IntLiteral(1))), "f32((k1 + 1i))", "float(as_type<int>(as_type<uint>(k1) + as_type<uint>(1)))", "float(asint(asuint(k1) + asuint(1)))"),
        (new FloatLiteral(float.NegativeInfinity), "bitcast<f32>(k2)", "as_type<float>(0xff800000u)", "asfloat(0xff800000u)"),
        (new FloatLiteral(-0.1f), "(-0x1.99999ap-4f)", "as_type<float>(0xbdcccccdu)", "asfloat(0xbdcccccdu)"),
        (new FloatLiteral(-3), "(-3.0f)", "(-3.0f)", "(-3.0f)"),
        (new FloatLiteral(-0f), "(-0.0f)", "as_type<float>(0x80000000u)", "asfloat(0x80000000u)"),
        (new FloatLiteral(1e-40f), "0x0.022d84p-126f", "as_type<float>(0x000116c2u)", "asfloat(0x000116c2u)"),
        (new FloatLiteral(float.NaN), "bitcast<f32>(k3)", "as_type<float>(0x7fc00000u)", "asfloat(0x7fc00000u)"),
    ];

    const string Kept = """
          var k0 : f32 = 1.0f;
          var k1 : i32 = 2147483647i;
          var k2 : i32 = (-8388608i);
          var k3 : i32 = 2143289344i;
        """;

    [GeneratedRegex("\"(//tcs [^\"]*)\"")]
    private static partial Regex Text();

    // The version stands behind the text of a stage that draws. A list gets it behind how many items it has, how many have room, how large one is, and
    // whether it leaves some out.
    [GeneratedRegex("\"(//tcs [^\"]*)\"(?:, [^,]*, [^,]*, [^,]*, (?:true|false))?, (-?[0-9]+)")]
    private static partial Regex TextAndVersion();

    // The texts of the stages of the program, in their order.
    static string[] Of(Tcs tcs, Form[] forms, string game) => [.. Lines(tcs, forms, game).SelectMany(line => Text().Matches(line)).Select(match => match.Groups[1].Value)];

    static (string Text, int Version)[] Versions(Tcs tcs, Form[] forms, string game) =>
        [.. Lines(tcs, forms, game).SelectMany(line => TextAndVersion().Matches(line)).Select(match => (match.Groups[1].Value, int.Parse(match.Groups[2].Value)))];

    // What tcs makes of the game: a program, or what it refuses.
    static Bound Split(Tcs tcs, Form[] forms, string game) => Split(tcs, new Bind.Binder { }, new Splitter { Forms = [.. forms] }, game);

    // With the ones that have seen the program as it was before an edit.
    static Bound Split(Tcs tcs, Bind.Binder binder, Splitter splitter, string game)
    {
        var files = tcs.With(new SourceText("Game.cs", game, false));
        var bound = binder.Bind(files);
        return bound is Il.Program whole ? splitter.Split(whole, files) : bound;
    }

    // What the program became.
    static IEnumerable<string> Lines(Tcs tcs, Form[] forms, string game) => Lines(tcs, new Bind.Binder { }, new Splitter { Forms = [.. forms] }, game);

    static IEnumerable<string> Lines(Tcs tcs, Bind.Binder binder, Splitter splitter, string game)
    {
        var bound = Split(tcs, binder, splitter, game);
        if (bound is Refused refused) throw new Exception($"tcs refuses the game: {refused.Errors[0].Text}");
        if (bound is not Il.Program program) throw new Exception("neither a program nor refused");
        return program.Functions.Select(function => string.Join("\n", IlText.Lines(program, function)));
    }

    // Two programs, of which the second has the stages of the first and others: as many versions as texts, none of them the same for two, all below 0.
    static string? Misnumbered(Tcs tcs)
    {
        var first = Versions(tcs, [Form.Spirv], Game);
        var second = Versions(tcs, [Form.Spirv], "\n" + Game.Replace("frame, 1)", "x, 1)"));
        var other = Versions(tcs, [Form.Spirv, Form.Wgsl], Game);
        var all = first.Concat(second).Concat(other).ToList();
        if (first.Length != 6 || second.Length != 6 || other.Length != 6) return $"{first.Length}, {second.Length} and {other.Length} stages with a version, and not 6 each";
        if (all.Select(one => one.Text).Distinct().Count() != 13) return "one stage is another one in the second program, and all are in other forms";
        if (all.Distinct().Count() != 13 || all.Select(one => one.Version).Distinct().Count() != 13) return $"the versions {string.Join(", ", all.Select(one => one.Version))}";
        return all.All(one => one.Version < 0) ? null : "a version that is not below 0";
    }

    // A game that does this in its frame.
    static string Doing(string statement, string declared = "") => $$"""
        using Lub;
        {{declared}}
        class Game : IGame
        {
            public void Init() { }
            public void Frame(float dt)
            {
                {{statement}}
            }
        }
        """;

    // A game whose pixels answer a value of the type. The left ones are not there.
    static string Pixels(string type, string declared, string answer) => Doing($"_ = Gpu.Pixels<float, {type}>(x => x > 0.5f ? {answer} : null);", declared);

    static string? Written(Tcs tcs, (string Type, string Declared, string Answer, string[] Given) one)
    {
        var text = Of(tcs, [Form.Wgsl], Pixels(one.Type, one.Declared, one.Answer))[0];
        var given = Regex.Match(text, @"^struct Given \{\n(.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        if (Differs(given.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim(' ', ',')), one.Given) is { } wrong) return $"{one.Type}: {wrong}";
        return text.Contains(" -> Given") == one.Given.Length > 0 && text.Contains("discard;") ? null : $"{one.Type}: {text}";
    }

    static string? NotRefused(Tcs tcs, (string Type, string Declared, string Answer, string Error) one)
    {
        if (Split(tcs, [Form.Wgsl], Pixels(one.Type, one.Declared, one.Answer)) is not Refused refused) return $"{one.Type} is taken";
        return Differs(refused.Errors.Select(error => error.Text), [$"this runs on the GPU, but {one.Error}"]);
    }

    // The same corners and pixels at two places and other ones at a third: the name that the engine knows a stage by comes from its text alone.
    static string? Misnamed(Tcs tcs)
    {
        const string Twice = """
            using Lub;
            class Game : IGame
            {
                public void Init() { }
                public void Frame(float dt) { Here(dt); There(dt); Other(dt); }
                void Here(float dt) => Gpu.Draw(3, (a, k) => new Corner<int>(new Vec4(dt, 0, 0, 1), a), a => new Color(dt, 0, 0), new DrawOptions { });
                void There(float dt) => Gpu.Draw(3, (a, k) => new Corner<int>(new Vec4(dt, 0, 0, 1), a), a => new Color(dt, 0, 0), new DrawOptions { });
                void Other(float dt) => Gpu.Draw(3, (a, k) => new Corner<int>(new Vec4(0, dt, 0, 1), a), a => new Color(0, dt, 0), new DrawOptions { });
            }
            """;
        var named = Lines(tcs, [Form.Wgsl], Twice).SelectMany(line => NameAndText().Matches(line)).Select(match => (Name: match.Groups[1].Value, Text: match.Groups[2].Value)).ToList();
        if (named.Count != 6) return $"{named.Count} stages with a name, and not 6";
        if (named.Select(one => one.Text).Distinct().Count() != 4) return "the texts are not the 4 that were written";
        if (named.Distinct().Count() != 4 || named.Select(one => one.Name).Distinct().Count() != 4) return $"the names {string.Join(", ", named.Select(one => one.Name))}";
        return null;
    }

    [GeneratedRegex("\"([^\"]*)\", \"(//tcs [^\"]*)\"")]
    private static partial Regex NameAndText();

    // Five numbers of the game that the corners read: they are a block of two rows of four, as a hand-written shader has its numbers, and no buffer.
    // The CPU fills the rows up with zeros.
    static string? Unblocked(Tcs tcs)
    {
        const string Numbers = """
            using Lub;
            class Game : IGame
            {
                float a = 1;
                float b = 2;
                float c = 3;
                float d = 4;
                float e = 5;
                public void Init() { }
                public void Frame(float dt) => Gpu.Draw(3, (k, which) => new Corner<int>(new Vec4(a, b, c, d * k + e), k), k => new Color(0, 0, 0), new DrawOptions { });
            }
            """;
        (Form Form, string Block, string Read)[] wanted =
        [
            (Form.Wgsl, "var<uniform> corner_slots : array<vec4<i32>, 2>;", "bitcast<f32>(corner_slots[1i].x)"),
            (Form.Msl, "const device int4* corner_slots [[buffer(0)]]", "as_type<float>(corner_slots[1].x)"),
            (Form.Hlsl, "cbuffer corner_slots_block : register(b1) { int4 corner_slots[2]; };", "asfloat(corner_slots[1].x)"),
        ];
        foreach (var one in wanted)
        {
            var text = Of(tcs, [one.Form], Numbers).First(stage => stage.Contains("vs_main"));
            if (!text.StartsWith("//tcs 2 0 0 0\n") || !text.Contains(one.Block) || !text.Contains(one.Read) || text.Contains("corner_words")) return text;
        }
        var host = Lines(tcs, [Form.Wgsl], Numbers).First(function => function.Contains("vs_main"));
        return Regex.IsMatch(host, @"new TinySystem\.List<float> \[[^\]]*, 0f, 0f, 0f\]") && !Regex.IsMatch(host, @"new TinySystem\.List<float> \[[^\]]*, 0f, 0f, 0f, 0f\]") ? null : host;
    }

    // An item of a list, with the names of `spelled`.
    static string Item(Tcs tcs, Form form, string code, string beside = "", string types = "") => Named(Of(tcs, [form], Filling(code, beside, types))[0]);

    static string Named(string text)
    {
        foreach (Match sent in Regex.Matches(text, @"(v\d+) = [\w<>(]*\w+_(?:words\[\d+i?\]|slots\[\d+i?\]\.[xyzw])\)?;")) text = Regex.Replace(text, $@"\b{sent.Groups[1].Value}\b", "b");
        return Regex.Replace(text, @"\bv1\b", "a");
    }

    // A game that calculates a list, whose items the code gives.
    static string Filling(string code, string beside = "", string types = "") => $$"""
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
        {{types}}
        """;

    // A pixel that is there where the code says so.
    static string Holed(string code) => $$"""
        using Lub;
        class Game : IGame
        {
            public void Init() { }
            public void Frame(float dt) =>
                Gpu.Draw(3, (a, k) => new Corner<float>(new Vec4(a, 0, 0, 1), a), x => {{code}}, new DrawOptions { });
            static Color? Later(float x, float dt)
            {
                if (x < dt) return null;
                return new Color(x, dt, x * dt);
            }
        }
        """;

    // The pixel of such a game gives no number to a pixel that is not there: no 0 stands in for its color.
    static string? Zeroed(Tcs tcs, string code) =>
        Of(tcs, [Form.Wgsl], Holed(code)).First(text => text.Contains("@fragment")) is var text && !text.Contains("0.0f") ? null : $"{code} has a 0 in\n{text}";

    // A game that draws. The code gives something of each corner and of each pixel.
    static string Drawing(string code, string beside, string types) => $$"""
        using Lub;
        class Game : IGame
        {
            {{beside}}
            public void Init() { }
            public void Frame(float dt) =>
                Gpu.Draw(3, (a, k) => new Corner<int>(new Vec4({{code}}, 0, 0, 1), a), a => new Color({{code}}, 0, 0), new DrawOptions { });
        }
        {{types}}
        """;

    // A corner and a pixel that read `Lists`, with `at` for the word where the item of the list starts.
    static IEnumerable<string> OfLists(Tcs tcs, string code) => Of(tcs, [Form.Wgsl], Drawing(code, Lists, ListTypes)).Select(stage =>
    {
        var text = Regex.Replace(Named(stage), @"\b(corner|pixel)_words\b", "words");
        text = Regex.Replace(text, @"\(b \+ \(max\(min\(a, \(b - 1i\)\), 0i\) \* \d+i\)\)", "at");
        foreach (Match kept in Regex.Matches(text, @"  (v\d+) = at;")) text = Regex.Replace(text, $@"\b{kept.Groups[1].Value}\b", "at");
        return text;
    });

    // What is wrong with how the CPU sends the lists to each stage of the game.
    static string? Sent(Tcs tcs, string game, int stages, (int Copies, int Loops) wanted)
    {
        var hosts = Lines(tcs, [Form.Wgsl], game).Where(function => Regex.IsMatch(function, @"//tcs \d+ 1 ")).ToArray();
        if (hosts.Length != stages) return $"{hosts.Length} stages with words, and not {stages}";
        return First(hosts.Select(host => (Regex.Count(host, "add the memory of"), Regex.Count(host, @"\bloop\b")) is var got && got == wanted ? null : $"{got} copies and loops, and not {wanted}, in\n{host}"));
    }

    // Whether the CPU binds what the first line of the text says that the stage reads, by the names that the engine gives it (reflect_tcs_stage in
    // src/shader.cpp).
    static string? Unbound(string host)
    {
        var said = Regex.Match(host, @"""//tcs \d+ \d (\d) (\d)").Groups;
        var whose = host.Contains("[[vertex]]") ? "corner" : host.Contains("[[fragment]]") ? "pixel" : "item";
        string[] wanted =
        [
            .. Enumerable.Range(0, int.Parse(said[1].Value)).Select(i => $"{whose}_texture_{i} Texture"),
            .. Enumerable.Range(0, int.Parse(said[2].Value)).Select(i => $"{whose}_list_{i} Buffer"),
        ];
        return Differs(Regex.Matches(host, @"new Lub\.Binding\(""(\w+)"", new Lub\.BindingValue\(Lub\.(\w+)Ref ").Select(one => $"{one.Groups[1].Value} {one.Groups[2].Value}"), wanted);
    }

    // Edits that move what a function reads, and leave the function and the type that it names as they are.
    static string? Moved(Tcs tcs, Func<string, string, string, string> harness)
    {
        string[] types =
        [
            "record struct Look(byte Red); record struct Thing(Look Look, float Size);",
            // At the same places, and without a byte that nobody sets
            "record struct Look(int Red); record struct Thing(Look Look, float Size);",
            "record struct Look(byte Red, float Light); record struct Thing(Look Look, float Size);",
            "record struct Look(byte Red, string Name); record struct Thing(Look Look, float Size);",
            "record struct Look(byte Red, Tone Tone); record struct Thing(Look Look, float Size); enum Tone { Warm }",
        ];
        var (binder, splitter) = (new Bind.Binder { }, new Splitter { Forms = [Form.Wgsl] });
        foreach (var one in types)
        {
            var game = harness("things[a].Size", "List<Thing> things = [];", one);
            var (edited, fresh) = (string.Join("\n", Lines(tcs, binder, splitter, game).SelectMany(line => Text().Matches(line))), string.Join("\n", Of(tcs, [Form.Wgsl], game).Select(text => $"\"{text}\"")));
            if (edited != fresh) return $"after the edit to {one}\n{edited}\n  and not\n{fresh}";
        }
        return null;
    }

    // The first line, and a section for each of the forms in this order.
    static string? Unlike(string text, params Form[] forms)
    {
        var sections = forms.Select(form => form == Form.Spirv ? @"//spirv\n07230203([0-9a-f]{8})+\n" : $@"//{StageText.NameOf(form)}\n(?!//)([^\n]+\n(?!//(?!wgsl|spirv|msl|hlsl)))+");
        return Regex.IsMatch(text, $@"\A//tcs \d+ [01] \d \d\n{string.Join("", sections)}\z") ? null : text;
    }

    // Whether the WGSL declares what the first line says, and nothing else, on lines as lub changes them (wgsl_place_resources in src/shader.cpp).
    static string? Undeclared(string text)
    {
        var said = Regex.Match(text, @"^//tcs (\d+) (\d) (\d) (\d)").Groups;
        var whose = text.Contains("@vertex") ? "corner" : text.Contains("@fragment") ? "pixel" : "item";
        List<string> wanted = [];
        for (var i = 0; i < int.Parse(said[3].Value); i++) wanted.AddRange([$"var {whose}_texture_{i}_texture : texture_2d<f32>;", $"var {whose}_texture_{i}_sampler : sampler;"]);
        if (said[2].Value == "1") wanted.Add($"var<storage, read> {whose}_words : array<i32>;");
        for (var i = 0; i < int.Parse(said[4].Value); i++) wanted.Add($"var<storage, read> {whose}_list_{i} : array<i32>;");
        if (whose == "item") wanted.Add($"var<storage, read_write> items : array<{(text.Contains("atomicAdd") ? "atomic<i32>" : "i32")}>;");
        if (said[1].Value != "0") wanted.Add($"var<uniform> {whose}_slots : array<vec4<i32>, {said[1].Value}>;");
        return Differs(text.Split('\n').Where(line => line.Contains("@binding")), wanted.Select((line, i) => $"@binding({i}) @group(0) {line}"));
    }

    // What stands in front of the statements of a stage with one form.
    static string Front(string text) => Regex.Match(text, @"\A[^\n]*\n//\w+\n(.*?_main\([^{]*\{\n)", RegexOptions.Singleline).Groups[1].Value;

    static string? Unchosen(Tcs tcs, Form form, string wanted) =>
        Item(tcs, form, "Of(a)", $"static int Of(int a) {{ {Choosing} }}") is var text && text.Contains(wanted) ? null : $"it has no {wanted} in\n{text}";

    // A game with a list whose items a function with this body gives.
    static string Making(string body, string type = "int") => Filling("Of(a, b)", $$"""
        List<int> all = [1, 2, 3];
        {{type}} Of(int a, int b) { {{body}} }
        static int Changed(List<int> all, int a)
        {
            all[a] = 7;
            return all[2];
        }
        """);

    static string? Unmade(Tcs tcs, Form form, string body, string wanted, string type = "int") => Named(Of(tcs, [form], Making(body, type))[0]) is var text && text.Contains(wanted) ? null : $"{body} has no {wanted} in\n{text}";

    static string? Unrefused(Tcs tcs, string body, string error, string type = "int")
    {
        if (Split(tcs, [Form.Wgsl], Making(body, type)) is not Refused refused) return $"{body} is taken";
        return refused.Errors.Count == 1 && refused.Errors[0].Text.Split(" (")[0] == $"this runs on the GPU, but {error}" ? null : $"{body}: {refused.Errors[0].Text}\n  and not {error}";
    }

    static string? Not(Tcs tcs, Form form, string code, string wanted) => Item(tcs, form, code) is var text && text.Contains(wanted) ? null : $"{code} is not {wanted} in\n{text}";

    // What is wrong when corners give the literals to the pixels, four of them together.
    static string? Literals(Form form, string four, Func<(Expression Of, string Wgsl, string Msl, string Hlsl), string> literal, string kept = "")
    {
        var text = StageText.Write(new Stage { Kind = StageKind.Corners, Locals = [new(Types.None, true)], Mixed = [.. literals.Select(one => one.Of)] }, null!, [form]);
        var wanted = literals.Select(literal).Chunk(4).Select((numbers, i) => $"  given.mixed{i} = {four}({string.Join(", ", numbers)});\n");
        return text.Contains(string.Join("", wanted)) && text.Contains(kept) ? null : text;
    }

    static string? First(IEnumerable<string?> wrongs) => wrongs.FirstOrDefault(wrong => wrong != null);

    // The tests, each with what is wrong, or null. `tcs` has the engine in its library.
    public static readonly (string Title, Func<Tcs, string?> Wrong)[] All =
    [
        ("the first line says what a stage reads", tcs => Differs(
            Of(tcs, [Form.Spirv], Game).Select(text => text.Split('\n')[0]).Order(),
            ["//tcs 0 0 0 0", "//tcs 0 0 1 0", "//tcs 0 1 0 0", "//tcs 0 1 0 1", "//tcs 1 0 0 0", "//tcs 1 0 0 1"])),
        ("the version of a stage is that of its text", Misnumbered),
        ("the name of a stage is that of its text", Misnamed),
        ("the numbers of a draw are a block of their own", Unblocked),
        ("a section for each form, in their order", tcs => First(
        [
            .. Of(tcs, [Form.Spirv], Game).Select(text => Unlike(text, Form.Spirv)),
            .. Of(tcs, [Form.Wgsl], Game).Select(text => Unlike(text, Form.Wgsl)),
            .. Of(tcs, [Form.Msl], Game).Select(text => Unlike(text, Form.Msl)),
            .. Of(tcs, [Form.Hlsl], Game).Select(text => Unlike(text, Form.Hlsl)),
            .. Of(tcs, [Form.Msl, Form.Wgsl, Form.Spirv, Form.Hlsl], Game).Select(text => Unlike(text, Form.Msl, Form.Wgsl, Form.Spirv, Form.Hlsl)),
        ])),
        ("WGSL declares what the stage reads", tcs => First(Of(tcs, [Form.Wgsl], Game).Select(Undeclared))),
        ("the CPU binds what the stage declares", tcs => First(new[] { Game, Draw }.SelectMany(game => Lines(tcs, [Form.Msl], game)).Where(host => host.Contains("\"//tcs ")).Select(Unbound))),
        ("what a stage gets and gives in MSL", tcs => Differs(Of(tcs, [Form.Msl], Draw).Select(Front), drawInMsl)),
        ("what a stage gets and gives in HLSL", tcs => Differs(Of(tcs, [Form.Hlsl], Draw).Select(Front), drawInHlsl)),
        ("a draw with functions is the one with these as values", tcs => Differs(
            Of(tcs, [Form.Spirv, Form.Wgsl], Doing(draws.WithFunctions)), Of(tcs, [Form.Spirv, Form.Wgsl], Doing(draws.WithValues)))),
        ("what a pixel writes is what it answers", tcs => First(answers.Select(one => Written(tcs, one)))),
        ("what a pixel can not answer", tcs => First(refused.Select(one => NotRefused(tcs, one)))),
        ("C# in WGSL", tcs => First(spelled.Select(one => Not(tcs, Form.Wgsl, one.Code, one.Wgsl)))),
        ("C# in MSL", tcs => First(spelled.Select(one => Not(tcs, Form.Msl, one.Code, one.Msl)))),
        ("C# in HLSL", tcs => First(spelled.Select(one => Not(tcs, Form.Hlsl, one.Code, one.Hlsl)))),
        // The first int is how many items there are
        ("the words that the CPU sends", tcs => First(words.Select(one => Of(tcs, [one.Form], Filling("a * b + (int)(a * x)"))[0] is var text && Regex.Count(text, one.Int) == 2 && Regex.Count(text, one.Float) == 1 ? null : text))),
        ("a name of an enum that changes", tcs => First(new[] { (Form.Wgsl, "  var v3 : i32;\n"), (Form.Msl, "  int v3 = 0;\n"), (Form.Hlsl, "  int v3 = 0;\n") }.Select(one => Unchosen(tcs, one.Item1, one.Item2)))),
        ("a list that a function makes, in WGSL", tcs => First(made.Select(one => Unmade(tcs, Form.Wgsl, one.Body, one.Wgsl)))),
        ("a list that a function makes, in MSL", tcs => First(made.Select(one => Unmade(tcs, Form.Msl, one.Body, one.Msl)))),
        ("a list that a function makes, in HLSL", tcs => First(made.Select(one => Unmade(tcs, Form.Hlsl, one.Body, one.Hlsl)))),
        ("items that are lists", tcs => First(answered.Select(one => Unmade(tcs, Form.Wgsl, one.Body, one.Wgsl, "List<int>")))),
        // C# stops a loop over a list that gets longer meanwhile. None of these can, and a shader has no stop in the step of a loop
        ("a loop over an item that is a list", tcs => Of(tcs, [Form.Wgsl], Inner)[1] is var text && text.Contains("loop {") && !text.Contains("flag") ? null : text),
        ("items that can not be lists", tcs => First(unanswered.Select(one => Unrefused(tcs, one.Body, one.Error, "List<int>")))),
        ("a list that a function can not make", tcs => First(unmade.Select(one => Unrefused(tcs, one.Body, one.Error)))),
        ("a loop in WGSL", tcs => Item(tcs, Form.Wgsl, "Search(a)", Loops) is var text && text.Contains(LoopsInWgsl) ? null : text),
        ("a loop in MSL", tcs => Item(tcs, Form.Msl, "Search(a)", Loops) is var text && text.Contains(LoopsLikeC("as_type<int>", "as_type<uint>")) ? null : text),
        ("a loop in HLSL", tcs => Item(tcs, Form.Hlsl, "Search(a)", Loops) is var text && text.Contains(LoopsLikeC("asint", "asuint")) ? null : text),
        ("a byte that may be missing", tcs => Item(tcs, Form.Wgsl, "lamps[a].Level ?? 7", "List<Lamp> lamps = [];", "class Lamp { public byte? Level = null; }") is var text && text.Contains("select(") ? null : text),
        ("a pixel that is not there has no color", tcs => First(new[] { "x < dt ? null : new Color(x, dt, x * dt)", "x < dt ? null : x > 2 ? null : new Color(x, dt, x * dt)", "Later(x, dt)" }.Select(code => Zeroed(tcs, code)))),
        ("an item as it lies in memory", tcs => First(lying.Select(one => First(OfLists(tcs, one.Code).Select(text => text.Contains(one.Wgsl) ? null : $"{one.Code} is not {one.Wgsl} in\n{text}"))))),
        ("how the lists of a draw go over", tcs => First(sent.Select(one => Sent(tcs, Drawing(one.Code, Lists, ListTypes), 2, one.Drawn)))),
        ("how the lists of a list go over", tcs => First(sent.Select(one => Sent(tcs, Filling(one.Code, Lists, ListTypes), 1, one.Calculated)))),
        ("an edit moves what a draw reads", tcs => Moved(tcs, Drawing)),
        ("an edit moves what an item of a list reads", tcs => Moved(tcs, (code, beside, types) => Filling(code, beside, types))),
        ("no constant operation in WGSL", _ => Literals(Form.Wgsl, "vec4<f32>", one => one.Wgsl, Kept)),
        ("the bits of a literal in MSL", _ => Literals(Form.Msl, "float4", one => one.Msl)),
        ("the bits of a literal in HLSL", _ => Literals(Form.Hlsl, "float4", one => one.Hlsl)),
        ("the forms of the command line", _ => Asked([], ["a.cs"], [Form.Spirv]) ?? Asked(["--gpu", "wgsl", "--gpu", "spirv", "--gpu", "wgsl"], ["--lib", "a.cs"], [Form.Wgsl, Form.Spirv])),
        ("a form that there is none of", _ => Cli.Gpu.ReadOrNull(["--gpu", "glsl", "a.cs"]) == null && Cli.Gpu.ReadOrNull(["--gpu"]) == null ? null : "it is taken"),
    ];

    static string? Asked(string[] options, string[] files, Form[] forms) =>
        Cli.Gpu.ReadOrNull([.. options, .. files]) is not { } read ? "it is refused" : Differs(read.Rest, files) ?? Differs(read.Splitter.Forms.Select(form => $"{form}"), forms.Select(form => $"{form}"));

    static string? Differs(IEnumerable<string> ones, IEnumerable<string> others) => ones.SequenceEqual(others) ? null : $"{string.Join(" | ", ones)}\n  and not {string.Join(" | ", others)}";
}
