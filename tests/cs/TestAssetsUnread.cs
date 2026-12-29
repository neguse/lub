// Assets.Ogg and Assets.Wav try a file that they can not read once for each contents, and not in every frame: decoding is slow, also when it fails.
// The game that calls them is opened with App.Use, and its trace tells in which frames the line that decodes ran.
using Lub;
using Lubx;

class TestAssetsUnreadChild : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        // Both kinds stand behind one key, as in a game that does not know the kind of a file
        _ = Assets.Ogg("sound", TestAssetsUnread.Path) ?? Assets.Wav("sound", TestAssetsUnread.Path);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
    }
}

class TestAssetsUnread : IGame
{
    public const string Path = ".lub/assets_unread.ogg";
    const string Source = "cs-lib/lubx/Assets.cs";
    const float TimeoutSeconds = 20;

    List<string> decodes = []; // The lines of Assets.cs that decode
    int decoded = 0; // How often they ran
    int contents = 0; // How many the file has had
    int quietFrames = 0;
    float seconds = 0;

    // Frames enough for a decode in every frame to show
    const int EnoughFrames = 10;

    public void Init()
    {
        // What an earlier run left
        _ = Io.Remove(Path);
    }

    void SaveNext()
    {
        contents++;
        seconds = 0;
        if (Io.SaveText(Path, $"this is no sound, {contents}") is { } reason) Check.Fail($"{Path}: {reason}");
    }

    void FindDecodes(string text)
    {
        var line = 0;
        foreach (var code in text.SplitBy("\n"))
        {
            line++;
            if (!code.Trim().StartsWith("//") && (code.Contains("Vorbis.") || code.Contains("Audio.Decode("))) decodes.Add($"{Source}:{line}");
        }
        Check.That(decodes.Count == 2, $"{Source} has {decodes.Count} lines that decode");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        if (decodes.Count == 0)
        {
            if (Io.LoadText(Source).Text is { } text) FindDecodes(text);
            return;
        }
        var child = App.Use("child", "all.tcsb", "TestAssetsUnreadChild");
        Check.That(App.Step(child, rt, dt, new StepInput { }), "Step failed");
        // The trace begins with the first call, so the file is there after it only
        var lines = Sys.TakeTrace(child).Where(passed => decodes.Any(line => line == passed)).Count;
        decoded += lines;
        seconds += dt;
        quietFrames = lines == 0 ? quietFrames + 1 : 0;
        Check.That(decoded <= 2 * contents, $"decoded {decoded} times, of 2 kinds and {contents} contents");
        Check.That(seconds < TimeoutSeconds, $"decoded {decoded} times only, of 2 kinds and {contents} contents");
        if (decoded < 2 * contents || quietFrames < EnoughFrames) return;
        if (contents == 2) Check.Pass();
        else SaveNext();
    }
}
