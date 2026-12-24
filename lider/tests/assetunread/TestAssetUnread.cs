// The board tries a sound that it can not read once for each contents, and not in every frame: decoding is slow, also when it fails.
// The trace of lines works only for apps opened with App.Use, so this entry does not run lider; it opens an app that shows a sound on lider's board (probe/TestAssetUnreadProbe.cs).
//   - The frame that tries new contents runs lines of the board that the frames before it did not run. A board that tried in every frame would always run the same ones
//   - The frames after it do not run them again
using Lub;
using LiderCore;

class TestAssetUnread : IGame
{
    const float TimeoutSeconds = 20;
    // Frames enough for a decode in every frame to show
    const int EnoughFrames = 10;

    // The lines of the board that ran in each frame while the file stayed the same
    List<string> usual = [];
    int quietFrames = 0;
    int tries = 0;
    bool changed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
        Save("this is no sound");
    }

    static void Save(string contents)
    {
        if (Io.SaveText("probe/sound.wav", contents) is { } reason)
            Test.Check(false, reason);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        var target = Gfx.UseTextureEmpty("test_asset_unread_target", 320, 180, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var probe = App.Use("test_asset_unread_probe", "probe/TestAssetUnreadProbe.csproj", "");
        var ok = App.Step(probe, target, dt, new StepInput { });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Test.Check(Sys.Seconds() < TimeoutSeconds, changed ? "no frame did more for the new contents: the board tries in every frame, or never" : "the board did not say that it can not read the file");
        // Step is false while waiting for the build
        if (!ok || Test.Failed)
            return;
        var lines = Sys.TakeTrace(probe).Where(line => line.Contains("AssetView.cs:"));
        var info = LiderTest.TextIn(Sys.Inspect(probe, "game(TestAssetUnreadProbe).board", 0, 100), "Info");
        if (!info.Contains("読めません"))
            return;
        var isUsual = lines.All(line => usual.Contains(line));
        quietFrames = isUsual ? quietFrames + 1 : 0;
        if (!changed)
        {
            usual = lines;
            if (quietFrames < EnoughFrames)
                return;
            changed = true;
            Save("this is no sound either");
            return;
        }
        if (!isUsual)
            tries++;
        Test.Check(tries <= 1, $"the board tried the same contents {tries} times");
        if (tries == 1 && quietFrames >= EnoughFrames)
            Test.Pass();
    }
}
