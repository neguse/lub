using System.Text.RegularExpressions;
using Common;
using Il;
using Layers;
using Split;

namespace TcsTests;

// What the functions that a game hands to the GPU become (src/tcs/Split), as the text that the shader is handed over in.
static partial class Stages
{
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
                Gpu.Draw(3, i => new Corner<float>(new Vec4(i, 0, 0, 1), i), x => new Color(x, frame, 1), new DrawOptions { });
                Gpu.Draw(3, i => new Corner<float>(new Vec4(i, heights.At(i), 0, 1), i), x => Gpu.Sample(texture, new Vec2(x, x)), new DrawOptions { });
            }
        }
        """;

    [GeneratedRegex("\"(//tcs [^\"]*)\"")]
    private static partial Regex Text();

    // The texts of the stages of the program, in their order.
    static string[] Of(Tcs tcs, List<Form> forms, string game)
    {
        var files = tcs.With(new SourceText("Game.cs", game, false));
        var bound = new Bind.Binder { }.Bind(files);
        if (bound is Il.Program whole) bound = new Splitter { Forms = [.. forms] }.Split(whole, files);
        if (bound is Refused refused) throw new Exception($"tcs refuses the game: {refused.Errors[0].Text}");
        if (bound is not Il.Program program) throw new Exception("neither a program nor refused");
        return [.. program.Functions.SelectMany(function => Text().Matches(string.Join("\n", IlText.Lines(program, function))).Select(match => match.Groups[1].Value))];
    }

    // The tests, each with what is wrong, or null. `tcs` has the engine in its library.
    public static readonly (string Title, Func<Tcs, string?> Wrong)[] All =
    [
        ("the first line says what a stage reads", tcs => Differs(
            Of(tcs, [Form.Spirv], Game).Select(text => text.Split('\n')[0]).Order(),
            ["//tcs 0 0 0", "//tcs 0 1 0", "//tcs 1 0 0", "//tcs 1 0 0", "//tcs 1 0 1"])),
        ("one section for each form", tcs => Of(tcs, [Form.Spirv], Game).Select(text => Spirv().IsMatch(text) ? null : text).FirstOrDefault(wrong => wrong != null)),
        ("the forms of the command line", _ => Asked([], ["a.cs"], [Form.Spirv]) ?? Asked(["--gpu", "spirv", "--gpu", "spirv"], ["--lib", "a.cs"], [Form.Spirv])),
        ("a form that there is none of", _ => Cli.Gpu.ReadOrNull(["--gpu", "msl", "a.cs"]) == null && Cli.Gpu.ReadOrNull(["--gpu"]) == null ? null : "it is taken"),
    ];

    [GeneratedRegex(@"^//tcs [01] \d \d\n//spirv\n07230203([0-9a-f]{8})+\n$")]
    private static partial Regex Spirv();

    static string? Asked(string[] options, string[] files, Form[] forms) =>
        Cli.Gpu.ReadOrNull([.. options, .. files]) is not { } read ? "it is refused" : Differs(read.Files, files) ?? Differs(read.Splitter.Forms.Select(form => $"{form}"), forms.Select(form => $"{form}"));

    static string? Differs(IEnumerable<string> ones, IEnumerable<string> others) => ones.SequenceEqual(others) ? null : $"{string.Join(" | ", ones)}\n  and not {string.Join(" | ", others)}";
}
