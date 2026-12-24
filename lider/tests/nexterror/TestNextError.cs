// Ctrl+E (code:next-error) jumps to compile error lines.
//   - Jumps to the error after the current one in the order of the error list, and after the last one goes back to the first. If the current line has no error, goes to the first
//   - For an error in a file without a tab, opens a tab
//   - Errors without a path are skipped. If there is no error to jump to, it does not move
//   - Ctrl+- goes back to the place before the jump
using Lub;
using LiderCore;

class TestNextError : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;

    public void Init()
    {
        lider.Init(640, 360);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        frames++;
        if (Test.Failed || frames != 3)
            return;
        var w = lider.Work();
        var target = Options.TestFile;
        var other = $"{Options.Root}/TestNextError.cs";
        w.FocusOn(target);
        lider.FocusFile().MoveTo(40, 0);
        w.TakeErrors([
            new BuildError("", 0, 0, "broken without a place"),
            new BuildError(target, 4, 1, "a"),
            new BuildError(target, 8, 3, "b"),
            new BuildError(other, 2, 1, "c"),
        ]);
        Test.Check(w.Windows().Count == 1 && lider.FocusWindow().Code().Tabs.Count == 1, "the other file has a tab already");

        NextError();
        At(target, 3, "the first error from a line without an error");
        NextError();
        At(target, 7, "the next error in the same file");
        NextError();
        At(other, 1, "the error in a file without a window");
        Test.Check(w.Windows().Count == 1 && lider.FocusWindow().Code().Tabs.Count == 2, "no tab opened for the other file");
        NextError();
        At(target, 3, "the first error after the last");

        lider.KeyDown(Key.LeftCtrl, KeyMods.Ctrl);
        lider.Press(Key.Minus, KeyMods.Ctrl);
        lider.KeyUp(Key.LeftCtrl);
        At(other, 1, "Ctrl+- after Ctrl+E");

        w.TakeErrors([new BuildError("", 0, 0, "broken without a place")]);
        NextError();
        At(other, 1, "Ctrl+E without a place to go");
        Test.Pass();
    }

    void NextError() => lider.Press(Key.E, KeyMods.Ctrl);

    void At(string path, int line, string what)
    {
        var place = lider.Work().Focus() is { } doc ? $"{doc.Path()}:{doc.Line()}" : "nothing";
        Test.Check(place == $"{path}:{line}", $"{what}: at {place}, want {path}:{line}");
    }
}
