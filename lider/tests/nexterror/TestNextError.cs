// Ctrl+E (code:next-error) jumps to compile error lines.
//   - Jumps to the error after the current one in the order of the error list, and after the last one goes back to the first. If the current line has no error, goes to the first
//   - For an error in a file without a tab, opens a tab
//   - Errors without a path are skipped. If there is no error to jump to, it does not move
//   - Ctrl+- goes back to the place before the jump
using Lub;
using LiderCore;

class TestNextError : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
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
        frames++;
        if (failed || frames != 3)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        var target = Options.TestFile;
        var other = $"{Options.Root}/TestNextError.cs";
        w.FocusOn(target);
        var focus = w.Focus() ?? throw new Exception("no focus");
        focus.MoveTo(40, 0);
        // TODO(tcs): a long text with values in it: is a list of its parts the best way to write it?
        // TODO(tcs): give this list a name: [ … ] needs a place with a type
        w.BuildFailed([
            "broken without a place\n",
            target,
            "(4,1): error CS0001: a\n",
            target,
            "(8,3): error CS0002: b\n",
            other,
            "(2,1): error CS0003: c\n",
        ].Join(""));
        Check(w.Windows().Count == 1 && (w.FocusWindow ?? throw new Exception("no focus window")).Code().Tabs.Count == 1, "the other file has a tab already");

        NextError();
        At(target, 3, "the first error from a line without an error");
        NextError();
        At(target, 7, "the next error in the same file");
        NextError();
        At(other, 1, "the error in a file without a window");
        Check(w.Windows().Count == 1 && (w.FocusWindow ?? throw new Exception("no focus window")).Code().Tabs.Count == 2, "no tab opened for the other file");
        NextError();
        At(target, 3, "the first error after the last");

        lider.OnEvent(new KeyDownEvent(Keys.LeftCtrl, Keys.ModCtrl, 0, 0));
        lider.OnEvent(new KeyDownEvent(Keys.Minus, Keys.ModCtrl, 0, 0));
        lider.OnEvent(new KeyUpEvent(Keys.LeftCtrl, 0, 0, 0));
        At(other, 1, "Ctrl+- after Ctrl+E");

        w.BuildFailed("broken without a place\n");
        NextError();
        At(other, 1, "Ctrl+E without a place to go");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void NextError()
    {
        lider.OnEvent(new KeyDownEvent(8, Keys.ModCtrl, 0, 0));
        lider.OnEvent(new KeyUpEvent(8, 0, 0, 0));
    }

    void At(string path, int line, string what)
    {
        var work = Lider.Work ?? throw new Exception("no work");
        var docOrNull = work.Focus();
        Check(docOrNull is { } d && d.Path == path && d.Line() == line,
            $"{what}: at {(docOrNull is { } doc ? $"{doc.Path}:{doc.Line()}" : "nothing")}, want {path}:{line}");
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
