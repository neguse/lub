// Eight kinds of things with a vertex shader each, and one fragment shader for all of them. The game saves its own source while it runs, and the first
// frame with the new text draws with it.
// The driver compiles what was edited once, however many kinds use it, and the rest of their pipelines is only linked anew. The counts of
// LUB_GPU_STATS say so (../expect.txt):
// - 41 pipelines: 8 at first, 8 after each of the 4 edits of the fragment shader, 1 after the edit of a vertex shader.
// - 16 parts of pipelines: at first the 8 vertex shaders, the fragment shader, the input and the output. Then 1 for each edit. The one that only declares
//   a texture compiles to the same code, but the part binds something else.
// The texts that are searched for are taken apart, so that each of them is in this file once.
using Lub;

// Before says where the text Old stands.
record struct Change(string Before, string Old, string New);

class Game : IGame
{
    const int Kinds = 8;
    // The kind whose vertex shader is edited: how much of its column it fills
    const int Edited = 3;
    const string Filled = "1.0";
    const string Declared = "";
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          float2 corner = float2((column + (vid & 1)) / 8, (vid >> 1) * filled);
          return float4(corner * 2 - 1, 0.0, 1.0);
        }
        """;
    const string Fs = """
        [shader("fragment")] float4 fs_main() : SV_Target {
          float4 all = float4(1, 0, 0, 1);
          return all;
        }

        """;

    int frame = 0;
    // The number of saves
    int step = 0;
    string failed = "";

    // Each kind fills the column of pixels with its number.
    static string VsOf(int kind) => $"static const float column = {kind}; static const float filled = {(kind == Edited ? Filled : "1.0")};\n{Vs}";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        if (frame > 3000) Fail("the new code never came");
        var target = Gfx.UseTextureEmpty("target", Kinds, 2, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        if (Gfx.TakeRead("colors") is { } read) Judge(read.Id, $"{Row(read, 0)} {Row(read, 1)}");

        Gfx.BeginPass(new PassOptions { Target = target });
        for (var kind = 0; kind < Kinds; kind++)
            Gfx.Draw(Gfx.UseShader($"kind{kind}", VsOf(kind), $"{Fs}{Declared}"), 4, [],
                new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
        Gfx.EndPass();
        if (App.JustLoaded()) Gfx.RequestRead("colors", target, step);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    // What the first frame after a save has drawn, and the next save.
    void Judge(int saves, string colors)
    {
        switch (saves)
        {
            case 0:
                Expect(colors, "rrrrrrrr rrrrrrrr");
                Save(new Change("all = ", "float4(1, 0, 0, 1);", "float4(0, 1, 0, 1);"));
                break;
            case 1:
                Expect(colors, "gggggggg gggggggg");
                Save(new Change("all = ", "float4(0, 1, 0, 1);", "float4(0, 0, 1, 1);"));
                break;
            case 2:
                Expect(colors, "bbbbbbbb bbbbbbbb");
                Save(new Change("all = ", "float4(0, 0, 1, 1);", "float4(1, 1, 1, 1);"));
                break;
            case 3:
                Expect(colors, "wwwwwwww wwwwwwww");
                Save(new Change("Declared = ", "\"\";", "\"LUB_TEXTURE2D(unused);\";"));
                break;
            case 4:
                Expect(colors, "wwwwwwww wwwwwwww");
                Save(new Change("Filled = ", "\"1.0\";", "\"0.5\";"));
                break;
            case 5:
                Expect(colors, "www.wwww wwwwwwww");
                if (failed == "") Console.WriteLine("PASS");
                App.Quit(failed == "" ? 0 : 1);
                break;
            default: Fail($"a picture after save {saves}"); break;
        }
    }

    void Save(Change change)
    {
        step += 1;
        var text = Io.LoadText("Game.cs").Text ?? "";
        if (!text.Contains($"{change.Before}{change.Old}")) Fail($"{change.Before}{change.Old} is not in the source");
        text = text.Replace($"{change.Before}{change.Old}", $"{change.Before}{change.New}");
        if (Io.SaveText("Game.cs", text) is { } error) Fail(error);
    }

    void Expect(string colors, string wanted)
    {
        if (colors != wanted) Fail($"{colors}, and not {wanted}");
    }

    void Fail(string message)
    {
        failed = message;
        Console.WriteLine($"FAIL after {step} saves: {message}");
        App.Quit(1);
    }

    static string Row(TextureRead read, int y)
    {
        List<string> row = [];
        for (var x = 0; x < read.Width; x++)
        {
            var at = y * read.Stride + x * 4;
            var red = read.Pixels.At(at) > 200;
            var green = read.Pixels.At(at + 1) > 200;
            var blue = read.Pixels.At(at + 2) > 200;
            row.Add(red && green && blue ? "w" : red ? "r" : green ? "g" : blue ? "b" : ".");
        }
        return row.Join("");
    }
}
