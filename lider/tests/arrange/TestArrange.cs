// Records arrangements under names and restores them.
//   - At startup the side-by-side arrangement is used, and the built-in arrangements (side by side, overlay) can be restored with commands
//   - Recording the current arrangement writes it to a file, and after switching to another arrangement, the arrangement with that name can be restored (the screen rules and the window order)
//   - The name for recording is decided by typing it in the search field
//   - An arrangement reloaded from the file's lines is the same as the one written
using Lub;
using LiderCore;

class TestArrange : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;

    public void Init()
    {
        lider.Init(1280, 720);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (Test.Failed)
            return;
        frames++;
        var w = lider.Work();
        var backdrop = lider.Backdrop();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var code = lider.FocusWindow();
        var inspector = lider.InspectWindow();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(lider.ArrangementName() == Lider.SideBySide && lider.Tiled() && w.ScreenOf(code) == backdrop, "not side-by-side at first");
                // Code panels opened after startup also go into the order decided by the arrangement (before the inspector)
                Test.Check(Order(w, backdrop) == "game:saved code:Target.cs inspector", $"the order at first: {Order(w, backdrop)}");
                lider.Run($"arrange:{Lider.Overlay}");
                Test.Check(lider.ArrangementName() == Lider.Overlay && w.ScreenOf(code) == w.CodeScreen && w.ScreenOf(inspector) == w.CodeScreen, "overlay did not move the windows to the code screen");
                lider.Run($"arrange:{Lider.SideBySide}");
                Test.Check(lider.Tiled() && w.ScreenOf(code) == backdrop && w.ScreenOf(inspector) == backdrop, "side-by-side did not move the windows to the backdrop");
                Test.Check(backdrop.Layout is MainStack && Order(w, backdrop) == "game:saved code:Target.cs inspector", $"side-by-side order: {Order(w, backdrop)}");
                break;
            case 1:
                // Change the order (inspector to the front) and the rule too, then record
                backdrop.Windows.Remove(inspector);
                backdrop.Windows.Insert(1, inspector);
                backdrop.Layout = new Even { Rows = true };
                lider.SaveArrangement("mine");
                var textOrNull = Io.LoadText($"{w.Root}/.lider/arrangements.txt").Text;
                Test.Check(textOrNull is { } text && text.Contains("arrangement mine\n") && text.Contains(" Even rows\n") && text.Contains("window inspector\n"), $"the file: {textOrNull ?? ""}");
                List<Arrangement> read = textOrNull is { } t ? Arrangement.Read(t) : [];
                Test.Check(read.Count == 1 && $"{read[0].Lines().Join("\n")}\n" == textOrNull, "reading the file back gave different lines");
                lider.Run($"arrange:{Lider.Overlay}");
                Test.Check(!lider.Tiled() && w.ScreenOf(code) == w.CodeScreen && w.ScreenOf(inspector) == w.CodeScreen && backdrop.Layout is Even,
                    "the overlay did not move the windows back");
                Test.Check(Order(w, w.CodeScreen) == "inspector code:Target.cs", $"overlay order: {Order(w, w.CodeScreen)}");
                break;
            case 2:
                lider.Run("arrange:mine");
                Test.Check(backdrop.Layout is Even rows && rows.Rows && Order(w, backdrop) == "game:saved inspector code:Target.cs", $"mine: {Order(w, backdrop)}");
                Test.Check(lider.ArrangementName() == "mine" && lider.Tiled(), "the home of the code windows did not come back");
                // The name is typed in the search field
                lider.Run("arrange:save");
                Test.Check(lider.Search().Shown && lider.Search().Prompt != "", "arrange:save did not ask for a name");
                lider.Press(Key.A);
                lider.Press(Key.Enter);
                Test.Check(!lider.Search().Shown && lider.ArrangementName() == "a", "typing a name did not save the arrangement");
                lider.Run("arrange:a");
                Test.Pass();
                break;
            default:
                break;
        }
    }

    // Keys of the windows on the screen, in list order
    static string Order(Workspace w, Screen screen)
    {
        List<string> keys = [];
        foreach (var window in screen.Windows)
            keys.Add(Arrangement.KeyOf(w, window));
        return keys.Join(" ");
    }
}
