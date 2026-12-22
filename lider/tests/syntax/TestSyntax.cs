// The editor core highlights a .cs opened in a lider window as C# and draws it (src/Editor/Syntax.cs).
// Checks, by the color of the text of the drawn commands (per text, excluding leading whitespace), that comments, keywords, types, strings, and numbers get colors different from plain names (Target) and from each other, and that function names also get a color different from plain names
using Lub;
using LiderCore;
using LiderEditor;

class TestSyntax : IGame
{
    Lider lider = new Lider { };
    bool ran = false;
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
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = Lider.Work;
        Check(path != "" && w != null, "--test-file or the workspace is missing");
        if (failed)
            return;
        var wNow = w ?? throw new Exception("no w");
        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        var doc = wNow.Focus() ?? throw new Exception("no focus");
        var n = EditorHost.Draw(doc.Id, PanelView.BasePxW, PanelView.BasePxH);
        Dictionary<string, int> colors = [];
        for (var i = 0; i < n; i++)
            if (EditorHost.CmdKind(i) == 2 && EditorHost.CmdLine(i) > 0)
                colors[EditorHost.CmdText(i).Trim()] = EditorHost.CmdColor(i);
        List<string> names = ["Target", "// File whose syntax colors TestSyntax checks.", "public", "string", "\"text\"", "0x1F"];
        foreach (var name in names)
            Check(colors.ContainsKey(name), $"no text command for '{name}'");
        Check(colors.ContainsKey("Value"), "no text command for 'Value'");
        if (failed)
            return;
        for (var a = 0; a < names.Count; a++)
            for (var b = a + 1; b < names.Count; b++)
                Check(colors[names[a]] != colors[names[b]], $"'{names[a]}' and '{names[b]}' have the same color");
        Check(colors["Value"] != colors["Target"], "the function name 'Value' has the color of a plain name");
        Check(colors.ContainsKey("static") && colors["static"] == colors["public"], "'static' is not colored as a keyword like 'public'");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
