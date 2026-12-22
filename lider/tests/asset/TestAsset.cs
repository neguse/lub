// Shows image and sound files on a board from Ctrl+P.
//   - Images and sounds are listed in search, and selecting one shows it on a board without opening a panel. Images show their size and sounds their length, and sounds are played once
//   - It stays shown after confirming, and Escape closes it (the panel is not closed). Canceling the search closes it
//   - Alt+Delete asks for confirmation, deletes the file, and closes the board
using Lub;
using LiderCore;
using LiderEditor;

class TestAsset : IGame
{
    Lider lider = new Lider { };
    int stage = 0;
    float next = 0;
    bool failed = false;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    void TestFrame(float dt)
    {
        if (failed || Sys.Seconds() < next)
            return;
        next = Sys.Seconds() + 0.3f;
        var w = Lider.Work ?? throw new Exception("no work");
        var s = Lider.Search;
        var board = Lider.AssetBoard;
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            w.Rescan();
            s.Open(w);
            s.Type(w, "pic");
            var count = w.Windows().Count;
            Check(s.Results.Count > 0 && s.Results[0].Asset && s.Results[0].Text == "pic.png", "the image is not listed");
            s.Move(w, 0);
            Check(w.ShownAsset == w.PathOf("pic.png") && w.Windows().Count == count, $"choosing the image: {w.ShownAsset}");
        }
        else if (stage == 1)
        {
            Check(board.Info == "8 x 4", $"the image info: {board.Info}");
            s.Cancel(w);
            Check(w.ShownAsset == "", "Cancel kept the image");
            s.Open(w);
            s.Type(w, "beep");
            s.Commit(w);
            Check(w.ShownAsset == w.PathOf("beep.wav") && !s.Shown, $"Commit did not keep the sound: {w.ShownAsset}");
        }
        else if (stage == 2)
        {
            Check(board.Info == "0.10 秒", $"the sound info: {board.Info}");
            Check(board.Played, "the sound did not play");
            var windows = w.Windows().Count;
            Press(w, Keys.Escape);
            Check(w.ShownAsset == "" && w.Windows().Count == windows, $"Escape: {w.ShownAsset} windows {w.Windows().Count}");
            w.ShownAsset = w.PathOf("beep.wav");
            _ = Lider.Run("file:delete");
            Check(EditorHost.Modal(), "file:delete did not ask");
            Press(w, 28); // y
            w.Rescan();
            Check(w.ShownAsset == "" && !w.AssetFiles.Contains(w.PathOf("beep.wav")), "the sound was not deleted");
            if (!failed)
            {
                Console.WriteLine("PASS");
                App.Quit(0);
            }
        }
        stage++;
    }

    static void Press(Workspace w, int key)
    {
        _ = w.Key(key, true);
        _ = w.Key(key, false);
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
