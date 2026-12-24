// C# highlighting: comments, keywords, types, strings, numbers, function names, and plain names are told apart by the color of the drawn commands.
// Comments and strings that span lines give the next line the same color, which returns to normal after they close. Files other than .cs are not highlighted.
using Lub;
using LiderEditor;

class TestSyntax : IGame
{
    const string Text = "// note\npublic static class Target\n{\n    static string Name = \"text\\\"q\";\n    public static int Value() { return 0x1F + 2.5f; }\n    /* open\n    still */ int after;\n    char c = '\\'';\n}\n";
    bool ran = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    static Dictionary<string, int> Colors(DocView view)
    {
        Dictionary<string, int> colors = [];
        var n = Ed.Draw(view);
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Text && Ed.CmdLine(i) > 0)
                colors[Ed.CmdText(i).Trim()] = Ed.CmdColor(i);
        return colors;
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (ran)
            return;
        ran = true;
        var view = Ed.Open(Ed.Write("Target.cs", Text));
        var colors = Colors(view);
        List<string> names = ["Target", "// note", "public", "string", "\"text\\\"q\"", "0x1F", "Value", "+"];
        foreach (var name in names)
            Test.Check(colors.ContainsKey(name), $"no text command for '{name}'");
        if (Test.Failed)
            return;
        for (var a = 0; a < names.Count; a++)
            for (var b = a + 1; b < names.Count; b++)
                Test.Check(colors[names[a]] != colors[names[b]], $"'{names[a]}' and '{names[b]}' have the same color");
        Test.Check(colors["static"] == colors["public"], "'static' is not colored as a keyword like 'public'");
        Test.Check(colors.ContainsKey("2.5f") && colors["2.5f"] == colors["0x1F"], "2.5f is not a number");
        Test.Check(colors.ContainsKey("/* open") && colors.ContainsKey("still */") && colors["still */"] == colors["// note"], "the block comment does not span two lines");
        Test.Check(colors.ContainsKey("int") && colors["int"] == colors["string"], $"after the block comment: {(colors.ContainsKey("int") ? "" : "no int")}");
        Test.Check(colors.ContainsKey("'\\''") && colors["'\\''"] == colors["\"text\\\"q\""], "the escaped char literal is not a string");
        // Highlighting splits a line's commands per word, and leading whitespace belongs to the word
        Test.Check(Ed.Command(view, "    public", 5) >= 0, "the indent is not merged into 'public'");
        // Opening a comment turns the following lines to the comment color
        Ed.SetCursor(view, 3, 1);
        Ed.Insert(view, "/*");
        colors = Colors(view);
        Test.Check(colors.ContainsKey("/*{") && colors.ContainsKey("public static int Value() { return 0x1F + 2.5f; }"), "opening a comment did not color the following lines");
        var plain = Ed.Open(Ed.Write("notes.txt", "public static int x = 1;\n"));
        Test.Check(Ed.Command(plain, "public static int x = 1;", 1) >= 0, "a .txt file was colored");
        Test.Pass();
    }
}
