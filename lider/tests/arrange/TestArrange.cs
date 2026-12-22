// Records arrangements under names and restores them.
//   - At startup the side-by-side arrangement is used, and the built-in arrangements (side by side, overlay) can be restored with commands
//   - Recording the current arrangement writes it to a file, and after switching to another arrangement, the arrangement with that name can be restored (the screen rules and the window order)
//   - The name for recording is decided by typing it in the search field
//   - An arrangement reloaded from the file's lines is the same as the one written
using Lub;
using LiderCore;

class TestArrange : IGame
{
    Lider lider = new Lider { };
    const int A = 4;
    int frames = 0;
    int stage = 0;
    float waited = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        var backdrop = Lider.Screens[0];
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var code = w.FocusWindow ?? throw new Exception("no focus window");
        var inspector = Lider.InspectWindow;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Check(Lider.ArrangementName == Lider.SideBySide && Lider.Tiled() && w.ScreenOf(code) == backdrop, "not side-by-side at first");
                // Code panels opened after startup also go into the order decided by the arrangement (before the inspector)
                Check(Order(w, backdrop) == "game:saved code:Target.cs inspector", $"the order at first: {Order(w, backdrop)}");
                Check(Lider.Run($"arrange:{Lider.Overlay}"), "arrange:overlay did not run");
                Check(Lider.ArrangementName == Lider.Overlay && w.ScreenOf(code) == w.CodeScreen && w.ScreenOf(inspector) == w.CodeScreen, "overlay did not move the windows to the code screen");
                Check(Lider.Run($"arrange:{Lider.SideBySide}"), "arrange:side-by-side did not run");
                Check(Lider.Tiled() && w.ScreenOf(code) == backdrop && w.ScreenOf(inspector) == backdrop, "side-by-side did not move the windows to the backdrop");
                // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
                Check(backdrop.Layout is MainStack && Order(w, backdrop) == "game:saved code:Target.cs inspector", $"side-by-side order: {Order(w, backdrop)}");
                break;
            case 1:
                // Change the order (inspector to the front) and the rule too, then record
                backdrop.Windows.Remove(inspector);
                backdrop.Windows.Insert(1, inspector);
                backdrop.Layout = new Even { Rows = true };
                Lider.SaveArrangement("mine");
                var textOrNull = Io.LoadText($"{w.Root}/.lider/arrangements.txt").Text;
                Check(textOrNull is { } text && text.Contains("arrangement mine\n") && text.Contains(" Even rows\n") && text.Contains("window inspector\n"), $"the file: {textOrNull ?? ""}");
                List<Arrangement> read = textOrNull is { } t ? Arrangement.Read(t) : [];
                Check(read.Count == 1 && $"{read[0].Lines().Join("\n")}\n" == textOrNull, "reading the file back gave different lines");
                Check(Lider.Run($"arrange:{Lider.Overlay}"), "arrange:overlay did not run");
                // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
                Check(!Lider.Tiled() && w.ScreenOf(code) == w.CodeScreen && w.ScreenOf(inspector) == w.CodeScreen && backdrop.Layout is Even,
                    "the overlay did not move the windows back");
                Check(Order(w, w.CodeScreen) == "inspector code:Target.cs", $"overlay order: {Order(w, w.CodeScreen)}");
                break;
            case 2:
                Check(Lider.Run("arrange:mine"), "arrange:mine did not run");
                Check(backdrop.Layout is Even rows && rows.Rows && Order(w, backdrop) == "game:saved inspector code:Target.cs", $"mine: {Order(w, backdrop)}");
                Check(Lider.ArrangementName == "mine" && Lider.Tiled(), "the home of the code windows did not come back");
                // The name is typed in the search field
                Check(Lider.Run("arrange:save") && Lider.Search.Shown && Lider.Search.Prompt != "", "arrange:save did not ask for a name");
                // TODO(tcs): 'x' is a number now: compare it with s.ByteAt(at) or s.CodeAt(at), or write "x"
                lider.OnEvent(new KeyDownEvent(A, 0, 'a', 'a'));
                lider.OnEvent(new KeyDownEvent(Keys.Return, 0, 0, 0));
                Check(!Lider.Search.Shown && Lider.ArrangementName == "a" && Lider.Run("arrange:a"), "typing a name did not save the arrangement");
                if (!failed)
                {
                    Console.WriteLine("PASS");
                    App.Quit(0);
                }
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

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
