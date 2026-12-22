// Converts kana to kanji and confirms it with lub's Lubx.Jamo (kana-kanji conversion).
// The dictionary is dict/mozc.dict (the mount lub edit gives).
// With a lub without jamo, or without a dictionary, the test passes without checking.
using Lub;
using Lubx;

class TestJamo : IGame
{
    Lider lider = new Lider { };
    bool ran = false;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        if (App.TakeError() is { } error) _ = OnError(error);
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var dict = "dict/mozc.dict";
        if (!Jamo.Available() || Disk.Stat(dict) == null)
        {
            Console.WriteLine($"SKIP no jamo or no dictionary at {dict}");
            Console.WriteLine("PASS");
            App.Quit(0);
            return;
        }
        var got = "";
        if (Jamo.Open(dict) && Jamo.Input("kyouhaiitenkidesune") && Jamo.Convert(9) && Jamo.Commit() is { } text)
            got = text ?? "";
        if (got != "今日はいい天気ですね")
        {
            Console.WriteLine($"FAIL converted to '{got}' with {dict}");
            App.Quit(1);
            return;
        }
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // TODO(tcs): the engine only tells the text of an error: App.Quit(1) ends the game, nothing goes on
    ErrorAction OnError(string message)
    {
        Console.WriteLine($"FAIL {message}");
        return ErrorAction.Abort;
    }
}
