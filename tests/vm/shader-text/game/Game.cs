// Shaders whose text is in the code. The game saves its own source while it runs, and the first frame with the new text draws with it:
// on the left a shader of Gfx.UseShader, on the right a Lubx.Fill.
// A text that does not compile leaves what was drawn before it, and the log says why (../expect.txt).
// The texts that are searched for are taken apart, so that each of them is in this file once.
using Lub;
using Lubx;

// Before says where the text Old stands.
record struct Change(string Before, string Old, string New);

class Game : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;
    const string Own = """
        [shader("fragment")] float4 fs_main() : SV_Target {
          float4 own = float4(1, 0, 0, 1);
          return own;
        }
        """;
    static readonly Fill Filled = new Fill
    {
        Key = "filled",
        Source = """
            [shader("fragment")] float4 fs_main() : SV_Target {
              float4 filled = float4(1, 0, 0, 1);
              return filled;
            }
            """,
    };
    // Has never compiled when it is used for the first time
    const string Late = """
        [shader("fragment")] float4 fs_main() : SV_Target {
          float4 late = none;
          return late;
        }
        """;

    int frame = 0;
    // The number of saves
    int step = 0;
    string failed = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    static bool UsesLate() => false;

    public void Frame(float dt)
    {
        frame += 1;
        if (frame > 3000) Fail("the new code never came");
        var target = Gfx.UseTextureEmpty("target", 2, 1, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        // The first frame that uses Late stops at its draw, so the text that mends it is saved before
        if (App.JustLoaded() && step == 4) Save([new Change("late = ", "none;", "float4(1, 1, 1, 1);")]);
        if (Gfx.TakeRead("colors") is { } read) Judge(read.Id, $"{NameOf(read, 0)} {NameOf(read, 1)}");

        Gfx.BeginPass(new PassOptions { Target = target });
        Gfx.Draw(Gfx.UseShader("own", Vs, Own), 3, [], new DrawOptions { Cull = GfxCull.None, Depth = false });
        Gfx.EndPass();
        Filled.Draw(target, [], new Vec4(0.5f, 0, 0.5f, 1));
        if (UsesLate())
        {
            Gfx.BeginPass(new PassOptions { Target = target });
            Gfx.Draw(Gfx.UseShader("late", Vs, Late), 3, [], new DrawOptions { Cull = GfxCull.None, Depth = false });
            Gfx.EndPass();
        }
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
                Expect(colors, "red red");
                Save([new Change("own = ", "float4(1, 0, 0, 1);", "float4(0, 1, 0, 1);"), new Change("filled = ", "float4(1, 0, 0, 1);", "float4(0, 1, 0, 1);")]);
                break;
            case 1:
                Expect(colors, "green green");
                Save([new Change("own = ", "float4(0, 1, 0, 1);", "broken_own;"), new Change("filled = ", "float4(0, 1, 0, 1);", "broken_fill;")]);
                break;
            case 2:
                Expect(colors, "green green");
                Save([new Change("own = ", "broken_own;", "float4(0, 0, 1, 1);"), new Change("filled = ", "broken_fill;", "float4(0, 0, 1, 1);")]);
                break;
            case 3:
                Expect(colors, "blue blue");
                Save([new Change("UsesLate() => ", "false;", "true;")]);
                break;
            case 5:
                Expect(colors, "white white");
                if (failed == "") Console.WriteLine("PASS");
                App.Quit(failed == "" ? 0 : 1);
                break;
            default: Fail($"a picture after save {saves}"); break;
        }
    }

    void Save(List<Change> changes)
    {
        step += 1;
        var text = Io.LoadText("Game.cs").Text ?? "";
        foreach (var change in changes)
        {
            if (!text.Contains($"{change.Before}{change.Old}")) Fail($"{change.Before}{change.Old} is not in the source");
            text = text.Replace($"{change.Before}{change.Old}", $"{change.Before}{change.New}");
        }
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

    static string NameOf(TextureRead read, int x)
    {
        var red = read.Pixels.At(x * 4) > 200;
        var green = read.Pixels.At(x * 4 + 1) > 200;
        var blue = read.Pixels.At(x * 4 + 2) > 200;
        return red && green && blue ? "white" : red ? "red" : green ? "green" : blue ? "blue" : "black";
    }
}
