// Changes key assignments.
//   - Choosing a command with the keys:set command assigns the next pressed key to that command, and the previous key is removed
//   - Character keys without modifiers, and the key that moves focus to the game, cannot be assigned
//   - Esc cancels without assigning
//   - Changes are written to the file, and reloading from those lines gives the same assignments
//   - Search and the hints show the current key
//   - The keys:reset command goes back to the defaults
using Lub;
using LiderCore;
using LiderEditor;

class TestKeymap : IGame
{
    LiderTest lider = new LiderTest { };
    const string Toggle = "inspector:toggle";
    // Key numbers are in order starting from A
    const Key KeyI = Key.I;
    const Key KeyO = Key.O;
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
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var search = lider.Search();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(lider.StrokeOf(Toggle) == "alt+i" && lider.ShownStrokeOf(Toggle) == "Alt+I", $"the key at first: {lider.StrokeOf(Toggle)}");
                Pick(w);
                Test.Check(lider.KeyFor() == Toggle && search.Shown && search.Prompt.Contains(Toggle) && search.Prompt.Contains("Alt+I"), $"not waiting for a key: {search.Prompt}");
                // Character keys without modifiers cannot be assigned
                lider.Press(Key.A);
                Test.Check(lider.KeyFor() == Toggle && search.Prompt.Contains("割り当てられない"), $"a plain letter was taken: {search.Prompt}");
                // The key that moves focus to the game cannot be taken
                lider.Press(Key.F1);
                Test.Check(lider.KeyFor() == Toggle && lider.StrokeOf("focus:game") == "f1", "the key of focus:game was taken");
                lider.Press(KeyO, KeyMods.Alt);
                Test.Check(lider.KeyFor() == null && !search.Shown, "still waiting after a key");
                Test.Check(lider.StrokeOf(Toggle) == "alt+o" && lider.CommandsOf("alt+i") == "", $"the keys after the change: {lider.StrokeOf(Toggle)} / {lider.CommandsOf("alt+i")}");
                break;
            case 1:
                var textOrNull = Io.LoadText("liderdata/keys.txt").Text;
                Test.Check(textOrNull is { } text && text.Contains($"alt+o {Toggle}\n") && text.Contains("alt+i\n"), $"the file: {textOrNull ?? ""}");
                // Works with the new key, and not with the previous key
                var shown = lider.Inspector().Shown;
                var focused = w.Focused();
                lider.Press(KeyI, KeyMods.Alt);
                Test.Check(lider.Inspector().Shown == shown && w.Focused() == focused, "the old key still works");
                lider.Press(KeyO, KeyMods.Alt);
                Test.Check(w.Focused() == lider.InspectWindow(), "the new key did not move the focus to the inspector");
                // The current key appears on the command's row in search
                search.Open(w, $">{Toggle}");
                Test.Check(search.Results.Count > 0 && search.Results[0].Where.Contains("[Alt+O]"), $"the search shows: {(search.Results.Count > 0 ? search.Results[0].Where : "")}");
                search.Cancel(w);
                // It also appears in the hints
                var hints = "";
                foreach (var hint in HintRules.For(new HintContext { Target = HintTarget.Nothing }))
                    hints = $"{hints}{hint.Key}|";
                Test.Check(hints.Contains("Alt+O|") && !hints.Contains("Alt+I|"), $"the hints show: {hints}");
                // Reloading from the file's lines gives the same assignments
                lider.ResetKeys();
                Test.Check(lider.StrokeOf(Toggle) == "alt+i", "Reset did not put the key back");
                var t = textOrNull ?? throw new Exception("no text");
                lider.LoadKeyFile(t);
                Test.Check(lider.StrokeOf(Toggle) == "alt+o" && lider.CommandsOf("alt+i") == "" && lider.KeyFile() == t, $"reading the file back gave: {lider.KeyFile()}");
                break;
            case 2:
                // Esc cancels without assigning
                Pick(w);
                lider.Press(Key.Escape);
                Test.Check(lider.KeyFor() == null && !search.Shown && lider.StrokeOf(Toggle) == "alt+o", $"Esc changed the key: {lider.StrokeOf(Toggle)}");
                lider.Run("keys:reset");
                Test.Check(lider.StrokeOf(Toggle) == "alt+i" && lider.KeyFile() == "", "keys:reset did not put the keys back");
                break;
            case 3:
                var afterOrNull = Io.LoadText("liderdata/keys.txt").Text;
                Test.Check(afterOrNull is { } after && after.Trim() == "", $"the file after the reset: {afterOrNull ?? ""}");
                Test.Pass();
                break;
            default:
                break;
        }
    }

    // Call keys:set and choose the command in the search field
    void Pick(Workspace w)
    {
        lider.Run("keys:set");
        lider.Search().Type(w, Toggle);
        Test.Check(lider.Search().Results.Count > 0 && lider.Search().Results[0].Command == Toggle, "the command is not the first result");
        lider.Search().Commit(w);
    }
}
