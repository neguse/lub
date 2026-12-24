// Shows image and sound files on a board from Ctrl+P.
//   - Images and sounds are listed in search, and selecting one shows it on a board without opening a panel. Images show their size and sounds their length, and sounds are played once
//   - It stays shown after confirming, and Escape closes it (the panel is not closed). Canceling the search closes it
//   - Alt+Delete asks for confirmation, deletes the file, and closes the board
using Lub;
using LiderCore;
using LiderEditor;

class TestAsset : IGame
{
    LiderTest lider = new LiderTest { };
    int stage = 0;
    float next = 0;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        var before = stage;
        TestFrame(dt);
        lider.Frame(dt);
        if (stage != before) next = Sys.Seconds() + 0.3f;
    }

    void TestFrame(float dt)
    {
        if (Test.Failed || Sys.Seconds() < next)
            return;
        var w = lider.Work();
        var s = lider.Search();
        var board = lider.AssetBoard();
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            w.Rescan();
            s.Open(w);
            s.Type(w, "pic");
            var count = w.Windows().Count;
            Test.Check(s.Results.Count > 0 && s.Results[0].Asset && s.Results[0].Text == "pic.png", "the image is not listed");
            s.Move(w, 0);
            Test.Check(w.ShownAsset == w.PathOf("pic.png") && w.Windows().Count == count, $"choosing the image: {w.ShownAsset}");
        }
        else if (stage == 1)
        {
            Test.Check(board.Info == "8 x 4", $"the image info: {board.Info}");
            s.Cancel(w);
            Test.Check(w.ShownAsset == "", "Cancel kept the image");
            s.Open(w);
            s.Type(w, "beep");
            s.Commit(w);
            Test.Check(w.ShownAsset == w.PathOf("beep.wav") && !s.Shown, $"Commit did not keep the sound: {w.ShownAsset}");
        }
        else if (stage == 2)
        {
            Test.Check(board.Info == "0.10 秒", $"the sound info: {board.Info}");
            Test.Check(board.Played, "the sound did not play");
            var windows = w.Windows().Count;
            lider.PressInCode(Key.Escape);
            Test.Check(w.ShownAsset == "" && w.Windows().Count == windows, $"Escape: {w.ShownAsset} windows {w.Windows().Count}");
            w.ShownAsset = w.PathOf("beep.wav");
            lider.Run("file:delete");
            Test.Check(Ed.Modal(), "file:delete did not ask");
            lider.PressInCode(Key.Y);
            w.Rescan();
            Test.Check(w.ShownAsset == "" && !w.AssetFiles.Contains(w.PathOf("beep.wav")), "the sound was not deleted");
            Test.Pass();
        }
        stage++;
    }
}
