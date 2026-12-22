// The editor core highlights a .cs opened in a lider window as C# and draws it (src/Editor/Syntax.cs).
// Checks, by the color of the text of the drawn commands (per text, excluding leading whitespace), that comments, keywords, types, strings, and numbers get colors different from plain names (Target) and from each other, and that function names also get a color different from plain names
using Lub;
using LiderCore;
using LiderEditor;

class TestSyntax : IGame
{
    LiderTest lider = new LiderTest { };
    bool ran = false;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(path);
        var doc = lider.FocusFile();
        var n = Ed.Draw(doc.View, PanelView.BasePxW, PanelView.BasePxH);
        Dictionary<string, int> colors = [];
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Text && Ed.CmdLine(i) > 0)
                colors[Ed.CmdText(i).Trim()] = Ed.CmdColor(i);
        List<string> names = ["Target", "// File whose syntax colors TestSyntax checks.", "public", "string", "\"text\"", "0x1F"];
        foreach (var name in names)
            Test.Check(colors.ContainsKey(name), $"no text command for '{name}'");
        Test.Check(colors.ContainsKey("Value"), "no text command for 'Value'");
        if (Test.Failed)
            return;
        for (var a = 0; a < names.Count; a++)
            for (var b = a + 1; b < names.Count; b++)
                Test.Check(colors[names[a]] != colors[names[b]], $"'{names[a]}' and '{names[b]}' have the same color");
        Test.Check(colors["Value"] != colors["Target"], "the function name 'Value' has the color of a plain name");
        Test.Check(colors.ContainsKey("static") && colors["static"] == colors["public"], "'static' is not colored as a keyword like 'public'");
        Test.Pass();
    }
}
