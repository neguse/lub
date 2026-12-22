// Converts kana to kanji with jamo (src/Jamo.ref.cs), without the editor.
// The dictionary is dict/mozc.dict (the mount lub edit gives). Without it the test passes without checking.
using Lub;

class TestJamo : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        var dict = "dict/mozc.dict";
        if (Io.Stat(dict).Kind == IoKind.Missing)
            Console.WriteLine($"SKIP no dictionary at {dict}");
        else
            Convert(dict);
        Test.Pass();
    }

    static void Convert(string dict)
    {
        Test.Check(Jamo.Open(dict), $"cannot open {dict}");
        Jamo.Input("kyouhaiitenkidesune");
        Test.Check(Jamo.Convert(9), "there is nothing to convert");
        var text = Jamo.Commit();
        Test.Check(text == "今日はいい天気ですね", $"converted to '{text}'");
        Test.Check(Jamo.Commit() == "" && Jamo.Preedit() == "", "something is left after the commit");
    }
}
